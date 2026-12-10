using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>工人的行为状态。</summary>
public enum WorkerActivity
{
    /// <summary>空闲。</summary>
    Idle = 0,

    /// <summary>正在作业。</summary>
    Working = 1,

    /// <summary>正在休息。</summary>
    Resting = 2,

    /// <summary>正在走向作业地块。</summary>
    Moving = 3,
}

/// <summary>
/// 工人。位置存在自身（<see cref="GridX"/>/<see cref="GridY"/>），不挂
/// <see cref="GridPosition"/>，避免一个实体出现两份坐标真值。
/// </summary>
public struct Worker : IComponent
{
    /// <summary>工人模板句柄。</summary>
    public int WorkerHandle;

    /// <summary>力量（0..999）。</summary>
    public int Power;

    /// <summary>脑力（0..999）。</summary>
    public int Brain;

    /// <summary>满意度（0..100）。</summary>
    public int Satisfaction;

    /// <summary>当前体力。</summary>
    public int Stamina;

    /// <summary>体力上限。</summary>
    public int StaminaMax;

    /// <summary>行为状态。</summary>
    public WorkerActivity Activity;

    /// <summary>当前作业地块；<see cref="EntityId.None"/> 表示没有。</summary>
    public EntityId Plot;

    /// <summary>当前作业类型。</summary>
    public WorkKind Task;

    /// <summary>当前任务已完成的进度（打理任务下与作物阶段进度同步）。</summary>
    public long WorkDone;

    /// <summary>当前任务需要的总进度。</summary>
    public long WorkRequired;

    /// <summary>距离上次扣体力的 tick 计数。</summary>
    public int StaminaCounter;

    /// <summary>所在列；-1 表示未定位。</summary>
    public int GridX;

    /// <summary>所在行；-1 表示未定位。</summary>
    public int GridY;

    /// <summary>上次吃午饭的游戏日序号；-1 表示还没吃过。</summary>
    public long LastLunchDay;

    /// <summary>上次吃的菜单句柄；-1 表示没有。</summary>
    public int LunchHandle;

    /// <summary>装备句柄；-1 表示没有装备。</summary>
    public int EquipmentHandle;

    /// <summary>装备提供的工量加成（万分比）。</summary>
    public int WorkBonusBp;
}
