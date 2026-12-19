using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的作物详情部分：种子面板标题行「详情」入口与只读浮层，不改模拟状态。</summary>
public partial class Hud
{
    private Control _cropDetailOverlay = null!;
    private CropDetailPanel _cropDetailPanel = null!;
    private ColorRect _cropDetailBackdrop = null!;
    private Button _seedDetailButton = null!;
    private bool _cropDetailOpen;

    public bool CropDetailOpen => _cropDetailOpen;

    public string CropDetailTitle => _cropDetailPanel.TitleText;

    public string CropDetailKind => _cropDetailPanel.KindText;

    public int CropDetailRowCount => _cropDetailPanel.RowCount;

    public string CropDetailRowText(int index) => _cropDetailPanel.RowTextAt(index);

    public bool SeedDetailEnabled =>
        _seedPanel.Visible && _seedDetailButton is not null && !_seedDetailButton.Disabled;

    /// <summary>smoke/演示用：走与点击「详情」按钮相同的信号链路。</summary>
    public void PressSeedDetail() =>
        _seedDetailButton.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>_Ready 期间取详情浮层与种子详情按钮并接线；只此一处初始化。</summary>
    private void ReadyCropDetail()
    {
        InitDetailOverlay(
            "Crop",
            ref _cropDetailOverlay,
            ref _cropDetailBackdrop,
            ref _cropDetailPanel);
        _seedDetailButton = GetNode<Button>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedHeader/SeedDetailButton");
        UiStyles.ApplyCompactButtonStyle(_seedDetailButton);
        _cropDetailPanel.CloseRequested += CloseCropDetail;
        _cropDetailBackdrop.GuiInput += OnCropDetailBackdropInput;
        _seedDetailButton.Pressed += () => OpenCropDetail(_currentCropId);
    }

    /// <summary>
    /// 打开作物详情：只在种子面板已开且内容表命中时打开；
    /// 解锁态取 Rules.Unlocks，未解锁提示复用种子面板的 UnlockHint，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenCropDetail(string cropId)
    {
        if (!SeedPanelOpen || _host is null || string.IsNullOrEmpty(cropId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Crops.TryGet(cropId, out CropDef? definition, out _)
            || definition is null)
        {
            return;
        }

        bool unlocked = content.Crops.TryGetHandle(cropId, out int handle)
            && simulation.Rules.Unlocks.IsCropAllowed(handle);
        string unlockHint = unlocked ? string.Empty : UnlockHint(simulation, definition);
        IReadOnlyList<SeasonDef> seasons = content.Calendar.Seasons;
        var seasonNames = new List<string>(seasons.Count);
        for (int i = 0; i < seasons.Count; i++)
        {
            seasonNames.Add(seasons[i].Name ?? string.Empty);
        }

        DetailRow[] rows = CropDetailText.Rows(
            definition,
            simulation.Calendar.TicksPerHour,
            unlocked,
            unlockHint,
            seasonNames);

        _cropDetailPanel.Show(
            definition.Name ?? string.Empty,
            CropDetailText.KindText,
            rows);
        ShowDetailOverlay(_cropDetailOverlay, _cropDetailPanel, ref _cropDetailOpen);
    }

    /// <summary>关闭详情浮层与遮罩；种子面板保持原样。</summary>
    public void CloseCropDetail() =>
        HideDetailOverlay(_cropDetailOverlay, _cropDetailPanel, ref _cropDetailOpen);

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressCropDetailClose() => _cropDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressCropDetailBackdrop() =>
        OnCropDetailBackdropInput(BackdropClickEvent());

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnCropDetailBackdropInput(InputEvent @event) =>
        HandleDetailBackdrop(@event, CloseCropDetail);
}
