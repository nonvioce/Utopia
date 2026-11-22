using System;
using System.Text.Json.Nodes;
using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    /// <summary>
    /// 玩家变异只读视图(B5-b):句柄 + 内容 ID + 显示名 + 获得来源。
    /// 列表顺序 = 获得顺序(不排序),供 HUD 稳定显示。
    /// </summary>
    public readonly struct MutationView
    {
        /// <summary>变异句柄。</summary>
        public readonly ushort Id;
        /// <summary>内容 ID(mutation:*)。</summary>
        public readonly string StringId;
        /// <summary>显示名(data/mutations 的 name)。</summary>
        public readonly string Name;
        /// <summary>获得来源(0 随机 / 1 药物 / 2 环境 / 3 调试;沿用 0x106 载荷口径)。</summary>
        public readonly byte Source;

        public MutationView(ushort id, string stringId, string name, byte source)
        {
            Id = id;
            StringId = stringId ?? string.Empty;
            Name = name ?? string.Empty;
            Source = source;
        }
    }

    /// <summary>
    /// 变异视图 JSON(B5-b Bridge 查询与单测共用):[{id,string_id,name,source}]。
    /// 空列表固定输出 "[]"(不是 null)。
    /// </summary>
    public static class MutationViewJson
    {
        /// <summary>Bridge 查询入口:无效实体/空列表均输出 "[]"。</summary>
        public static string BuildPlayer(IEntityQuery? entities, EntityId player)
        {
            if (entities == null || !player.IsValid) return "[]";
            return Build(entities.MutationViewsOf(player));
        }

        public static string Build(ReadOnlySpan<MutationView> rows)
        {
            var arr = new JsonArray();
            for (int i = 0; i < rows.Length; i++)
            {
                MutationView row = rows[i];
                arr.Add(new JsonObject
                {
                    ["id"] = (int)row.Id,
                    ["string_id"] = row.StringId,
                    ["name"] = row.Name,
                    ["source"] = (int)row.Source,
                });
            }
            return arr.ToJsonString();
        }
    }
}
