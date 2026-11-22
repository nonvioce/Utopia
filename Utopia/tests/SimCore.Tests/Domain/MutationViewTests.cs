using System;
using System.Text.Json;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-b 变异可见性:EntityCore 视图(id/名称/来源,顺序稳定)+ Bridge 查询共用的 JSON 构造。
    /// </summary>
    public class MutationViewTests
    {
        private static void Grant(SimEngine engine, ushort mutation, byte source)
        {
            TestSim.Directed(engine, EventIds.MutationChangeRequest, engine.Player, engine.Player,
                new MutationChangePayload(mutation, MutationModes.Grant, 0, source));
            engine.Tick();
        }

        [Fact]
        public void 变异视图_授予两条后长度与顺序稳定()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort first = engine.Content.MutationIdOf("mutation:night_eyes");
            ushort second = engine.Content.MutationIdOf("mutation:iron_blood");
            Assert.NotEqual((ushort)0, first);
            Assert.NotEqual((ushort)0, second);

            Grant(engine, first, 2);
            Grant(engine, second, 1);

            MutationView[] views = engine.Entities.MutationViewsOf(engine.Player);
            Assert.Equal(2, views.Length);
            Assert.Equal(first, views[0].Id);
            Assert.Equal("mutation:night_eyes", views[0].StringId);
            Assert.Equal("夜眼", views[0].Name);
            Assert.Equal((byte)2, views[0].Source);
            Assert.Equal(second, views[1].Id);
            Assert.Equal("mutation:iron_blood", views[1].StringId);
            Assert.Equal("铁血", views[1].Name);
            Assert.Equal((byte)1, views[1].Source);

            // 重复查询必须保持获得顺序(列表序 = 获得序,不重排)。
            MutationView[] again = engine.Entities.MutationViewsOf(engine.Player);
            Assert.Equal(new[] { first, second }, Array.ConvertAll(again, v => v.Id));
        }

        [Fact]
        public void 变异视图_JSON字段齐全且空列表为方括号()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort first = engine.Content.MutationIdOf("mutation:night_eyes");
            Assert.NotEqual((ushort)0, first);
            Grant(engine, first, 2);

            string json = MutationViewJson.BuildPlayer(engine.Entities, engine.Player);
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                Assert.Equal(JsonValueKind.Array, root.ValueKind);
                Assert.Equal(1, root.GetArrayLength());
                JsonElement row = root[0];
                Assert.Equal((int)first, row.GetProperty("id").GetInt32());
                Assert.Equal("mutation:night_eyes", row.GetProperty("string_id").GetString());
                Assert.Equal("夜眼", row.GetProperty("name").GetString());
                Assert.Equal(2, row.GetProperty("source").GetInt32());
            }

            // 空列表/无效玩家必须是可解析的 []，不能是 null 或 "null"。
            string empty = MutationViewJson.Build(Array.Empty<MutationView>());
            Assert.Equal("[]", empty);
            using JsonDocument emptyDoc = JsonDocument.Parse(empty);
            Assert.Equal(JsonValueKind.Array, emptyDoc.RootElement.ValueKind);
            Assert.Equal(0, emptyDoc.RootElement.GetArrayLength());
            Assert.Equal("[]", MutationViewJson.BuildPlayer(engine.Entities, default));
        }
    }
}
