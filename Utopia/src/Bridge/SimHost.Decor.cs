using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using DomainWorld = SimCore.Domain.WorldCore;

namespace Utopia.Bridge
{
    /// <summary>
    /// N-012a 装饰物桥接面(只读查询 + C1 命令)。
    /// 表现层不维护装饰列表:放置数据始终由 SimCore 的 WorldCore 按锚点排序返回。
    /// 本文件属于表现层宿主,不改 SimCore。
    /// </summary>
    public partial class SimHost
    {
        // ==================== 只读查询 ====================

        /// <summary>
        /// HUD 装饰栏目录 [{handle,id,name,size_w,size_h,rotatable,category,theme,sort}]。
        /// 按 sort 升序;句柄 1 起连续,后续内容只追加。
        /// </summary>
        public string get_decor_catalog_json()
        {
            var rows = new List<(int Sort, JsonObject Row)>();
            if (_engine != null)
            {
                for (ushort h = 1; h <= _engine.Content.DecorCount; h++)
                {
                    if (!_engine.Content.TryGetDecor(h, out DecorDto dto)) continue;
                    rows.Add((dto.Sort, new JsonObject
                    {
                        ["handle"] = h,
                        ["id"] = dto.StringId,
                        ["name"] = dto.Name,
                        ["size_w"] = dto.SizeW,
                        ["size_h"] = dto.SizeH,
                        ["rotatable"] = dto.Rotatable,
                        ["category"] = DecorCategories.Name(dto.Category),
                        ["theme"] = dto.Theme,
                        ["sort"] = dto.Sort,
                    }));
                }
            }
            rows.Sort((a, b) => a.Sort != b.Sort
                ? a.Sort.CompareTo(b.Sort)
                : string.CompareOrdinal(a.Row["id"]?.GetValue<string>(), b.Row["id"]?.GetValue<string>()));
            var arr = new JsonArray();
            foreach (var row in rows) arr.Add(row.Row);
            return arr.ToJsonString();
        }

        /// <summary>
        /// 全部装饰放置 [{x,y,id(字符串),h(句柄),rot}]。
        /// 锚点 X 再 Y 升序 — WorldCore.CopyDecorPlacements 的确定性顺序。
        /// </summary>
        public string get_decor_placements_json()
        {
            var arr = new JsonArray();
            if (_engine == null) return arr.ToJsonString();
            var list = new List<DomainWorld.WorldCore.DecorPlacement>();
            _engine.WorldCore.CopyDecorPlacements(list);
            foreach (var p in list)
            {
                string id = _engine.Content.TryGetDecor(p.DecorRef, out DecorDto dto)
                    ? dto.StringId : string.Empty;
                arr.Add(new JsonObject
                {
                    ["x"] = p.Anchor.X,
                    ["y"] = p.Anchor.Y,
                    ["id"] = id,
                    ["h"] = p.DecorRef,
                    ["rot"] = p.Rotation,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>某格上的装饰 {x,y,id,h,rot};无装饰返回 "{}"(右键拆除/悬停用)。</summary>
        public string get_decor_at_json(int x, int y)
        {
            if (_engine == null) return "{}";
            if (!_engine.WorldCore.TryGetDecorAt(new Cell(x, y), out var p)) return "{}";
            string id = _engine.Content.TryGetDecor(p.DecorRef, out DecorDto dto)
                ? dto.StringId : string.Empty;
            return new JsonObject
            {
                ["x"] = p.Anchor.X,
                ["y"] = p.Anchor.Y,
                ["id"] = id,
                ["h"] = p.DecorRef,
                ["rot"] = p.Rotation,
            }.ToJsonString();
        }

        /// <summary>
        /// 放置预览校验(与 0x111 同规则):已加载 + 朝向合法 + footprint 无同层装饰。
        /// 建造距离由输入层另查(CanPlaceDecor 本身不读玩家位置)。
        /// </summary>
        public bool can_place_decor(int x, int y, int handle, int rotation)
            => _engine != null
               && _engine.WorldCore.CanPlaceDecor(new Cell(x, y), (ushort)handle, (byte)rotation);

        // ==================== C1 命令(与方块放置同一路径) ====================

        /// <summary>放置装饰:payload 低 16 位 = 句柄,bit16–23 = 朝向。</summary>
        public void decor_place(int x, int y, int handle, int rotation)
            => Cmd(CommandIds.PlaceDecor, x, y, (handle & 0xFFFF) | ((rotation & 3) << 16));

        /// <summary>旋转装饰:payload 低 8 位 = 目标朝向(绝对)。</summary>
        public void decor_rotate(int x, int y, int rotation)
            => Cmd(CommandIds.RotateDecor, x, y, rotation & 3);

        /// <summary>移除装饰:A/B 可为 footprint 内任意一格。</summary>
        public void decor_remove(int x, int y) => Cmd(CommandIds.RemoveDecor, x, y, 0);
    }
}
