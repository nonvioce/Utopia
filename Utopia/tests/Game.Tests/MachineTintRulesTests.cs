using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using GameCore;
using SimCore.Content;
using SimCore.Domain.AutoCore;
using SimCore.Infra;
using Xunit;

namespace Game.Tests
{
    /// <summary>
    /// B4-f 机器配色规则的接线测试:role 映射、线缆颜色表、快照行。
    /// 这些函数被 SimHost 直接调用,删掉任何一处接线这里都会变红。
    /// </summary>
    public class MachineTintRulesTests
    {
        // 契约(B4-g 与数据对齐后):只有 data/appearance/machine_tint.json 里存在配色条目的
        // role 才允许非空。本组 11 条 = logic 系 9 条 + wire + movement(活塞),
        // 都能在 machine_tint.json 找到同名的 "role" 字段。
        [Theory]
        [InlineData(MachineCategory.Logic, LogicRole.Switch, "switch")]
        [InlineData(MachineCategory.Logic, LogicRole.Lamp, "lamp")]
        [InlineData(MachineCategory.Logic, LogicRole.And, "and")]
        [InlineData(MachineCategory.Logic, LogicRole.Or, "or")]
        [InlineData(MachineCategory.Logic, LogicRole.Not, "not")]
        [InlineData(MachineCategory.Logic, LogicRole.Mos, "mos")]
        [InlineData(MachineCategory.Logic, LogicRole.Clock, "clock")]
        [InlineData(MachineCategory.Logic, LogicRole.Detector, "detector")]
        [InlineData(MachineCategory.Logic, LogicRole.Counter, "counter")]
        [InlineData(MachineCategory.Wire, LogicRole.None, "wire")]
        [InlineData(MachineCategory.Movement, LogicRole.None, "movement")]
        public void RoleName_TintedCategories_ReturnConfiguredRole(
            MachineCategory category, LogicRole logicRole, string want)
        {
            Assert.Equal(want, MachineTintRules.RoleName(category, logicRole));
        }

        /// <summary>
        /// machine_tint.json 没有 pipe/crafter/farm/spawner 条目。这几个类别必须返回空串,
        /// 否则表现层拿着查不到的 role 去查表,桥接契约与数据不一致(评审 B4-f 遗留)。
        /// </summary>
        [Theory]
        [InlineData(MachineCategory.Pipe)]
        [InlineData(MachineCategory.Crafter)]
        [InlineData(MachineCategory.Farm)]
        [InlineData(MachineCategory.Spawner)]
        public void RoleName_CategoriesWithoutTintEntry_ReturnEmpty(MachineCategory category)
        {
            Assert.Equal(string.Empty,
                MachineTintRules.RoleName(category, LogicRole.None));
        }

        /// <summary>
        /// 反向契约(从数据反推):RoleName 产出的每个非空 role 都必须真实存在于
        /// data/appearance/machine_tint.json 的 machines[].role 中,且两边集合一一对应。
        /// 防的回归:只改 C# 映射、忘了同批改数据(或反之)。这类漂移不会抛异常:
        /// 表现层查不到 role 会静默退回 WHITE,画面无声变灰,正向用例依然全绿。
        /// </summary>
        [Fact]
        public void RoleName_NonEmptyRoles_MatchTintDataRoles()
        {
            string dataPath = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "../../../../../data/appearance/machine_tint.json"));
            JsonNode root = JsonNode.Parse(File.ReadAllText(dataPath))!;
            var configured = new HashSet<string>(
                root["machines"]!.AsArray()
                    .Select(n => (string?)n!["role"])
                    .Where(role => !string.IsNullOrEmpty(role))!);
            Assert.Equal(11, configured.Count); // 9 logic + wire + movement;新增配色需同批改此断言

            var emitted = new HashSet<string>();
            foreach (MachineCategory category in Enum.GetValues<MachineCategory>())
                foreach (LogicRole logicRole in Enum.GetValues<LogicRole>())
                {
                    string role = MachineTintRules.RoleName(category, logicRole);
                    if (role.Length > 0) emitted.Add(role);
                }

            Assert.All(emitted, role => Assert.Contains(role, configured));
            Assert.Equal(configured.Count, emitted.Count);
        }

        [Fact]
        public void RoleName_UnknownRole_ReturnsEmptyInsteadOfThrowing()
        {
            Assert.Equal(string.Empty,
                MachineTintRules.RoleName((MachineCategory)200, LogicRole.None));
            Assert.Equal(string.Empty,
                MachineTintRules.RoleName(MachineCategory.Logic, (LogicRole)200));
            // Logic + None(未配置角色)同样按「无配色」处理。
            Assert.Equal(string.Empty,
                MachineTintRules.RoleName(MachineCategory.Logic, LogicRole.None));
        }

        [Fact]
        public void MachineCatalogJson_EmitsRoleForEveryRow()
        {
            var rows = new List<(ushort Handle, MachineDto Dto)>
            {
                (1, new MachineDto(1, MachineCategory.Logic, null,
                    logicRole: LogicRole.Lamp)),
                (2, new MachineDto(2, MachineCategory.Wire, null)),
            };

            JsonArray arr = JsonNode.Parse(MachineTintRules.MachineCatalogJson(rows))!.AsArray();

            Assert.Equal(2, arr.Count);
            Assert.Equal(1, (int)arr[0]!["handle"]!);
            Assert.Equal("lamp", (string)arr[0]!["role"]!);
            Assert.Equal("wire", (string)arr[1]!["role"]!);
        }

        [Fact]
        public void WireColorsJson_KeepsAllFourConfiguredKeys()
        {
            var colors = new[]
            {
                new WireColorDto(1, "red", "wire_color.red"),
                new WireColorDto(2, "blue", "wire_color.blue"),
                new WireColorDto(3, "yellow", "wire_color.yellow"),
                new WireColorDto(4, "green", "wire_color.green"),
            };

            JsonArray arr = JsonNode.Parse(
                MachineTintRules.WireColorsJson(colors))!.AsArray();

            string[] keys = arr.Select(n => (string)n!["key"]!).ToArray();
            Assert.Equal(new[] { "red", "blue", "yellow", "green" }, keys);
            Assert.Equal(new[] { 1, 2, 3, 4 },
                arr.Select(n => (int)n!["id"]!).ToArray());
            Assert.All(arr, n => Assert.False(string.IsNullOrEmpty(
                (string)n!["name_key"]!)));
        }

        [Fact]
        public void MachineListRow_EmitsWireColorAndSignal()
        {
            var view = new MachineView(
                machineId: 7, machineRef: 2, cell: new Cell(3, 4),
                state: MachineState.Working, rot: 1, reason: 0, signal: true,
                clockPeriod: 0, pistonExtended: false, busy: false,
                inputCount: 1, outputCount: 2, logicOn: true, wireColor: 3);

            JsonObject row = MachineTintRules.MachineListRow(view);

            Assert.Equal(3, (int)row["wire_color"]!);
            Assert.True((bool)row["signal"]!);
            Assert.Equal(3, (int)row["x"]!);
            Assert.Equal(4, (int)row["y"]!);
        }
    }
}
