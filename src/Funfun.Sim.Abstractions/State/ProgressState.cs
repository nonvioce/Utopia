using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>执照状态。</summary>
public struct LicenseState : IComponent, IKeyedComponent
{
    /// <summary>执照句柄。</summary>
    public int LicenseHandle;

    /// <summary>是否已解锁。</summary>
    public bool Unlocked;

    /// <inheritdoc />
    public int Key => LicenseHandle;
}

/// <summary>研究状态。</summary>
public struct ResearchState : IComponent, IKeyedComponent
{
    /// <summary>研究句柄。</summary>
    public int ResearchHandle;

    /// <summary>是否已完成。</summary>
    public bool Unlocked;

    /// <inheritdoc />
    public int Key => ResearchHandle;
}

/// <summary>待售土地的购买状态。</summary>
public struct LandParcelState : IComponent, IKeyedComponent
{
    /// <summary>土地句柄。</summary>
    public int LandHandle;

    /// <summary>是否已购买。</summary>
    public bool Purchased;

    /// <inheritdoc />
    public int Key => LandHandle;
}

/// <summary>山石清理状态。</summary>
public struct ObstacleState : IComponent, IKeyedComponent
{
    /// <summary>土地句柄。</summary>
    public int LandHandle;

    /// <summary>是否已清理。</summary>
    public bool Cleared;

    /// <inheritdoc />
    public int Key => LandHandle;
}

/// <summary>图鉴条目状态。</summary>
public struct BibleEntry : IComponent, IKeyedComponent
{
    /// <summary>图鉴句柄。</summary>
    public int BibleHandle;

    /// <summary>是否已发现。</summary>
    public bool Discovered;

    /// <summary>累计次数。</summary>
    public int Count;

    /// <inheritdoc />
    public int Key => BibleHandle;
}

/// <summary>评鉴阶段。</summary>
public enum ContestPhase
{
    /// <summary>未开放。</summary>
    Hidden = 0,

    /// <summary>本月开放，可报名。</summary>
    Open = 1,

    /// <summary>已报名，可提交作品。</summary>
    Entered = 2,

    /// <summary>本月已评分。</summary>
    Judged = 3,
}

/// <summary>评鉴状态。</summary>
public struct ContestState : IComponent, IKeyedComponent
{
    /// <summary>评鉴句柄。</summary>
    public int ContestHandle;

    /// <summary>阶段。</summary>
    public ContestPhase Phase;

    /// <summary>最近一次对齐的月序号。</summary>
    public int LastMonthIndex;

    /// <summary>报名 tick。</summary>
    public long EnteredTick;

    /// <summary>本月得分。</summary>
    public int Score;

    /// <summary>本月参赛作物的平均品质。</summary>
    public int Quality;

    /// <summary>本月奖金。</summary>
    public long PrizeGold;

    /// <summary>本月名次（1 = 第一）。</summary>
    public int Rank;

    /// <summary>电脑参赛者数。</summary>
    public int RivalCount;

    /// <summary>是否曾夺冠（夺冠加价与加成为永久开关）。</summary>
    public bool Won;

    /// <inheritdoc />
    public int Key => ContestHandle;
}

/// <summary>委托阶段。</summary>
public enum RequestPhase
{
    /// <summary>未上架。</summary>
    Hidden = 0,

    /// <summary>已上架，可接单。</summary>
    Available = 1,

    /// <summary>已接单。</summary>
    Accepted = 2,

    /// <summary>已完成。</summary>
    Finished = 3,

    /// <summary>已过期。</summary>
    Expired = 4,
}

/// <summary>委托状态。</summary>
public struct RequestState : IComponent, IKeyedComponent
{
    /// <summary>委托句柄。</summary>
    public int RequestHandle;

    /// <summary>阶段。</summary>
    public RequestPhase Phase;

    /// <summary>接单 tick。</summary>
    public long AcceptedTick;

    /// <summary>截止 tick。</summary>
    public long DeadlineTick;

    /// <summary>是否尚未被玩家看过（界面用来提示新委托）。</summary>
    public bool IsNew;

    /// <summary>结束（完成或过期）的 tick。</summary>
    public long ClosedTick;

    /// <inheritdoc />
    public int Key => RequestHandle;
}

/// <summary>委托里一项需求的交付进度。</summary>
public struct RequestProgress : IComponent, IPairKeyedComponent
{
    /// <summary>委托句柄。</summary>
    public int RequestHandle;

    /// <summary>作物句柄。</summary>
    public int CropHandle;

    /// <summary>需求数量。</summary>
    public int Required;

    /// <summary>已交付数量。</summary>
    public int Delivered;

    /// <inheritdoc />
    public int KeyA => RequestHandle;

    /// <inheritdoc />
    public int KeyB => CropHandle;
}

/// <summary>剧情进度。</summary>
public struct StoryState : IComponent, IKeyedComponent
{
    /// <summary>剧情句柄。</summary>
    public int StoryHandle;

    /// <summary>是否已结束。</summary>
    public bool Resolved;

    /// <summary>当前所在节点下标；0 为根层，n ≥ 1 表示 <c>StoryDef.Nodes</c> 的第 n-1 项。</summary>
    public int NodeIndex;

    /// <summary>最近一次选择的选项下标；-1 表示还没选过。</summary>
    public int ChoiceIndex;

    /// <inheritdoc />
    public int Key => StoryHandle;
}

/// <summary>场所阶段。</summary>
public enum PlacePhase
{
    /// <summary>未开放。</summary>
    Unopened = 0,

    /// <summary>开放条件已满足，可以开放。</summary>
    Available = 1,

    /// <summary>已开放。</summary>
    Opened = 2,
}

/// <summary>场所状态。</summary>
public struct PlaceState : IComponent, IKeyedComponent
{
    /// <summary>场所句柄。</summary>
    public int PlaceHandle;

    /// <summary>阶段。</summary>
    public PlacePhase Phase;

    /// <inheritdoc />
    public int Key => PlaceHandle;
}

/// <summary>观光点阶段。</summary>
public enum TourPhase
{
    /// <summary>未发现。</summary>
    Unfound = 0,

    /// <summary>已发现。</summary>
    Found = 1,

    /// <summary>已执行过。</summary>
    Finished = 2,
}

/// <summary>观光点状态。</summary>
public struct TourState : IComponent, IKeyedComponent
{
    /// <summary>观光点句柄。</summary>
    public int TourHandle;

    /// <summary>阶段。</summary>
    public TourPhase Phase;

    /// <summary>已执行次数。</summary>
    public int ExecNum;

    /// <summary>历史最佳评分。</summary>
    public int BestScore;

    /// <summary>最近一次执行的月序号；-1 表示从未执行。</summary>
    public int LastExecMonth;

    /// <inheritdoc />
    public int Key => TourHandle;
}

/// <summary>角色状态。</summary>
public struct CharacterState : IComponent, IKeyedComponent
{
    /// <summary>角色句柄。</summary>
    public int CharacterHandle;

    /// <summary>是否已发现。</summary>
    public bool Discovered;

    /// <summary>级内满意度进度（0..99）。</summary>
    public int Satisfaction;

    /// <summary>满足等级（0..99）。</summary>
    public int SatisfactionNum;

    /// <summary>累计到访次数。</summary>
    public int ComeNum;

    /// <summary>上次到访的游戏日序号；-1 表示从未到访。</summary>
    public long LastComeDay;

    /// <summary>当前体力。</summary>
    public int Stamina;

    /// <summary>当前力量。</summary>
    public int Power;

    /// <summary>当前脑力。</summary>
    public int Brain;

    /// <inheritdoc />
    public int Key => CharacterHandle;
}

/// <summary>投资状态。</summary>
public struct InvestmentState : IComponent, IKeyedComponent
{
    /// <summary>投资句柄。</summary>
    public int InvestmentHandle;

    /// <summary>是否已入股。</summary>
    public bool Invested;

    /// <summary>累计入股次数（份额）。</summary>
    public int ExecCount;

    /// <summary>上次结清分红的月序号；-1 表示从未结清。</summary>
    public int LastPaidMonth;

    /// <inheritdoc />
    public int Key => InvestmentHandle;
}

/// <summary>已拥有的技能。</summary>
public struct SkillGrant : IComponent, IKeyedComponent
{
    /// <summary>技能句柄。</summary>
    public int SkillHandle;

    /// <summary>获得时的 tick。</summary>
    public long AcquiredTick;

    /// <inheritdoc />
    public int Key => SkillHandle;
}

/// <summary>技能商店状态（单例）。</summary>
public struct SkillShopState : IComponent
{
    /// <summary>下次自动刷新的绝对 tick。</summary>
    public long NextRefreshTick;

    /// <summary>已刷新次数（确定性抽取的种子）。</summary>
    public long RefreshCount;
}

/// <summary>技能商店货架上的一个槽位。</summary>
public struct SkillOffer : IComponent, IKeyedComponent
{
    /// <summary>槽位下标（从 0 起）。</summary>
    public int Slot;

    /// <summary>槽位上的技能句柄；-1 表示空槽。</summary>
    public int SkillHandle;

    /// <summary>售价（上架时锁定）。</summary>
    public long Price;

    /// <summary>是否已售出；售出后保持到下一次刷新。</summary>
    public bool Sold;

    /// <inheritdoc />
    public int Key => Slot;
}
