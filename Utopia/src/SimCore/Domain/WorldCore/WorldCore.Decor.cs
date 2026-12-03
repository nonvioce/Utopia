using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Domain.WorldCore
{
    /// <summary>0x111 放置请求载荷。</summary>
    public readonly struct DecorPlacePayload
    {
        public readonly Cell Anchor;
        public readonly ushort DecorRef;
        public readonly byte Rotation;
        public readonly EntityId Actor;

        public DecorPlacePayload(Cell anchor, ushort decorRef, byte rotation, EntityId actor)
        {
            Anchor = anchor;
            DecorRef = decorRef;
            Rotation = rotation;
            Actor = actor;
        }
    }

    /// <summary>0x112 旋转请求载荷(Cell 可为 footprint 内任意一格)。</summary>
    public readonly struct DecorRotatePayload
    {
        public readonly Cell Cell;
        public readonly byte Rotation;
        public readonly EntityId Actor;

        public DecorRotatePayload(Cell cell, byte rotation, EntityId actor)
        {
            Cell = cell;
            Rotation = rotation;
            Actor = actor;
        }
    }

    /// <summary>0x113 移除请求载荷(Cell 可为 footprint 内任意一格)。</summary>
    public readonly struct DecorRemovePayload
    {
        public readonly Cell Cell;
        public readonly EntityId Actor;

        public DecorRemovePayload(Cell cell, EntityId actor)
        {
            Cell = cell;
            Actor = actor;
        }
    }

    /// <summary>0x11F 变更事实载荷(0x114 移除事实复用:DecorRef=被移除件)。</summary>
    public readonly struct DecorChangedPayload
    {
        public readonly Cell Anchor;
        public readonly ushort DecorRef;
        public readonly byte Rotation;
        public readonly EntityId Actor;

        public DecorChangedPayload(Cell anchor, ushort decorRef, byte rotation, EntityId actor)
        {
            Anchor = anchor;
            DecorRef = decorRef;
            Rotation = rotation;
            Actor = actor;
        }
    }

    /// <summary>
    /// N-012a 装饰物层:纯表现物件,可与方块同格叠放(如墙上挂画),不参与碰撞/通行/寻路。
    /// 同一格同层只允许一个装饰;1×2 占两格,旋转 90°/270° 交换宽高(锚点仍为左上格)。
    /// 状态随 world 分节入存档;旧档无 decor 字段 = 空装饰层。
    /// </summary>
    public sealed partial class WorldCore
    {
        /// <summary>一次装饰物放置(锚点 = 左上格;footprint 由 DTO + 朝向决定)。</summary>
        public readonly struct DecorPlacement
        {
            public readonly Cell Anchor;
            public readonly ushort DecorRef;
            public readonly byte Rotation;

            public DecorPlacement(Cell anchor, ushort decorRef, byte rotation)
            {
                Anchor = anchor;
                DecorRef = decorRef;
                Rotation = rotation;
            }
        }

        // ==================== 状态 ====================

        /// <summary>锚点 → 放置(枚举/存档用;迭代前必须排序以保证确定性)。</summary>
        private readonly Dictionary<Cell, DecorPlacement> _decorByAnchor =
            new Dictionary<Cell, DecorPlacement>();

        /// <summary>footprint 每格 → 所属放置(查询「某格有什么装饰」)。</summary>
        private readonly Dictionary<Cell, DecorPlacement> _decorByCell =
            new Dictionary<Cell, DecorPlacement>();

        /// <summary>装饰物数量(按锚点计)。</summary>
        public int DecorCount => _decorByAnchor.Count;

        // ==================== 请求处理 ====================

        /// <summary>0x111 装饰物放置:校验 → 落层 → 0x11F。</summary>
        public void OnDecorPlaceRequest(in SimEvent ev)
        {
            var p = _arena.GetRef<DecorPlacePayload>(ev.Payload);
            if (!ValidateDecorActor(p.Actor, p.Anchor)) return;
            if (!_content.TryGetDecor(p.DecorRef, out DecorDto dto))
            {
                SimLog.Debug($"0x111 拒绝:装饰 {p.DecorRef} 不存在");
                return;
            }
            if (!IsRotationValid(in dto, p.Rotation))
            {
                SimLog.Debug($"0x111 拒绝:装饰 {dto.StringId} 朝向 {p.Rotation} 非法");
                return;
            }
            if (!CanPlaceDecor(p.Anchor, p.DecorRef, p.Rotation))
            {
                SimLog.Debug($"0x111 拒绝:格 {p.Anchor} 不可放置装饰(未加载/已占用)");
                return;
            }
            var placement = new DecorPlacement(p.Anchor, p.DecorRef, p.Rotation);
            AddDecorPlacement(in placement);
            PublishDecorChanged(in placement, p.Actor);
        }

        /// <summary>0x112 装饰物旋转:目标朝向绝对指定;footprint 冲突时保持原朝向。</summary>
        public void OnDecorRotateRequest(in SimEvent ev)
        {
            var p = _arena.GetRef<DecorRotatePayload>(ev.Payload);
            if (!_decorByCell.TryGetValue(p.Cell, out DecorPlacement placement))
            {
                SimLog.Debug($"0x112 拒绝:格 {p.Cell} 没有装饰");
                return;
            }
            // 契约:请求格可为 footprint 内任意一格(不强制锚点),距离按点击格校验。
            if (!ValidateDecorActor(p.Actor, p.Cell)) return;
            if (!_content.TryGetDecor(placement.DecorRef, out DecorDto dto)) return;
            if (!dto.Rotatable)
            {
                SimLog.Debug($"0x112 拒绝:装饰 {dto.StringId} 不可旋转");
                return;
            }
            if (p.Rotation > 3)
            {
                SimLog.Debug($"0x112 拒绝:朝向 {p.Rotation} 越界");
                return;
            }
            if (p.Rotation == placement.Rotation)
            {
                SimLog.Debug($"0x112 忽略:朝向未变化({p.Rotation})");
                return;
            }
            if (!FootprintFree(placement.Anchor, in dto, p.Rotation, placement.Anchor))
            {
                SimLog.Debug($"0x112 拒绝:旋转后 footprint 与其它装饰重叠");
                return;
            }
            RemoveDecorPlacement(in placement);
            var updated = new DecorPlacement(placement.Anchor, placement.DecorRef, p.Rotation);
            AddDecorPlacement(in updated);
            PublishDecorChanged(in updated, p.Actor);
        }

        /// <summary>0x113 装饰物移除:按 footprint 内任意一格定位 → 移除 → 0x114。</summary>
        public void OnDecorRemoveRequest(in SimEvent ev)
        {
            var p = _arena.GetRef<DecorRemovePayload>(ev.Payload);
            if (!_decorByCell.TryGetValue(p.Cell, out DecorPlacement placement))
            {
                SimLog.Debug($"0x113 拒绝:格 {p.Cell} 没有装饰");
                return;
            }
            // 契约:请求格可为 footprint 内任意一格(不强制锚点),距离按点击格校验。
            if (!ValidateDecorActor(p.Actor, p.Cell)) return;
            RemoveDecorPlacement(in placement);
            PublishDecorRemoved(in placement, p.Actor);
        }

        /// <summary>放置校验(桥/预览共用):已加载 + 朝向合法 + footprint 无同层装饰。</summary>
        public bool CanPlaceDecor(Cell anchor, ushort decorRef, byte rotation)
        {
            if (!_content.TryGetDecor(decorRef, out DecorDto dto)) return false;
            if (!IsRotationValid(in dto, rotation)) return false;
            int w = dto.FootprintW(rotation);
            int h = dto.FootprintH(rotation);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    if (!IsCellLoaded(new Cell(anchor.X + dx, anchor.Y + dy))) return false;
                }
            }
            return FootprintFree(anchor, in dto, rotation, DecorNoIgnoreAnchor);
        }

        /// <summary>某格上的装饰(0x11F 后的只读查询;返回所属放置的锚点/朝向)。</summary>
        public bool TryGetDecorAt(Cell cell, out DecorPlacement placement)
            => _decorByCell.TryGetValue(cell, out placement);

        /// <summary>全部放置(按锚点 X/Y 升序,确定性;供桥与存档)。</summary>
        public void CopyDecorPlacements(List<DecorPlacement> destination)
        {
            destination.Clear();
            destination.AddRange(_decorByAnchor.Values);
            destination.Sort((a, b) => a.Anchor.X != b.Anchor.X
                ? a.Anchor.X.CompareTo(b.Anchor.X)
                : a.Anchor.Y.CompareTo(b.Anchor.Y));
        }

        // ==================== 内部 ====================

        /// <summary>不忽略任何锚点的哨兵值(避免默认 Cell(0,0) 误当自身)。</summary>
        private static readonly Cell DecorNoIgnoreAnchor = new Cell(int.MinValue, int.MinValue);

        /// <summary>存档坐标上限(远超可达世界范围;防止极端值 + footprint 溢出回绕)。</summary>
        private const int MaxDecorCoord = 1_000_000;

        /// <summary>建造距离按请求格(放置=锚点;旋转/移除=点击格)校验。</summary>
        private bool ValidateDecorActor(EntityId actor, Cell cell)
        {
            if (!actor.IsValid || !_world.Exists(actor)) return false;
            ref CompPosition pos = ref _world.Get<CompPosition>(actor);
            return GridMath.Chebyshev(pos.Cell, cell) <= BuildReach;
        }

        private static bool IsRotationValid(in DecorDto dto, byte rotation)
        {
            if (rotation > 3) return false;
            return dto.Rotatable || rotation == 0;
        }

        /// <summary>footprint 是否无同层装饰;ignoreAnchor 用于旋转时忽略自身。</summary>
        private bool FootprintFree(Cell anchor, in DecorDto dto, byte rotation, Cell ignoreAnchor)
        {
            int w = dto.FootprintW(rotation);
            int h = dto.FootprintH(rotation);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    Cell c = new Cell(anchor.X + dx, anchor.Y + dy);
                    if (_decorByCell.TryGetValue(c, out DecorPlacement other)
                        && other.Anchor != ignoreAnchor)
                        return false;
                }
            }
            return true;
        }

        private void AddDecorPlacement(in DecorPlacement placement)
        {
            if (!_content.TryGetDecor(placement.DecorRef, out DecorDto dto)) return;
            _decorByAnchor[placement.Anchor] = placement;
            int w = dto.FootprintW(placement.Rotation);
            int h = dto.FootprintH(placement.Rotation);
            for (int dy = 0; dy < h; dy++)
                for (int dx = 0; dx < w; dx++)
                    _decorByCell[new Cell(placement.Anchor.X + dx, placement.Anchor.Y + dy)] = placement;
        }

        private void RemoveDecorPlacement(in DecorPlacement placement)
        {
            _decorByAnchor.Remove(placement.Anchor);
            if (!_content.TryGetDecor(placement.DecorRef, out DecorDto dto)) return;
            int w = dto.FootprintW(placement.Rotation);
            int h = dto.FootprintH(placement.Rotation);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    Cell c = new Cell(placement.Anchor.X + dx, placement.Anchor.Y + dy);
                    if (_decorByCell.TryGetValue(c, out DecorPlacement owner)
                        && owner.Anchor == placement.Anchor)
                        _decorByCell.Remove(c);
                }
            }
        }

        private void PublishDecorChanged(in DecorPlacement placement, EntityId actor)
        {
            var payload = new DecorChangedPayload(placement.Anchor, placement.DecorRef,
                placement.Rotation, actor);
            uint handle = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.DecorChanged, default, actor,
                Fp32.Zero, handle));
        }

        private void PublishDecorRemoved(in DecorPlacement placement, EntityId actor)
        {
            var payload = new DecorChangedPayload(placement.Anchor, placement.DecorRef,
                placement.Rotation, actor);
            uint handle = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.DecorRemoved, default, actor,
                Fp32.Zero, handle));
        }

        // ==================== 存档 ====================

        /// <summary>清空装饰层(读档 / 开新档共用;不止 LoadDecorSave 一条路径)。</summary>
        private void ClearDecorForLoad()
        {
            _decorByAnchor.Clear();
            _decorByCell.Clear();
        }

        /// <summary>写出装饰层(按锚点排序;旧档无该字段 = 空)。</summary>
        private void WriteDecorSave(JsonObject section)
        {
            var arr = new JsonArray();
            var list = new List<DecorPlacement>();
            CopyDecorPlacements(list);
            for (int i = 0; i < list.Count; i++)
            {
                DecorPlacement p = list[i];
                arr.Add(new JsonObject
                {
                    ["x"] = p.Anchor.X,
                    ["y"] = p.Anchor.Y,
                    ["id"] = p.DecorRef,
                    ["rot"] = p.Rotation,
                });
            }
            section["decor"] = arr;
        }

        /// <summary>读回装饰层:未知 id / 越界朝向 / footprint 冲突条目整条跳过。</summary>
        private void LoadDecorSave(JsonObject? section)
        {
            ClearDecorForLoad();
            if (section?["decor"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject o) continue;
                if (o["x"] is not JsonValue xv || !xv.TryGetValue(out int x)) continue;
                if (o["y"] is not JsonValue yv || !yv.TryGetValue(out int y)) continue;
                if (x < -MaxDecorCoord || x > MaxDecorCoord) continue;
                if (y < -MaxDecorCoord || y > MaxDecorCoord) continue;
                // 句柄必须落在 ushort 内,否则强转会别名到另一件装饰。
                if (o["id"] is not JsonValue iv || !iv.TryGetValue(out int id)
                    || id <= 0 || id > ushort.MaxValue) continue;
                if (o["rot"] is not JsonValue rv || !rv.TryGetValue(out int rot)) continue;
                if (!_content.TryGetDecor((ushort)id, out DecorDto dto)) continue;
                if (rot < 0 || rot > 3) continue;
                if (!dto.Rotatable && rot != 0) continue;
                var anchor = new Cell(x, y);
                if (!FootprintFree(anchor, in dto, (byte)rot, DecorNoIgnoreAnchor)) continue;
                AddDecorPlacement(new DecorPlacement(anchor, (ushort)id, (byte)rot));
            }
        }
    }
}
