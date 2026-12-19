using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 水岸静态高光 / 波纹：单节点 _Draw 批绘制，无子节点、无 _Process、无逐帧世界查询。
/// 只读一次 Tile 实体与四邻接掩码，像素风高光随 WorldTint 正常受季节/昼夜/雨天调制。
/// </summary>
public partial class WaterShoreFx : Node2D
{
    private const int North = 1;
    private const int East = 2;
    private const int South = 4;
    private const int West = 8;

    private static readonly Color ShoreHighlight = new(0.78f, 0.96f, 1.00f, 0.55f);
    private static readonly Color RippleDash = new(0.95f, 0.99f, 1.00f, 0.40f);

    private readonly List<WaterCell> _cells = new();
    private float _cellSize = WorldMetrics.CellSize;

    /// <summary>水面格数（只读 TileKind.Water）。</summary>
    public int WaterCellCount => _cells.Count;

    /// <summary>邻接非水的岸线边总数（四向累计）。</summary>
    public int ShoreEdgeCount { get; private set; }

    /// <summary>静态波纹短划总数（每水格 2 条）。</summary>
    public int RippleCount { get; private set; }

    /// <summary>子树节点数：仅自身一个节点；smoke 断言轻量。</summary>
    public int NodeCount => GetChildCount() + 1;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        SetProcess(false);
    }

    public void Bind(ISimulation sim, IWorldView world, MapDef map, float cellSize)
    {
        _cells.Clear();
        ShoreEdgeCount = 0;
        RippleCount = 0;
        _cellSize = cellSize;
        if (sim is null || world is null || map is null)
        {
            QueueRedraw();
            return;
        }

        var water = new HashSet<(int X, int Y)>();
        foreach (EntityId entity in world.EntitiesWith<Tile, GridPosition>())
        {
            if (world.Get<Tile>(entity).Kind != TileKind.Water)
            {
                continue;
            }

            GridPosition at = world.Get<GridPosition>(entity);
            water.Add((at.X, at.Y));
        }

        var ordered = new List<(int X, int Y)>(water);
        ordered.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        for (int i = 0; i < ordered.Count; i++)
        {
            (int x, int y) = ordered[i];
            int mask = 0;
            if (!water.Contains((x, y - 1)))
            {
                mask |= North;
            }

            if (!water.Contains((x + 1, y)))
            {
                mask |= East;
            }

            if (!water.Contains((x, y + 1)))
            {
                mask |= South;
            }

            if (!water.Contains((x - 1, y)))
            {
                mask |= West;
            }

            _cells.Add(new WaterCell(x, y, mask));
            ShoreEdgeCount += BitCount(mask);
            RippleCount += 2;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_cells.Count == 0)
        {
            return;
        }

        float cell = _cellSize;
        float thick = Mathf.Max(2f, cell / WorldMetrics.SourceTile);
        float inset = Mathf.Max(3f, cell / 16f);
        float margin = Mathf.Max(8f, cell / 6f);
        for (int i = 0; i < _cells.Count; i++)
        {
            WaterCell water = _cells[i];
            float x0 = water.X * cell;
            float y0 = water.Y * cell;
            if ((water.Mask & North) != 0)
            {
                DrawRect(
                    new Rect2(x0 + margin, y0 + inset, cell - margin * 2f, thick),
                    ShoreHighlight);
            }

            if ((water.Mask & East) != 0)
            {
                DrawRect(
                    new Rect2(x0 + cell - inset - thick, y0 + margin, thick, cell - margin * 2f),
                    ShoreHighlight);
            }

            if ((water.Mask & South) != 0)
            {
                DrawRect(
                    new Rect2(x0 + margin, y0 + cell - inset - thick, cell - margin * 2f, thick),
                    ShoreHighlight);
            }

            if ((water.Mask & West) != 0)
            {
                DrawRect(
                    new Rect2(x0 + inset, y0 + margin, thick, cell - margin * 2f),
                    ShoreHighlight);
            }

            // 静态波纹短划：按格坐标哈希确定性摆放，重开/读档不跳变。
            int roll = Hash(water.X, water.Y, 7);
            float upperX = x0 + margin + roll % 8;
            float upperY = y0 + cell * 0.34f + (roll >> 4) % 3;
            DrawRect(new Rect2(upperX, upperY, cell * 0.30f, thick), RippleDash);
            float lowerX = x0 + cell - margin - cell * 0.26f - (roll >> 8) % 6;
            float lowerY = y0 + cell * 0.66f + (roll >> 12) % 3;
            DrawRect(new Rect2(lowerX, lowerY, cell * 0.24f, thick), RippleDash);
        }
    }

    private static int BitCount(int mask)
    {
        int count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }

        return count;
    }

    private static int Hash(int x, int y, int salt)
    {
        unchecked
        {
            int hash = x * 374761393 + y * 668265263 + salt * 1442695041;
            hash = (hash ^ (hash >> 13)) * 1274126177;
            return (hash ^ (hash >> 16)) & 0x7fffffff;
        }
    }

    private readonly struct WaterCell
    {
        public WaterCell(int x, int y, int mask)
        {
            X = x;
            Y = y;
            Mask = mask;
        }

        public int X { get; }

        public int Y { get; }

        public int Mask { get; }
    }
}
