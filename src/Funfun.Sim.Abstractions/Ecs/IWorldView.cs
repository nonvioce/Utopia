namespace Funfun.Sim.Ecs;

/// <summary>
/// 只读世界视图：按组件类型查询实体与组件数据。上层只能通过它读状态，不能写。
/// </summary>
/// <remarks>
/// 查询结果按实体 id 升序返回；同一世界、同一 tick 下结果稳定可复现。
/// 泛型参数必须是 <c>struct</c> 组件；读取到的是组件副本。
/// </remarks>
public interface IWorldView
{
    /// <summary>世界里的实体总数。</summary>
    int EntityCount { get; }

    /// <summary>实体是否存在。</summary>
    bool Exists(EntityId entity);

    /// <summary>实体是否带有该组件。</summary>
    bool Has<T>(EntityId entity) where T : struct, IComponent;

    /// <summary>读取组件；实体没有该组件时抛 <see cref="WorldException"/>。</summary>
    T Get<T>(EntityId entity) where T : struct, IComponent;

    /// <summary>尝试读取组件。</summary>
    bool TryGet<T>(EntityId entity, out T component) where T : struct, IComponent;

    /// <summary>带有该组件的实体数量。</summary>
    int Count<T>() where T : struct, IComponent;

    /// <summary>带有该组件的全部实体（id 升序）。</summary>
    IReadOnlyList<EntityId> EntitiesWith<T>() where T : struct, IComponent;

    /// <summary>同时带有两个组件的全部实体（id 升序）。</summary>
    IReadOnlyList<EntityId> EntitiesWith<T1, T2>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent;

    /// <summary>同时带有三个组件的全部实体（id 升序）。</summary>
    IReadOnlyList<EntityId> EntitiesWith<T1, T2, T3>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent
        where T3 : struct, IComponent;

    /// <summary>取第一个带该组件的实体（id 最小者）；用于单例组件。</summary>
    bool TryFirst<T>(out EntityId entity) where T : struct, IComponent;

    /// <summary>按单键查带键组件的实体。</summary>
    bool TryFind<T>(int key, out EntityId entity) where T : struct, IKeyedComponent;

    /// <summary>按双键查带键组件的实体。</summary>
    bool TryFind<T>(int keyA, int keyB, out EntityId entity) where T : struct, IPairKeyedComponent;

    /// <summary>已注册的 mod 动态组件 id（按 id 序数排序）。</summary>
    IReadOnlyList<string> DynamicComponentIds { get; }

    /// <summary>实体是否带有该 mod 动态组件。</summary>
    bool HasDynamic(string componentId, EntityId entity);

    /// <summary>读取 mod 动态组件的一行；字段顺序与 <c>ModComponentSchema.Fields</c> 一致。</summary>
    bool TryGetDynamic(string componentId, EntityId entity, out DynamicRow row);

    /// <summary>带有该 mod 动态组件的全部实体（id 升序）。</summary>
    IReadOnlyList<EntityId> EntitiesWithDynamic(string componentId);
}

/// <summary>
/// mod 动态组件的一行数据。字段只有 <c>int</c> / <c>long</c> / <c>bool</c> 三种，
/// 统一以 <see cref="long"/> 存放（bool 存 0/1）。
/// </summary>
public readonly struct DynamicRow
{
    private readonly long[]? _values;

    /// <summary>用一行值构造。</summary>
    public DynamicRow(long[] values)
    {
        _values = values;
    }

    /// <summary>字段数。</summary>
    public int FieldCount => _values?.Length ?? 0;

    /// <summary>按下标读字段值。</summary>
    public long this[int index] =>
        _values is null ? throw new IndexOutOfRangeException("动态组件行为空。") : _values[index];

    /// <summary>整行值（按字段声明顺序）。</summary>
    public ReadOnlySpan<long> AsSpan() => _values;
}
