using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Content;
using SimCore.Domain.AutoCore;

namespace GameCore
{
	/// <summary>
	/// B4-f 机器配色的纯规则:内容 DTO / 只读快照行 → 表现层配色键与 JSON 行。
	/// 零 Godot 依赖;映射集中在此,删掉任何一处接线都会让 tests/Game.Tests 变红。
	/// </summary>
	public static class MachineTintRules
	{
		/// <summary>
		/// 机器的配色 role。契约:只有 data/appearance/machine_tint.json 里实际存在条目的类别
		/// 才允许返回非空 role(logic 系 9 种 + wire + movement);其余(pipe/crafter/farm/
		/// spawner 等尚无配色条目)返回空串,表现层按「无配色」= WHITE 处理,不抛异常。
		/// 新增配色条目时,这里和 machine_tint.json 必须同批改,并由
		/// RoleName_CategoriesWithoutTintEntry_ReturnEmpty 的对照用例守住。
		/// </summary>
		public static string RoleName(MachineCategory category, LogicRole logicRole)
		{
			switch (category)
			{
				case MachineCategory.Logic:
					switch (logicRole)
					{
						case LogicRole.Switch: return "switch";
						case LogicRole.Lamp: return "lamp";
						case LogicRole.And: return "and";
						case LogicRole.Or: return "or";
						case LogicRole.Not: return "not";
						case LogicRole.Mos: return "mos";
						case LogicRole.Clock: return "clock";
						case LogicRole.Detector: return "detector";
						case LogicRole.Counter: return "counter";
						default: return string.Empty;
					}
				case MachineCategory.Wire: return "wire";
				case MachineCategory.Movement: return "movement";
				default: return string.Empty;
			}
		}

		/// <summary>机器内容 DTO 的配色键(句柄由调用方持有,DTO 自身不带句柄语义差异)。</summary>
		public static string RoleName(in MachineDto dto)
			=> RoleName(dto.Category, dto.LogicRole);

		/// <summary>机器目录 JSON(句柄 → 类别/配色角色/端口/默认朝向/节拍)。</summary>
		public static string MachineCatalogJson(IEnumerable<(ushort Handle, MachineDto Dto)> rows)
		{
			var arr = new JsonArray();
			foreach (var (handle, dto) in rows)
			{
				arr.Add(new JsonObject
				{
					["handle"] = (int)handle,
					["category"] = (int)dto.Category,
					["role"] = RoleName(dto.Category, dto.LogicRole),
					["logic_role"] = (int)dto.LogicRole,
					["ports"] = (int)dto.Ports,
					["default_rot"] = (int)dto.DefaultRot,
					["interval"] = dto.Interval,
				});
			}
			return arr.ToJsonString();
		}

		/// <summary>线缆颜色表 JSON(id → 稳定 key / 本地化 key);表现层按 key 取基色。</summary>
		public static string WireColorsJson(IReadOnlyList<WireColorDto> colors)
		{
			var arr = new JsonArray();
			for (int i = 0; i < colors.Count; i++)
			{
				WireColorDto c = colors[i];
				arr.Add(new JsonObject
				{
					["id"] = (int)c.Id, ["key"] = c.Key, ["name_key"] = c.NameKey,
				});
			}
			return arr.ToJsonString();
		}

		/// <summary>机器快照行(机器列表/邻近查询共用);wire_color 是染色线缆的表现键。</summary>
		public static JsonObject MachineListRow(in MachineView v)
		{
			return new JsonObject
			{
				["id"] = (int)v.MachineId, ["ref"] = (int)v.MachineRef,
				["x"] = v.Cell.X, ["y"] = v.Cell.Y, ["state"] = (int)v.State,
				["rot"] = (int)v.Rot, ["signal"] = v.Signal, ["reason"] = (int)v.Reason,
				["busy"] = v.Busy, ["logic"] = v.LogicOn,
				["wire_color"] = (int)v.WireColor,
				["in"] = v.InputCount, ["out"] = v.OutputCount,
			};
		}
	}
}
