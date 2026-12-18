using System.Collections.Generic;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的「缺水作物」徽标：只读 WorldRoot 的缺水未成熟地块数，
/// 点击后只发意图，逐块浇水由 Main 逐条走 SimHost 执行。
/// 这里不判作物需不需要水、不改模拟状态。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void WaterAllRequestedEventHandler();

    private Button _waterBadge = null!;
    private int _waterBadgeCount;
    private bool _watering;

    /// <summary>徽标当前是否显示；缺水数 N == 0 时整个按钮隐藏，不占顶栏宽度。</summary>
    public bool WaterBadgeVisible => _waterBadge.Visible;

    /// <summary>最近一次刷新的缺水地块数。</summary>
    public int WaterBadgeCount => _waterBadgeCount;

    /// <summary>smoke/fontcheck 用：可见且未置灰才算可点击。</summary>
    public bool WaterBadgeInteractable => _waterBadge.Visible && !_waterBadge.Disabled;

    public string WaterBadgeText => _waterBadge.Text;

    public string WaterBadgeTooltip => _waterBadge.TooltipText;

    private void ReadyWater()
    {
        _waterBadge = GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/WaterBadge");
        UiStyles.ApplyChipButtonStyle(_waterBadge);
        _waterBadge.CustomMinimumSize = new Vector2(0f, 88f);
        _waterBadge.Visible = false;
        _waterBadge.Disabled = true;
        _waterBadge.Pressed += OnWaterBadgePressed;
    }

    /// <summary>按世界里的缺水地块数刷新文案与显隐；批量执行中保持置灰防连点。</summary>
    public void RefreshWaterBadge()
    {
        _waterBadgeCount = _world?.WaterNeededPlotCount() ?? 0;
        ApplyWaterBadgeText();
        _waterBadge.Visible = _waterBadgeCount > 0;
        _waterBadge.Disabled = _watering || _waterBadgeCount <= 0;
    }

    /// <summary>smoke 用：走与点击完全相同的信号链路，不直接执行命令。</summary>
    public void PressWaterBadge()
    {
        if (!WaterBadgeInteractable)
        {
            return;
        }

        _waterBadge.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>fontcheck 用：以指定计数显示徽标，验证顶栏布局；不读世界、不改模拟状态。</summary>
    public void PreviewWaterBadge(int count)
    {
        _waterBadgeCount = Mathf.Max(0, count);
        ApplyWaterBadgeText();
        _waterBadge.Visible = true;
        _waterBadge.Disabled = false;
    }

    private void ApplyWaterBadgeText()
    {
        _waterBadge.Text = TopBarText.WaterBadge(_waterBadgeCount);
        _waterBadge.TooltipText = TopBarText.WaterTooltip(_waterBadgeCount);
    }

    private void OnWaterBadgePressed()
    {
        if (_watering || !WaterBadgeInteractable)
        {
            return;
        }

        _watering = true;
        _waterBadge.Disabled = true;
        try
        {
            EmitSignal(SignalName.WaterAllRequested);
        }
        finally
        {
            _watering = false;
            RefreshWaterBadge();
        }
    }
}
