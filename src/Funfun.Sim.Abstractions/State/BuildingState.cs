using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>
/// 已建成的建筑。占地原点取自 <see cref="GridPosition"/>，宽高取自建筑定义，不在组件里重复存。
/// </summary>
public struct Building : IComponent
{
    /// <summary>建筑句柄。</summary>
    public int BuildingHandle;
}

/// <summary>在建工地：到 <see cref="FinishTick"/> 时转为 <see cref="Building"/>。</summary>
public struct BuildingSite : IComponent
{
    /// <summary>建筑句柄。</summary>
    public int BuildingHandle;

    /// <summary>完工 tick。</summary>
    public long FinishTick;
}
