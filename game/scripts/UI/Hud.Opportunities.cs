using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的「限时机会」角标：顾客订单可交付、评鉴可报名/待提交、委托可接/可交齐、
/// 剧情待选择。只读契约状态与 Validate 包装，不推算任何规则数值；角标点击穿透到按钮本身。
/// </summary>
public partial class Hud
{
    private PanelContainer _menuBadge = null!;
    private Label _menuBadgeLabel = null!;
    private PanelContainer _storyBadge = null!;
    private Label _storyBadgeLabel = null!;
    private PanelContainer _requestBadge = null!;
    private Label _requestBadgeLabel = null!;
    private PanelContainer _contestBadge = null!;
    private Label _contestBadgeLabel = null!;

    private int _oppTotal;
    private int _oppDelivery;
    private int _oppContest;
    private int _oppRequest;
    private int _oppStory;

    /// <summary>顶栏菜单角标总数（0..4），smoke / fontcheck 断言用。</summary>
    public int OppTotal => _oppTotal;

    public int OppDeliveryCount => _oppDelivery;

    public int OppContestCount => _oppContest;

    public int OppRequestCount => _oppRequest;

    public int OppStoryCount => _oppStory;

    public bool OppMenuVisible => _menuBadge.Visible;

    public string OppMenuText => _menuBadgeLabel.Text;

    public bool OppStoryVisible => _storyBadge.Visible;

    public string OppStoryText => _storyBadgeLabel.Text;

    public bool OppRequestVisible => _requestBadge.Visible;

    public string OppRequestText => _requestBadgeLabel.Text;

    public bool OppContestVisible => _contestBadge.Visible;

    public string OppContestText => _contestBadgeLabel.Text;

    /// <summary>_Ready 期间缓存四个角标；全部默认隐藏且不拦截鼠标。</summary>
    private void ReadyOpportunities()
    {
        _menuBadge = GetNode<PanelContainer>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton/MenuBadge");
        _menuBadgeLabel = _menuBadge.GetNode<Label>("MenuBadgeLabel");
        _storyBadge = GetNode<PanelContainer>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/StoryButton/OppBadge");
        _storyBadgeLabel = _storyBadge.GetNode<Label>("OppBadgeLabel");
        _requestBadge = GetNode<PanelContainer>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/RequestButton/OppBadge");
        _requestBadgeLabel = _requestBadge.GetNode<Label>("OppBadgeLabel");
        _contestBadge = GetNode<PanelContainer>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/ContestButton/OppBadge");
        _contestBadgeLabel = _contestBadge.GetNode<Label>("OppBadgeLabel");

        // 白字压红底：复用日志未读红点的主题变体，不新增配色。
        _menuBadgeLabel.ThemeTypeVariation = "BadgeLabel";
        _storyBadgeLabel.ThemeTypeVariation = "BadgeLabel";
        _requestBadgeLabel.ThemeTypeVariation = "BadgeLabel";
        _contestBadgeLabel.ThemeTypeVariation = "BadgeLabel";

        SetBadge(_menuBadge, _menuBadgeLabel, 0, numeric: true);
        SetBadge(_storyBadge, _storyBadgeLabel, 0, numeric: false);
        SetBadge(_requestBadge, _requestBadgeLabel, 0, numeric: false);
        SetBadge(_contestBadge, _contestBadgeLabel, 0, numeric: false);
    }

    /// <summary>
    /// 重算四类限时机会并刷新角标。口径全部来自契约：
    /// 订单 = CanFulfillDelivery；评鉴 = Rules.Contests.*；委托 = CanAccept/CanDeliverRequestAll；
    /// 剧情 = World 里未 Resolved 的 StoryState。常驻可买项一律不计。
    /// </summary>
    public void RefreshOpportunities()
    {
        if (_host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        _oppDelivery = _host.CanFulfillDelivery() ? 1 : 0;
        _oppContest = CountContestOpportunities(simulation);
        _oppRequest = CountRequestOpportunities(simulation);
        _oppStory = CountStoryOpportunities(simulation);
        _oppTotal = _oppDelivery + _oppContest + _oppRequest + _oppStory;

        SetBadge(_menuBadge, _menuBadgeLabel, _oppTotal, numeric: true);
        SetBadge(_contestBadge, _contestBadgeLabel, _oppContest, numeric: false);
        SetBadge(_requestBadge, _requestBadgeLabel, _oppRequest, numeric: false);
        SetBadge(_storyBadge, _storyBadgeLabel, _oppStory, numeric: false);
    }

    /// <summary>fontcheck 用：四个角标同时以代表文案显示，只验证布局，不读模拟状态。</summary>
    public void PreviewOpportunitiesForFontCheck()
    {
        SetBadge(_menuBadge, _menuBadgeLabel, 12, numeric: true);
        SetBadge(_storyBadge, _storyBadgeLabel, 1, numeric: false);
        SetBadge(_requestBadge, _requestBadgeLabel, 1, numeric: false);
        SetBadge(_contestBadge, _contestBadgeLabel, 1, numeric: false);
    }

    /// <summary>
    /// 角标每轮都重设显隐与鼠标穿透；数字角标超过 9 显示 9+，
    /// 单类角标只显示 !（避免被误读成数量）。
    /// </summary>
    private static void SetBadge(PanelContainer badge, Label label, int value, bool numeric)
    {
        bool visible = value > 0;
        badge.Visible = visible;
        badge.MouseFilter = Control.MouseFilterEnum.Ignore;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        label.Text = !visible
            ? string.Empty
            : numeric
                ? (value > 9 ? "9+" : value.ToString())
                : "!";
    }

    private static int CountContestOpportunities(ISimulation simulation)
    {
        IContestRules contests = simulation.Rules.Contests;
        int count = 0;
        for (int handle = 0; handle < simulation.Content.Contests.Count; handle++)
        {
            bool open = contests.IsOpen(handle);
            bool entered = contests.IsEntered(handle);
            bool judged = contests.IsJudged(handle);
            if ((open && !entered && !judged) || (entered && !judged))
            {
                count++;
            }
        }

        return count;
    }

    private int CountRequestOpportunities(ISimulation simulation)
    {
        IContentTable<RequestDef> requests = simulation.Content.Requests;
        int count = 0;
        for (int handle = 0; handle < requests.Count; handle++)
        {
            string id = requests[handle].Id;
            if (_host.CanAcceptRequest(id) || _host.CanDeliverRequestAll(id))
            {
                count++;
            }
        }

        return count;
    }

    private static int CountStoryOpportunities(ISimulation simulation)
    {
        int count = 0;
        foreach (EntityId entity in simulation.World.EntitiesWith<StoryState>())
        {
            if (simulation.World.TryGet(entity, out StoryState story) && !story.Resolved)
            {
                count++;
            }
        }

        return count;
    }
}
