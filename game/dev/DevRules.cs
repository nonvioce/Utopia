using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的规则查询：只实现表现层与假模拟器自身用得到的部分，
/// 其余返回 0 / false / 空。明确是假数据，不冒充真实规则。
/// </summary>
public sealed partial class DevRules :
    IRules,
    IPriceRules,
    ICropRules,
    IGrowthRules,
    IFieldRules,
    IWorkerRules,
    IUnlockRules,
    ISkillRules,
    IInventoryRules,
    IEconomyRules,
    IRankingRules,
    ITourRules,
    IContestRules,
    IProductionRules,
    IMapRules
{
    private readonly DevSimulation _owner;

    public DevRules(DevSimulation owner)
    {
        _owner = owner;
    }

    private DevContent Content => _owner.ContentTyped;

    private long Tick => _owner.Tick;

    private GameDate Date => _owner.Date;

    public IWorldView World => _owner.WorldTyped;

    IContent IRules.Content => Content;

    ICalendar IRules.Calendar => _owner.Calendar;

    long IRules.Tick => Tick;

    GameDate IRules.Date => Date;

    public IPriceRules Price => this;

    public ICropRules Crops => this;

    public IGrowthRules Growth => this;

    public IFieldRules Field => this;

    public IWorkerRules Workers => this;

    public IUnlockRules Unlocks => this;

    public ISkillRules Skills => this;

    public IInventoryRules Inventory => this;

    public IEconomyRules Economy => this;

    public IRankingRules Rankings => this;

    public ITourRules Tours => this;

    public IContestRules Contests => this;

    public IProductionRules Production => this;

    public IMapRules Map => this;
}
