using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的「饥饿动物」徽标：只读 WorldRoot 的饥饿类型数与头数，点击后只发意图，
/// 批量喂食由 Main 逐模板走 SimHost 执行。这里不判饲料够不够、不改模拟状态。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void FeedAllRequestedEventHandler();

    private Button _feedBadge = null!;
    private int _feedBadgeTypeCount;
    private int _feedBadgeHeadCount;
    private bool _feeding;

    /// <summary>徽标当前是否显示；类型数 N == 0 时整个按钮隐藏，不占顶栏宽度。</summary>
    public bool FeedBadgeVisible => _feedBadge.Visible;

    /// <summary>最近一次刷新的饥饿动物类型数（顶栏文案）。</summary>
    public int FeedBadgeTypeCount => _feedBadgeTypeCount;

    /// <summary>最近一次刷新的饥饿动物头数（Tooltip）。</summary>
    public int FeedBadgeHeadCount => _feedBadgeHeadCount;

    /// <summary>smoke 用：可见且未置灰才算可点击。</summary>
    public bool FeedBadgeInteractable => _feedBadge.Visible && !_feedBadge.Disabled;

    public string FeedBadgeText => _feedBadge.Text;

    public string FeedBadgeTooltip => _feedBadge.TooltipText;

    private void ReadyFeed()
    {
        _feedBadge = GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/FeedBadge");
        UiStyles.ApplyChipButtonStyle(_feedBadge);
        _feedBadge.CustomMinimumSize = new Vector2(0f, 88f);
        _feedBadge.Visible = false;
        _feedBadge.Disabled = true;
        _feedBadge.Pressed += OnFeedBadgePressed;
    }

    /// <summary>按世界里的饥饿类型/头数刷新文案与显隐；批量执行中保持置灰防连点。</summary>
    public void RefreshFeedBadge()
    {
        List<int> types = new();
        int heads = 0;
        if (_world is not null)
        {
            heads = _world.CollectHungryAnimals(out types);
        }

        _feedBadgeTypeCount = types.Count;
        _feedBadgeHeadCount = heads;
        ApplyFeedBadgeText();
        _feedBadge.Visible = _feedBadgeTypeCount > 0;
        _feedBadge.Disabled = _feeding || _feedBadgeTypeCount <= 0;
    }

    /// <summary>smoke 用：走与点击完全相同的信号链路，不直接执行命令。</summary>
    public void PressFeedBadge()
    {
        if (!FeedBadgeInteractable)
        {
            return;
        }

        _feedBadge.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>fontcheck 用：以指定计数显示徽标，验证顶栏布局；不读世界、不改模拟状态。</summary>
    public void PreviewFeedBadge(int typeCount, int headCount)
    {
        _feedBadgeTypeCount = Mathf.Max(0, typeCount);
        _feedBadgeHeadCount = Mathf.Max(0, headCount);
        ApplyFeedBadgeText();
        _feedBadge.Visible = true;
        _feedBadge.Disabled = false;
    }

    /// <summary>
    /// 顶栏宽度收口（第 56 / 57 批）：按钮只显示「喂N」；计数超过 99 收成「喂99+」，
    /// Tooltip 保留「待喂食 N 种 · 共 M 头饥饿动物」完整数量语义，避免 4 位计数挤爆顶栏。
    /// </summary>
    private void ApplyFeedBadgeText()
    {
        _feedBadge.Text = TopBarText.FeedBadge(_feedBadgeTypeCount);
        _feedBadge.TooltipText = TopBarText.FeedTooltip(
            _feedBadgeTypeCount,
            _feedBadgeHeadCount);
    }

    private void OnFeedBadgePressed()
    {
        if (_feeding || !FeedBadgeInteractable)
        {
            return;
        }

        _feeding = true;
        _feedBadge.Disabled = true;
        try
        {
            EmitSignal(SignalName.FeedAllRequested);
        }
        finally
        {
            _feeding = false;
            RefreshFeedBadge();
        }
    }
}
