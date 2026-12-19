using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.UI;

public partial class Hud : Control
{

    private void UpdateButtons()
    {
        if (_host is null)
        {
            return;
        }

        bool hasPlot = _selectedPlot != 0;
        string cropId = _currentCropId;
        bool canPlant = hasPlot && !string.IsNullOrEmpty(cropId)
            && _host.CanPlant(_selectedPlot, cropId);
        bool canWater = hasPlot && _host.CanWater(_selectedPlot);
        bool canHarvest = hasPlot && _host.CanHarvest(_selectedPlot);
        // 常规可用性只看 Validate；只有已武装的连续队列期间，对应按钮保持可按以接受连点。
        _plantButton.Disabled = !canPlant && !ContinuationAllows("plant");
        _waterButton.Disabled = !canWater && !ContinuationAllows("water");
        _harvestButton.Disabled = !canHarvest && !ContinuationAllows("harvest");
        _sellButton.Disabled = string.IsNullOrEmpty(cropId) || !_host.CanSell(cropId, 1);

        // 按住中的动作被禁用（如金币耗尽/状态变化）时收起进度条并清掉按住态，避免进度条悬空；
        // 已越过阈值触发连做后保持满条直到松手，由 OnPlotActionUp 统一收起。
        if (!_pressLongFired
            && _pressAction.Length > 0
            && _plotActionButtons.TryGetValue(_pressAction, out Button? pressedButton)
            && pressedButton is not null
            && pressedButton.Disabled)
        {
            _pressAction = string.Empty;
            _pressElapsed = 0f;
            HideHoldProgress();
        }
    }

    private void OnSpeedPressed()
    {
        if (_host is null)
        {
            return;
        }

        IReadOnlyList<int> options = _host.SpeedOptions;
        if (options.Count == 0)
        {
            return;
        }

        int index = 0;
        for (int i = 0; i < options.Count; i++)
        {
            if (options[i] == _speed)
            {
                index = i;
                break;
            }
        }

        EmitSignal(SignalName.SpeedRequested, options[(index + 1) % options.Count]);
    }

    private void OnPausePressed()
    {
        if (_host is not null)
        {
            EmitSignal(SignalName.PauseRequested, !_host.Simulation.IsPaused);
        }
    }

    private void SelectSpeedByKey(Key code)
    {
        if (_host is null)
        {
            return;
        }

        int index = (int)code - (int)Key.Key1;
        IReadOnlyList<int> options = _host.SpeedOptions;
        if (index >= 0 && index < options.Count)
        {
            EmitSignal(SignalName.SpeedRequested, options[index]);
        }
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void ApplyTheme()
    {
        // 字体统一走 FunfunTheme.tres（FusionPixel 中文像素字体）。这里只在场景没挂
        // 主题时兜底，绝不回退到 SystemFont —— 系统字体缺中文时截图会变成「囗」。
        if (Theme is null)
        {
            Theme = ResourceCatalog.Instance.UiTheme
                ?? new Theme { DefaultFont = ResourceCatalog.Instance.Font, DefaultFontSize = 32 };
        }

        Label title = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/TopRow/TitleLabel");
        // Logo 行固定高度 + 垂直居中：像素字体上下留白不同，不固定会在贴顶时切字。
        title.CustomMinimumSize = new Vector2(0f, 72f);
        title.VerticalAlignment = VerticalAlignment.Center;
        UiStyles.ApplyHeaderLabel(title);

        // 正文颜色由主题统一给 ink；这里只处理少量需要强调的 HUD 数值字号。
        UiStyles.ApplyLabel(_systemTitle, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_systemInfo, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_orderTitle, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_orderMeta, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_selectionHint, UiStyles.LabelTier.Body, UiStyles.LabelRole.Muted);
        UiStyles.ApplyEllipsis(_orderTitle);
        UiStyles.ApplyEllipsis(_orderMeta);
        UiStyles.ApplyEllipsis(_selectionHint);
        ApplySlotTheme();

        // 种子按钮的动态图标来自 16px 内容图集：整数 3x 展开到 48，保持像素锐利。
        _currentSeedButton.ExpandIcon = true;
        _currentSeedButton.AddThemeConstantOverride("icon_max_width", 48);

        // 系统/读档浮层比普通卡片多留一圈内边距；普通面板全部走主题 CardPanel。
        GetNode<PanelContainer>("SystemOverlay/SystemPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));
        GetNode<PanelContainer>("ResumeOverlay/ResumePanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));
        GetNode<PanelContainer>("DeleteConfirmOverlay/DeleteConfirmPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));

        // 主行动按钮保持 32px 主题字号；槽位/系统按钮用 28 避免密集区溢出。
        foreach (Button slotButton in _slotSaves)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        foreach (Button slotButton in _slotLoads)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        foreach (Button slotButton in _slotDeletes)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        UiStyles.ApplyButtonStyle(_autoLoadButton);
        UiStyles.ApplyButtonStyle(_resumeContinueButton);
        UiStyles.ApplyButtonStyle(_resumeNewGameButton);
        UiStyles.ApplyButtonStyle(_deleteConfirmCancelButton);
        UiStyles.ApplyDangerButtonStyle(_deleteConfirmDeleteButton);

        _infoPanel.ApplyStyles();
        _shopPanel.ApplyStyles();
        _requestPanel.ApplyStyles();
        _skillShopPanel.ApplyStyles();
        _biblePanel.ApplyStyles();
        _logPanel.ApplyStyles();
        ApplyLogBadgeStyle();
        _warehouse.ApplyStyles();
        _itemPanel.ApplyStyles();
        _buildPanel.ApplyStyles();
        _workerPanel.ApplyStyles();

        // 场景内静态按钮/单行裁切标签统一升级为省略号，长文案不撑破布局。
        UiStyles.ApplyEllipsisToSceneTree(this);
    }

    /// <summary>
    /// 顶栏底边 / 底栏上边到屏幕边缘的留白（设计分辨率下的像素）。
    /// 相机据此计算可视区，保证农场不会被 HUD 盖住。
    /// </summary>
    public (float Top, float Bottom) GetSafeBand()
    {
        float viewportHeight = GetViewportRect().Size.Y;
        Control topBar = GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = GetNode<Control>("SafeMargin/VBox/ActionBar");
        float top = Mathf.Max(0f, topBar.GlobalPosition.Y + topBar.Size.Y);
        float bottom = Mathf.Max(0f, viewportHeight - actionBar.GlobalPosition.Y);
        return (top, bottom);
    }

    /// <summary>
    /// 信息面板上沿的屏幕 Y：面板固定高度、底边贴在操作栏上方，
    /// 相机据此把选中物抬到面板之上，不让底栏盖住建筑/动物。
    /// </summary>
    public float GetInfoPanelTop()
    {
        Control actionBar = GetNode<Control>("SafeMargin/VBox/ActionBar");
        return Mathf.Max(0f, actionBar.GlobalPosition.Y - InfoPanel.PanelHeight);
    }
}
