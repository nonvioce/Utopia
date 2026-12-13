using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 选中地块的世界层标签：挂在 HUD 顶层的屏幕空间 overlay 上，只做投影与跟随。
/// 订阅链路仍是 WorldRoot.PlotSelected → Main → Hud.ShowPlot/ClearSelection，
/// 并复用 Hud 现有 10 tick 节拍刷新文案；不建事件总线、不引 Autoload。
/// </summary>
public partial class Hud
{
    private const float TagGap = 12f;
    private const float TagMargin = 36f;

    private Control _plotTagOverlay = null!;
    private PlotTag _plotTag = null!;
    private Control _topBar = null!;
    private Vector2 _plotTagCell;
    private bool _plotTagPlaced;

    /// <summary>smoke/fontcheck：标签是否可见。</summary>
    public bool PlotTagVisible => _plotTag is not null && _plotTag.Visible;

    /// <summary>smoke/fontcheck：标签当前文案。</summary>
    public string PlotTagText => _plotTag?.Text ?? string.Empty;

    /// <summary>smoke/fontcheck：标签屏幕空间矩形。</summary>
    public Rect2 PlotTagRect => _plotTag?.ScreenRect ?? default;

    /// <summary>10 tick / 自测用：按当前选中地块重读只读快照并刷新文案。</summary>
    public void RefreshPlotTagFromWorld()
    {
        // 以 WorldRoot 的选中态为准：采集点/车辆等选中会把地块选中清零，
        // 不能拿 Hud 自己的 _selectedPlot 猜，否则标签会挂着一块已不是选中的地。
        int plotId = _world?.SelectedPlot ?? 0;
        if (plotId == 0)
        {
            HidePlotTag();
            return;
        }

        ShowPlotTag(_world!.GetPlotInfo(plotId));
    }

    private void ReadyPlotTag()
    {
        _topBar = GetNode<Control>("SafeMargin/VBox/TopBar");
        _plotTagOverlay = new Control
        {
            Name = "PlotTagOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_plotTagOverlay);
        _plotTagOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _plotTag = new PlotTag { Name = "PlotTag" };
        _plotTagOverlay.AddChild(_plotTag);
    }

    private void ShowPlotTag(PlotInfo info)
    {
        if (info.IsEmpty || _plotTag is null)
        {
            HidePlotTag();
            return;
        }

        _plotTagPlaced = true;
        _plotTagCell = new Vector2(
            (info.X + 0.5f) * WorldRoot.CellSize,
            (info.Y + 0.5f) * WorldRoot.CellSize);
        _plotTag.ShowTag(info);
        UpdatePlotTagPosition();
    }

    private void HidePlotTag()
    {
        _plotTagPlaced = false;
        _plotTag?.HideTag();
    }

    /// <summary>
    /// 每帧唯一开销：一次 canvas transform 乘法 + 一次标量缩放。只读缓存的格中心，
    /// 不查 ECS；相机平移/缩放后标签跟着走。
    /// </summary>
    private void UpdatePlotTagPosition()
    {
        if (_plotTag is null || !_plotTag.Visible || !_plotTagPlaced)
        {
            return;
        }

        Transform2D canvas = GetViewport().GetCanvasTransform();
        Vector2 screen = canvas * _plotTagCell;
        float halfCell = WorldRoot.CellSize * Mathf.Abs(canvas.Scale.Y) * 0.5f;
        Vector2 size = _plotTag.Size;

        float x = screen.X - size.X * 0.5f;
        float plotTop = screen.Y - halfCell;
        float y = plotTop - TagGap - size.Y;
        float topLimit = _topBar.GlobalPosition.Y + _topBar.Size.Y + 4f;
        if (y < topLimit)
        {
            // 贴近顶栏时翻到地块下方，避免标签被顶栏盖住；其余情况保持「上方居中 12px」。
            y = screen.Y + halfCell + TagGap;
        }

        float viewportWidth = GetViewport().GetVisibleRect().Size.X;
        float maxX = Mathf.Max(TagMargin, viewportWidth - size.X - TagMargin);
        x = Mathf.Clamp(x, TagMargin, maxX);
        // 屏幕空间落点取整：相机 cover zoom 不是整数时，投影结果会带小数。
        _plotTag.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
    }
}
