using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 第 61 批：键盘快捷键与系统面板快捷键表。
/// H/W/P/B 只调用已有的按钮/标签入口；浮层打开时不穿透，不改任何模拟状态。
/// </summary>
public partial class Hud
{
    public const string ShortcutTableExpected =
        "快捷键：H 收获 · W 浇水 · P 播种 · B 建造\nEsc 关闭浮层 · 空格 暂停 · 1-3 速度";

    private Label _shortcutTable = null!;

    public bool ShortcutTableReady { get; private set; }

    public string ShortcutTableText => _shortcutTable?.Text ?? string.Empty;

    private void ReadyShortcuts()
    {
        _shortcutTable = GetNode<Label>(
            "SystemOverlay/SystemPanel/SystemVBox/ShortcutTable");
        _shortcutTable.Text = ShortcutTableExpected;
        _shortcutTable.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        UiStyles.ApplyLabel(_shortcutTable, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        ShortcutTableReady = true;
    }

    /// <summary>浮层/详情打开时快捷键不穿透；底栏 tab 与选中地块信息条不算模态层。</summary>
    private bool ShortcutBlocked()
    {
        return _resumeOverlay.Visible
            || _systemOverlay.Visible
            || _deleteConfirmOverlay.Visible
            || _weatherPanel.IsOpen
            || _storyPanel.IsOpen
            || HelpOpen
            || ModsOpen
            || _shopPanel.Visible
            || _requestPanel.Visible
            || RequestDetailOpen
            || _skillShopPanel.Visible
            || SkillDetailOpen
            || _biblePanel.Visible
            || BibleDetailOpen
            || _logPanel.Visible
            || _workerPanel.Visible
            || WorkerDetailOpen
            || _gatherPanel.Visible
            || GatherDetailOpen
            || _vehiclePanel.Visible
            || VehicleDetailOpen
            || _growthPanel.Visible
            || GrowthDetailOpen
            || _townPanel.Visible
            || TownDetailOpen
            || _tourPanel.Visible
            || TourDetailOpen
            || _contestPanel.Visible
            || ContestDetailOpen
            || BuildDetailOpen
            || CropDetailOpen
            || ItemDetailOpen
            || RecipeDetailOpen
            || AnimalDetailOpen;
    }

    /// <summary>处理 H/W/P/B；返回 true 表示按键已被消费（无论是否触发命令）。</summary>
    public bool TryHandleShortcutKey(Key code)
    {
        switch (code)
        {
            case Key.H:
                if (!ShortcutBlocked())
                {
                    PressPlotAction("harvest");
                }

                return true;

            case Key.W:
                if (!ShortcutBlocked())
                {
                    PressPlotAction("water");
                }

                return true;

            case Key.P:
                if (!ShortcutBlocked())
                {
                    PressPlotAction("plant");
                }

                return true;

            case Key.B:
                if (!ShortcutBlocked())
                {
                    OpenBuilds();
                }

                return true;

            default:
                return false;
        }
    }
}
