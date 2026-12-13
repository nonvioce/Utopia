using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 地块「种植计划」世界层图标：右上角一枚半透明作物缩略图，指定工人时右下角加金点。
/// 常驻创建、只切 Visible；不拾取输入、不查 ECS、不写模拟状态。
/// </summary>
public partial class PlotPlanMark : Node2D
{
    /// <summary>缩略图占一格的比例。</summary>
    public const float IconFraction = 0.45f;

    private const float IconInset = 2f;
    private const float DotSize = 6f;
    private const float DotInset = 3f;
    private static readonly Color Gold = new(1f, 0.82f, 0.24f);

    private Sprite2D _icon = null!;
    private bool _hasWorker;

    /// <summary>是否显示指定工人金点；smoke 只读断言。</summary>
    public bool HasWorkerDot => _hasWorker;

    public override void _Ready()
    {
        // 低于 CropLayerView 的真实作物精灵（ZIndex = 2），避免盖住作物。
        ZIndex = 1;
        Modulate = new Color(1f, 1f, 1f, 0.8f);
        Visible = false;

        float size = WorldMetrics.CellSize * IconFraction;
        _icon = new Sprite2D
        {
            Centered = false,
            Scale = new Vector2(size / WorldMetrics.SourceTile, size / WorldMetrics.SourceTile),
            Position = new Vector2(WorldMetrics.CellSize - size - IconInset, IconInset),
        };
        AddChild(_icon);
    }

    /// <summary>显示计划图标；贴图取 stage 0，工人点按计划只读切换。</summary>
    public void Show(CropDef definition, bool hasWorker)
    {
        _icon.Texture = ResourceCatalog.Instance.CropTexture(definition, 0, mature: false);
        if (_hasWorker != hasWorker)
        {
            _hasWorker = hasWorker;
            QueueRedraw();
        }

        Visible = true;
    }

    /// <summary>隐藏图标；不清贴图，下次显示直接换。</summary>
    public void HideMark()
    {
        _hasWorker = false;
        Visible = false;
    }

    public override void _Draw()
    {
        if (!_hasWorker)
        {
            return;
        }

        float x = WorldMetrics.CellSize - DotInset - DotSize;
        float y = WorldMetrics.CellSize - DotInset - DotSize;
        DrawRect(new Rect2(x, y, DotSize, DotSize), Gold);
    }
}
