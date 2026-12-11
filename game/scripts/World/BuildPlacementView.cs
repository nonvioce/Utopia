using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.World;

/// <summary>建造模式：建筑放置 / 铺路 / 拆建筑 / 拆路。</summary>
public enum BuildPlacementKind
{
    None,
    Building,
    Road,
    DemolishBuilding,
    RemoveRoad,
}

/// <summary>
/// 建造放置高亮层：逐格调用 <see cref="ISimulation.Validate"/> 判断能否落子，
/// 只画半透明格子，不执行命令、不改世界。命令由 Main 统一转发给 SimHost。
/// </summary>
public partial class BuildPlacementView : Node2D
{
    private static readonly Color ValidFill = new(0.42f, 1f, 0.52f, 0.20f);
    private static readonly Color ValidBorder = new(0.48f, 1f, 0.58f, 0.85f);
    private static readonly Color OriginFill = new(0.42f, 1f, 0.52f, 0.42f);
    private static readonly Color RemoveFill = new(1f, 0.52f, 0.28f, 0.22f);
    private static readonly Color RemoveBorder = new(1f, 0.62f, 0.35f, 0.9f);

    private readonly List<Vector2I> _cells = new();
    private ISimulation? _sim;
    private MapDef? _map;
    private float _cellSize = 48f;

    public BuildPlacementKind Kind { get; private set; } = BuildPlacementKind.None;

    public string BuildingId { get; private set; } = string.Empty;

    public bool Active => Kind != BuildPlacementKind.None;

    /// <summary>当前高亮的可落子格数；smoke 与演示用它判断高亮是否真的算出来了。</summary>
    public int HighlightCount => _cells.Count;

    public override void _Ready()
    {
        // 高亮压在建筑/道路之上，拆除目标才看得见；不参与 y 排序。
        ZIndex = 40;
        Visible = false;
    }

    public void Bind(ISimulation sim, MapDef map, float cellSize)
    {
        _sim = sim;
        _map = map;
        _cellSize = cellSize;
        Cancel();
    }

    public void BeginBuilding(string buildingId)
    {
        Kind = BuildPlacementKind.Building;
        BuildingId = buildingId ?? string.Empty;
        Visible = true;
        Refresh();
    }

    public void BeginRoad()
    {
        Kind = BuildPlacementKind.Road;
        BuildingId = string.Empty;
        Visible = true;
        Refresh();
    }

    public void BeginDemolish()
    {
        Kind = BuildPlacementKind.DemolishBuilding;
        BuildingId = string.Empty;
        Visible = true;
        Refresh();
    }

    public void BeginRemoveRoad()
    {
        Kind = BuildPlacementKind.RemoveRoad;
        BuildingId = string.Empty;
        Visible = true;
        Refresh();
    }

    public void Cancel()
    {
        Kind = BuildPlacementKind.None;
        BuildingId = string.Empty;
        _cells.Clear();
        Visible = false;
        QueueRedraw();
    }

    /// <summary>按当前模式重算可落子格；命令执行后由 Main 调一次，不做每帧轮询。</summary>
    public void Refresh()
    {
        _cells.Clear();
        if (!Active || _sim is null || _map is null)
        {
            QueueRedraw();
            return;
        }

        switch (Kind)
        {
            case BuildPlacementKind.Building:
                CollectBuildingCells();
                break;

            case BuildPlacementKind.Road:
                CollectCells(new Func<int, int, ICommand>(static (x, y) => new PlaceRoad(x, y)));
                break;

            case BuildPlacementKind.DemolishBuilding:
                CollectCells(new Func<int, int, ICommand>(static (x, y) => new DemolishBuilding(x, y)));
                break;

            case BuildPlacementKind.RemoveRoad:
                CollectCells(new Func<int, int, ICommand>(static (x, y) => new RemoveRoad(x, y)));
                break;
        }

        QueueRedraw();
    }

    private void CollectBuildingCells()
    {
        if (_sim is null
            || !_sim.Content.Buildings.TryGet(BuildingId, out BuildingDef? definition, out _)
            || definition is null)
        {
            return;
        }

        for (int y = 0; y < _map!.Height; y++)
        {
            for (int x = 0; x < _map.Width; x++)
            {
                if (_sim.Validate(new PlaceBuilding(BuildingId, x, y)).IsSuccess)
                {
                    _cells.Add(new Vector2I(x, y));
                }
            }
        }
    }

    private void CollectCells(Func<int, int, ICommand> makeCommand)
    {
        for (int y = 0; y < _map!.Height; y++)
        {
            for (int x = 0; x < _map.Width; x++)
            {
                if (_sim!.Validate(makeCommand(x, y)).IsSuccess)
                {
                    _cells.Add(new Vector2I(x, y));
                }
            }
        }
    }

    public override void _Draw()
    {
        if (!Active || _cells.Count == 0)
        {
            return;
        }

        bool remove = Kind is BuildPlacementKind.DemolishBuilding or BuildPlacementKind.RemoveRoad;
        Color fill = remove ? RemoveFill : ValidFill;
        Color border = remove ? RemoveBorder : ValidBorder;

        for (int i = 0; i < _cells.Count; i++)
        {
            Rect2 rect = CellRect(_cells[i]);
            DrawRect(rect, fill);
            DrawRect(rect, border, filled: false, width: 2f);
        }

        if (Kind == BuildPlacementKind.Building && _cells.Count > 0)
        {
            DrawFootprintPreview(_cells[0]);
        }
    }

    /// <summary>建筑模式额外描一次第一块可放位置的完整占地，截图能看出 5×8 的体量。</summary>
    private void DrawFootprintPreview(Vector2I origin)
    {
        if (_sim is null
            || !_sim.Content.Buildings.TryGet(BuildingId, out BuildingDef? definition, out _)
            || definition is null)
        {
            return;
        }

        var rect = new Rect2(
            origin.X * _cellSize + 1f,
            origin.Y * _cellSize + 1f,
            definition.WidthCells * _cellSize - 2f,
            definition.HeightCells * _cellSize - 2f);
        DrawRect(rect, new Color(0.42f, 1f, 0.52f, 0.10f));
        DrawRect(rect, ValidBorder, filled: false, width: 3f);
        DrawRect(CellRect(origin), OriginFill);
    }

    private Rect2 CellRect(Vector2I cell) =>
        new(cell.X * _cellSize + 1f, cell.Y * _cellSize + 1f, _cellSize - 2f, _cellSize - 2f);
}
