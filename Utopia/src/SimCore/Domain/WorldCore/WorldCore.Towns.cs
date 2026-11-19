using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// 城镇建筑与 Boss 巢穴(M5):纯函数叠加到自然基底,不写存档。
    /// 玩家改造仍走 <see cref="WorldCore.GetBlock(Cell)"/> 的覆盖层(覆盖优先)。
    /// </summary>
    public sealed partial class WorldCore : IWorldQuery, ISaveSource
    {
        /// <summary>城镇干燥半径(格):城镇周边强制无水/无沙滩,保证可达。</summary>
        private const int TownDryRadius = 20;

        /// <summary>城镇中心(干燥半径判定用)。</summary>
        private Cell[] _townCenters = Array.Empty<Cell>();

        /// <summary>建筑矩形(绝对格坐标;后列覆盖前列)。</summary>
        private (int MinX, int MinY, int MaxX, int MaxY, ushort Block)[] _townRects =
            Array.Empty<(int, int, int, int, ushort)>();

        /// <summary>
        /// 世界内容(城镇建筑/NPC/Boss)开关:默认关(单元测试不受影响),
        /// SimHost 开档前打开;M5 测试显式打开。
        /// </summary>
        public bool WorldContentEnabled { get; set; }

        /// <summary>Boss 巢穴中心(未设置为 MaxValue)。</summary>
        private Cell _lairCell = new Cell(int.MaxValue, int.MaxValue);

        /// <summary>巢穴石墙半径(格;0 = 不生成)。</summary>
        private const int LairRadius = 4;

        /// <summary>从内容表构建城镇建筑矩形(构造期一次;数据缺省 = 无建筑)。</summary>
        private void BuildTownLayout()
        {
            var rects = new List<(int, int, int, int, ushort)>();
            var centers = new List<Cell>();
            for (ushort h = 1; h <= _content.TownCount; h++)
            {
                if (!_content.TryGetTown(h, out TownDto town)) continue;
                if (town.Id == 0) continue;
                centers.Add(new Cell(town.X, town.Y));
                for (int i = 0; i < town.Buildings.Length; i++)
                {
                    TownBuildingDto b = town.Buildings[i];
                    rects.Add((town.X + b.X, town.Y + b.Y,
                        town.X + b.X + b.W - 1, town.Y + b.Y + b.H - 1, b.BlockId));
                }
            }
            _townRects = rects.ToArray();
            _townCenters = centers.ToArray();
        }

        /// <summary>城镇干燥区(城镇周边 TownDryRadius 格不生成水域/沙滩)。</summary>
        internal bool IsTownDry(Cell c)
        {
            if (!WorldContentEnabled) return false;
            for (int i = 0; i < _townCenters.Length; i++)
            {
                int dx = Math.Abs(c.X - _townCenters[i].X);
                int dy = Math.Abs(c.Y - _townCenters[i].Y);
                if (dx <= TownDryRadius && dy <= TownDryRadius) return true;
            }
            return false;
        }

        /// <summary>
        /// 表现层雨雪遮蔽:城镇木质建筑内部(木地板矩形)视为有屋顶。
        /// 只读查询,不影响模拟;墙体等石砖矩形不算遮蔽(露天)。
        /// </summary>
        public bool IsSheltered(Cell c)
        {
            if (!WorldContentEnabled) return false;
            for (int i = _townRects.Length - 1; i >= 0; i--)
            {
                (int minX, int minY, int maxX, int maxY, ushort block) = _townRects[i];
                if (c.X >= minX && c.X <= maxX && c.Y >= minY && c.Y <= maxY)
                    return block == BlockIds.WoodFloor;
            }
            return false;
        }

        /// <summary>城镇建筑/Boss 巢穴覆盖;返回 0 = 无覆盖(用自然基底)。</summary>
        public ushort OverlayBlock(Cell c)
        {
            if (!WorldContentEnabled) return 0;
            // 后列覆盖前列(数据顺序即图层顺序)
            for (int i = _townRects.Length - 1; i >= 0; i--)
            {
                (int minX, int minY, int maxX, int maxY, ushort block) = _townRects[i];
                if (c.X >= minX && c.X <= maxX && c.Y >= minY && c.Y <= maxY) return block;
            }
            if (IsLairWall(c)) return BlockIds.Stone;
            return 0;
        }

        /// <summary>Boss 巢穴:石墙方环,南侧留 1 格入口(不可破坏层,防拆墙刷建材)。</summary>
        private bool IsLairWall(Cell c)
        {
            int cx = _lairCell.X;
            int cy = _lairCell.Y;
            if (cx == int.MaxValue || LairRadius <= 0) return false;
            int dx = c.X - cx;
            int dy = c.Y - cy;
            if (dx == 0 && dy == LairRadius) return false; // 入口
            bool ring = Math.Max(Math.Abs(dx), Math.Abs(dy)) == LairRadius;
            return ring;
        }

        /// <summary>设置 Boss 巢穴(新档时由 SimEngine 调用;必须在区块生成前)。</summary>
        public void SetBossLair(Cell cell) => _lairCell = cell;

        /// <summary>Boss 巢穴中心(未设置 = MaxValue)。</summary>
        public Cell BossLair => _lairCell;

        /// <summary>
        /// 从 origin 起按环向外找最近的指定群系可走格(确定性;找不到返回 MaxValue)。
        /// 用于把 Boss 巢穴固定到遗迹群系,避免写死坐标落在海里。
        /// </summary>
        public Cell FindBiomeCell(ushort biomeRef, Cell origin, int maxRadius)
        {
            if (biomeRef == 0) return new Cell(int.MaxValue, int.MaxValue);
            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(origin.X + dx, origin.Y + dy);
                        if (BiomeAt(c) != biomeRef) continue;
                        if (IsWaterCell(c, IsDrySpawn(c))) continue;
                        return c;
                    }
                }
            }
            return new Cell(int.MaxValue, int.MaxValue);
        }

        /// <summary>城镇 NPC 布置(相对中心 → 绝对格);内容缺省 = 空。</summary>
        public List<(Cell Cell, byte Role, byte NameIndex)> TownNpcSpawns()
        {
            var list = new List<(Cell, byte, byte)>();
            for (ushort h = 1; h <= _content.TownCount; h++)
            {
                if (!_content.TryGetTown(h, out TownDto town)) continue;
                for (int i = 0; i < town.Npcs.Length; i++)
                {
                    TownNpcDto n = town.Npcs[i];
                    list.Add((new Cell(town.X + n.X, town.Y + n.Y), n.Role, n.NameIndex));
                }
            }
            return list;
        }

        /// <summary>最近城镇中心(表现层/商店用;无城镇返回 (0,0))。</summary>
        public Cell NearestTownCenter(Cell from)
        {
            Cell best = new Cell(0, 0);
            int bestDist = int.MaxValue;
            for (ushort h = 1; h <= _content.TownCount; h++)
            {
                if (!_content.TryGetTown(h, out TownDto town)) continue;
                int d = Math.Max(Math.Abs(town.X - from.X), Math.Abs(town.Y - from.Y));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = new Cell(town.X, town.Y);
                }
            }
            return best;
        }
    }
}
