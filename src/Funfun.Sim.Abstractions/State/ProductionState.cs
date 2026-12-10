using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>加工厂的作业：开工即扣原料，到 <see cref="EndTick"/> 时成品入仓。</summary>
public struct FactoryJob : IComponent
{
    /// <summary>加工配方句柄。</summary>
    public int RecipeHandle;

    /// <summary>开工 tick。</summary>
    public long StartTick;

    /// <summary>完工 tick。</summary>
    public long EndTick;

    /// <summary>成品是否已入仓。</summary>
    public bool Done;

    /// <summary>成品品质（0..4）。</summary>
    public int Quality;
}

/// <summary>一头动物。</summary>
public struct Animal : IComponent
{
    /// <summary>动物句柄。</summary>
    public int AnimalHandle;

    /// <summary>喂食状态：-1 不需要喂食；0 饥饿（停产）；大于 0 为还能产出多少次。</summary>
    public int FeedCycles;

    /// <summary>长成的 tick。</summary>
    public long MatureTick;

    /// <summary>下次产出的 tick。</summary>
    public long NextProduceTick;
}

/// <summary>采集点的当前状态。</summary>
public struct GatherNode : IComponent, IKeyedComponent
{
    /// <summary>采集点句柄。</summary>
    public int NodeHandle;

    /// <summary>本轮剩余可采次数。</summary>
    public int Remaining;

    /// <summary>采空后补满的 tick。</summary>
    public long RegrowTick;

    /// <inheritdoc />
    public int Key => NodeHandle;
}

/// <summary>车辆状态。</summary>
public enum VehiclePhase
{
    /// <summary>空闲，停在车库。</summary>
    Idle = 0,

    /// <summary>已装货，开去接收获的工人。</summary>
    ToPickup = 1,

    /// <summary>载货开往谷仓。</summary>
    ToBarn = 2,

    /// <summary>卸完货开回车库。</summary>
    Returning = 3,
}

/// <summary>车辆：收获时装车，把货运到谷仓门卸货后返回车库。</summary>
public struct Vehicle : IComponent
{
    /// <summary>车辆句柄。</summary>
    public int VehicleHandle;

    /// <summary>当前等级（从 1 起）。</summary>
    public int Level;

    /// <summary>状态。</summary>
    public VehiclePhase Phase;

    /// <summary>所在列；-1 表示未定位。</summary>
    public int GridX;

    /// <summary>所在行；-1 表示未定位。</summary>
    public int GridY;

    /// <summary>车库列。</summary>
    public int HomeX;

    /// <summary>车库行。</summary>
    public int HomeY;

    /// <summary>当前目标列。</summary>
    public int TargetX;

    /// <summary>当前目标行。</summary>
    public int TargetY;

    /// <summary>车载作物的句柄；-1 表示空车。</summary>
    public int CargoCropHandle;

    /// <summary>车载单位数。</summary>
    public int CargoUnits;

    /// <summary>车载货物的品质。</summary>
    public int CargoQuality;

    /// <summary>车载货物的冻结加价。</summary>
    public int CargoPriceBonus;

    /// <summary>移动速度的累进余量（万分比）。</summary>
    public int MoveCreditBp;
}
