using System.Collections.Generic;
using Funfun.Game.Assets;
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
/// 只画半透明格子与建筑虚影，不执行命令、不改世界。命令由 Main 统一转发给 SimHost。
/// </summary>
public partial class BuildPlacementView : Node2D
{
    private static readonly Color ValidFill = new(0.24f, 1f, 0.50f, 0.30f);
    private static readonly Color ValidBorder = new(0.52f, 1f, 0.68f, 0.95f);
    private static readonly Color OriginFill = new(0.24f, 1f, 0.50f, 0.52f);
    private static readonly Color InvalidFill = new(1f, 0.30f, 0.24f, 0.10f);
    private static readonly Color InvalidBorder = new(1f, 0.40f, 0.32f, 0.42f);
    private static readonly Color RemoveFill = new(1f, 0.52f, 0.28f, 0.26f);
    private static readonly Color RemoveBorder = new(1f, 0.62f, 0.35f, 0.95f);
    private static readonly Color HoverValidFill = new(0.24f, 1f, 0.50f, 0.34f);
    private static readonly Color HoverInvalidFill = new(1f, 0.28f, 0.22f, 0.34f);
    private static readonly Color HoverValidBorder = new(0.55f, 1f, 0.72f, 1f);
    private static readonly Color HoverInvalidBorder = new(1f, 0.38f, 0.30f, 1f);

    private readonly List<Vector2I> _cells = new();
    private readonly List<Vector2I> _invalidCells = new();
    private ISimulation? _sim;
    private MapDef? _map;
    private float _cellSize = 48f;
    private bool _hasHover;
    private Vector2I _hover;
    private bool _hoverValid;

    public BuildPlacementKind Kind { get; private set; } = BuildPlacementKind.None;

    public string BuildingId { get; private set; } = string.Empty;

    public bool Active => Kind != BuildPlacementKind.None;

    /// <summary>当前高亮的可落子格数；smoke 与演示用它判断高亮是否真的算出来了。</summary>
    public int HighlightCount => _cells.Count;

    /// <summary>建筑模式下不可落子的左上角格数；UI 画红格提示，不执行任何命令。</summary>
    public int InvalidCount => _invalidCells.Count;

    public bool HoverActive => _hasHover;

    public bool HoverValid => _hoverValid;

    public Vector2I HoverCell => _hover;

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
        ClearHover();
        Refresh();
    }

    public void BeginRoad()
    {
        Kind = BuildPlacementKind.Road;
        BuildingId = string.Empty;
        Visible = true;
        ClearHover();
        Refresh();
    }

    public void BeginDemolish()
    {
        Kind = BuildPlacementKind.DemolishBuilding;
        BuildingId = string.Empty;
        Visible = true;
        ClearHover();
        Refresh();
    }

    public void BeginRemoveRoad()
    {
        Kind = BuildPlacementKind.RemoveRoad;
        BuildingId = string.Empty;
        Visible = true;
        ClearHover();
        Refresh();
    }

    public void Cancel()
    {
        Kind = BuildPlacementKind.None;
        BuildingId = string.Empty;
        _cells.Clear();
        _invalidCells.Clear();
        ClearHover();
        Visible = false;
        QueueRedraw();
    }

    /// <summary>设置鼠标悬停的落子左上角格；只缓存位置并重算一次 Validate，不做每帧全图扫描。</summary>
    public void SetHoverCell(int x, int y)
    {
        if (!Active || _map is null)
        {
            return;
        }

        if (x < 0 || y < 0 || x >= _map.Width || y >= _map.Height)
        {
            ClearHover();
            return;
        }

        var cell = new Vector2I(x, y);
        if (_hasHover && _hover == cell)
        {
            return;
        }

        _hasHover = true;
        _hover = cell;
        UpdateHoverValidity();
        QueueRedraw();
    }

    public void ClearHover()
    {
        if (!_hasHover)
        {
            return;
        }

        _hasHover = false;
        _hoverValid = false;
        QueueRedraw();
    }

    /// <summary>截图/自测用：取离目标格最近的可落子格，避免演示自己复制一套可放性规则。</summary>
    public bool TryGetHighlightNear(int x, int y, out Vector2I cell)
    {
        cell = default;
        if (_cells.Count == 0)
        {
            return false;
        }

        long best = long.MaxValue;
        for (int i = 0; i < _cells.Count; i++)
        {
            long dx = _cells[i].X - x;
            long dy = _cells[i].Y - y;
            long distance = dx * dx + dy * dy;
            if (distance < best)
            {
                best = distance;
                cell = _cells[i];
            }
        }

        return true;
    }

    /// <summary>按当前模式重算可落子格；命令执行后由 Main 调一次，不做每帧轮询。</summary>
    public void Refresh()
    {
        _cells.Clear();
        _invalidCells.Clear();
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

        UpdateHoverValidity();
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
                else
                {
                    _invalidCells.Add(new Vector2I(x, y));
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

    private void UpdateHoverValidity()
    {
        _hoverValid = false;
        if (!_hasHover || _sim is null)
        {
            return;
        }

        _hoverValid = Kind switch
        {
            BuildPlacementKind.Building => BuildingId.Length > 0
                && _sim.Validate(new PlaceBuilding(BuildingId, _hover.X, _hover.Y)).IsSuccess,
            BuildPlacementKind.Road => _sim.Validate(new PlaceRoad(_hover.X, _hover.Y)).IsSuccess,
            BuildPlacementKind.DemolishBuilding =>
                _sim.Validate(new DemolishBuilding(_hover.X, _hover.Y)).IsSuccess,
            BuildPlacementKind.RemoveRoad => _sim.Validate(new RemoveRoad(_hover.X, _hover.Y)).IsSuccess,
            _ => false,
        };
    }

    public override void _Draw()
    {
        if (!Active || (_cells.Count == 0 && _invalidCells.Count == 0 && !_hasHover))
        {
            return;
        }

        bool remove = Kind is BuildPlacementKind.DemolishBuilding or BuildPlacementKind.RemoveRoad;

        // 建筑模式先把全图不可落子的左上角格铺成淡红：截图/实际游玩都能一眼分清绿与红。
        if (Kind == BuildPlacementKind.Building)
        {
            DrawCells(_invalidCells, InvalidFill, InvalidBorder, 1f, 1f);
        }

        DrawCells(
            _cells,
            remove ? RemoveFill : ValidFill,
            remove ? RemoveBorder : ValidBorder,
            1f,
            2f);

        if (Kind == BuildPlacementKind.Building && _hasHover)
        {
            DrawHover();
        }
    }

    private void DrawCells(
        List<Vector2I> cells,
        Color fill,
        Color border,
        float inset,
        float borderWidth)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            Rect2 rect = CellRect(cells[i], inset);
            DrawRect(rect, fill);
            DrawRect(rect, border, filled: false, width: borderWidth);
        }
    }

    /// <summary>鼠标悬停位置：占地轮廓 + 逐格红/绿 + 半透明建筑虚影。</summary>
    private void DrawHover()
    {
        if (_sim is null
            || !_sim.Content.Buildings.TryGet(BuildingId, out BuildingDef? definition, out _)
            || definition is null)
        {
            return;
        }

        Color fill = _hoverValid ? HoverValidFill : HoverInvalidFill;
        Color border = _hoverValid ? HoverValidBorder : HoverInvalidBorder;
        int width = Mathf.Max(1, definition.WidthCells);
        int height = Mathf.Max(1, definition.HeightCells);
        var footprint = new Rect2(
            _hover.X * _cellSize,
            _hover.Y * _cellSize,
            width * _cellSize,
            height * _cellSize);
        DrawRect(footprint, fill);
        DrawRect(footprint, border, filled: false, width: 3f);

        // 逐格细边：让「占地轮廓」在截图里能数出 3×3 / 5×8。
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Rect2 cell = CellRect(new Vector2I(_hover.X + x, _hover.Y + y), 1f);
                DrawRect(cell, border, filled: false, width: 1f);
            }
        }

        Texture2D texture = ResourceCatalog.Instance.BuildingTexture(definition.Id);
        Vector2 size = texture.GetSize() * WorldMetrics.Scale;
        var ghost = new Rect2(
            (_hover.X + width * 0.5f) * _cellSize - size.X * 0.5f,
            (_hover.Y + height) * _cellSize - size.Y,
            size.X,
            size.Y);
        Color tint = _hoverValid
            ? new Color(1f, 1f, 1f, 0.58f)
            : new Color(1f, 0.68f, 0.62f, 0.52f);
        DrawTextureRect(texture, ghost, tile: false, modulate: tint);

        DrawRect(CellRect(_hover, 1f), OriginFill);
    }

    private Rect2 CellRect(Vector2I cell, float inset) =>
        new(
            cell.X * _cellSize + inset,
            cell.Y * _cellSize + inset,
            _cellSize - inset * 2f,
            _cellSize - inset * 2f);
}
