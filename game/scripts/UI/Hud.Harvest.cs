using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的「待收获」徽标：只读 WorldRoot 里 Crop.Mature 的地块数，点击后只发意图，
/// 具体逐地块命令由 Main 统一走 SimHost 执行。这里不判规则、不改模拟状态。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void HarvestAllRequestedEventHandler();

    private Button _harvestBadge = null!;
    private WorldRoot? _world;
    private int _harvestBadgeCount;
    private bool _harvesting;

    /// <summary>徽标当前是否显示；N == 0 时整个按钮隐藏，不占顶栏宽度。</summary>
    public bool HarvestBadgeVisible => _harvestBadge.Visible;

    /// <summary>最近一次刷新的成熟地块数。</summary>
    public int HarvestBadgeCount => _harvestBadgeCount;

    /// <summary>smoke 用：可见且未置灰才算可点击。</summary>
    public bool HarvestBadgeInteractable => _harvestBadge.Visible && !_harvestBadge.Disabled;

    public string HarvestBadgeText => _harvestBadge.Text;

    public string HarvestBadgeTooltip => _harvestBadge.TooltipText;

    private void ReadyHarvest()
    {
        _harvestBadge = GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/HarvestBadge");
        UiStyles.ApplyChipButtonStyle(_harvestBadge);
        _harvestBadge.CustomMinimumSize = new Vector2(0f, 88f);
        _harvestBadge.Visible = false;
        _harvestBadge.Disabled = true;
        _harvestBadge.Pressed += OnHarvestBadgePressed;
    }

    /// <summary>按世界里的成熟地块数刷新文案与显隐；批量执行中保持置灰防连点。</summary>
    public void RefreshHarvestBadge()
    {
        _harvestBadgeCount = _world?.MaturePlotCount() ?? 0;
        ApplyHarvestBadgeText();
        _harvestBadge.Visible = _harvestBadgeCount > 0;
        _harvestBadge.Disabled = _harvesting || _harvestBadgeCount <= 0;
    }

    /// <summary>smoke 用：走与点击完全相同的信号链路，不直接执行命令。</summary>
    public void PressHarvestBadge()
    {
        if (!HarvestBadgeInteractable)
        {
            return;
        }

        _harvestBadge.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>fontcheck 用：以指定计数显示徽标，验证顶栏布局；不读世界、不改模拟状态。</summary>
    public void PreviewHarvestBadge(int count)
    {
        _harvestBadgeCount = Mathf.Max(0, count);
        ApplyHarvestBadgeText();
        _harvestBadge.Visible = true;
        _harvestBadge.Disabled = false;
    }

    /// <summary>
    /// 顶栏宽度收口（第 56 / 57 批）：按钮只显示「收N」；计数超过 99 收成「收99+」，
    /// 保证 4 位及以上计数不比 999 态更宽。完整数字只放 Tooltip，不碰任何规则判断。
    /// </summary>
    private void ApplyHarvestBadgeText()
    {
        _harvestBadge.Text = TopBarText.HarvestBadge(_harvestBadgeCount);
        _harvestBadge.TooltipText = TopBarText.HarvestTooltip(_harvestBadgeCount);
    }

    private void OnHarvestBadgePressed()
    {
        if (_harvesting || !HarvestBadgeInteractable)
        {
            return;
        }

        _harvesting = true;
        _harvestBadge.Disabled = true;
        try
        {
            EmitSignal(SignalName.HarvestAllRequested);
        }
        finally
        {
            _harvesting = false;
            RefreshHarvestBadge();
        }
    }
}
