namespace Funfun.Sim.Ecs;

/// <summary>
/// 组件标记。组件是无状态的纯数据结构（struct），只描述一个实体的某一方面。
/// </summary>
/// <remarks>
/// 组件字段约定：时长一律用 tick；引用内容一律用内容句柄（表内下标）；
/// 引用其他实体一律用 <see cref="EntityId"/>；金币与进度用 <see cref="long"/>。
/// </remarks>
public interface IComponent
{
}

/// <summary>
/// 带单键的组件：同一组件类型下 <see cref="Key"/> 唯一，世界据此维护「键 → 实体」索引。
/// </summary>
public interface IKeyedComponent : IComponent
{
    /// <summary>组件的键（通常是内容句柄）。</summary>
    int Key { get; }
}

/// <summary>
/// 带双键的组件：<see cref="KeyA"/> 与 <see cref="KeyB"/> 的组合唯一（例如「委托 × 作物」）。
/// </summary>
public interface IPairKeyedComponent : IComponent
{
    /// <summary>第一键。</summary>
    int KeyA { get; }

    /// <summary>第二键。</summary>
    int KeyB { get; }
}
