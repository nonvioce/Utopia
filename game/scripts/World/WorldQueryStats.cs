using System.Collections.Generic;
using Funfun.Sim.Ecs;

namespace Funfun.Game.World;

/// <summary>
/// 视图层世界查询计数：每次经 <see cref="CountingWorldView"/> 的读查询加一。
/// 只统计表现层视图（地块/作物/建筑/动物/工人/游客/车辆/采集点），
/// 不统计模拟层自身与 UI 面板；用于压测时证明「每帧不全量扫世界」。
/// </summary>
public sealed class WorldQueryStats
{
    private long _frame;
    private long _peak;
    private long _total;

    /// <summary>最近一次 <see cref="EndFrame"/> 统计到的查询次数。</summary>
    public long Frame => _frame;

    /// <summary>观察窗口内单次刷新的峰值查询次数。</summary>
    public long Peak => _peak;

    /// <summary>累计查询次数。</summary>
    public long Total => _total;

    /// <summary>已统计的刷新次数。</summary>
    public long Samples { get; private set; }

    /// <summary>开始一次视图刷新统计。</summary>
    public void BeginFrame() => _frame = 0;

    /// <summary>结束一次视图刷新统计并更新峰值/累计。</summary>
    public void EndFrame()
    {
        if (_frame > _peak)
        {
            _peak = _frame;
        }

        _total += _frame;
        Samples++;
    }

    /// <summary>清空全部计数；压测预热后重新取样用。</summary>
    public void Reset()
    {
        _frame = 0;
        _peak = 0;
        _total = 0;
        Samples = 0;
    }

    internal void Add() => _frame++;
}

/// <summary>
/// <see cref="IWorldView"/> 的只读计数装饰器：转发全部查询并在计数器中记一笔。
/// 表现层视图只通过它读世界，模拟层与 UI 仍直接持有原视图，互不影响。
/// </summary>
public sealed class CountingWorldView : IWorldView
{
    private readonly IWorldView _inner;
    private readonly WorldQueryStats _stats;

    public CountingWorldView(IWorldView inner, WorldQueryStats stats)
    {
        _inner = inner;
        _stats = stats;
    }

    public int EntityCount
    {
        get
        {
            _stats.Add();
            return _inner.EntityCount;
        }
    }

    public bool Exists(EntityId entity) => Counted(_inner.Exists(entity));

    public bool Has<T>(EntityId entity) where T : struct, IComponent => Counted(_inner.Has<T>(entity));

    public T Get<T>(EntityId entity) where T : struct, IComponent => Counted(_inner.Get<T>(entity));

    public bool TryGet<T>(EntityId entity, out T component) where T : struct, IComponent =>
        Counted(_inner.TryGet(entity, out component));

    public int Count<T>() where T : struct, IComponent => Counted(_inner.Count<T>());

    public IReadOnlyList<EntityId> EntitiesWith<T>() where T : struct, IComponent =>
        Counted(_inner.EntitiesWith<T>());

    public IReadOnlyList<EntityId> EntitiesWith<T1, T2>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent =>
        Counted(_inner.EntitiesWith<T1, T2>());

    public IReadOnlyList<EntityId> EntitiesWith<T1, T2, T3>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent
        where T3 : struct, IComponent =>
        Counted(_inner.EntitiesWith<T1, T2, T3>());

    public bool TryFirst<T>(out EntityId entity) where T : struct, IComponent
    {
        _stats.Add();
        return _inner.TryFirst<T>(out entity);
    }

    public bool TryFind<T>(int key, out EntityId entity) where T : struct, IKeyedComponent =>
        Counted(_inner.TryFind<T>(key, out entity));

    public bool TryFind<T>(int keyA, int keyB, out EntityId entity)
        where T : struct, IPairKeyedComponent =>
        Counted(_inner.TryFind<T>(keyA, keyB, out entity));

    public IReadOnlyList<string> DynamicComponentIds
    {
        get
        {
            _stats.Add();
            return _inner.DynamicComponentIds;
        }
    }

    public bool HasDynamic(string componentId, EntityId entity) =>
        Counted(_inner.HasDynamic(componentId, entity));

    public bool TryGetDynamic(string componentId, EntityId entity, out DynamicRow row) =>
        Counted(_inner.TryGetDynamic(componentId, entity, out row));

    public IReadOnlyList<EntityId> EntitiesWithDynamic(string componentId) =>
        Counted(_inner.EntitiesWithDynamic(componentId));

    private T Counted<T>(T value)
    {
        _stats.Add();
        return value;
    }
}
