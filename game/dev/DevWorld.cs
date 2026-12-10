using Funfun.Sim;
using Funfun.Sim.Ecs;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小世界视图与实体存储。组件按类型索引，查询结果按实体 id 升序。
/// 不是 ECS 实现，只服务于表现层联调。
/// </summary>
public sealed class DevWorld : IWorldView
{
    private sealed class Entity
    {
        public readonly Dictionary<Type, object> Components = new();
    }

    private readonly SortedDictionary<int, Entity> _entities = new();
    private readonly Dictionary<Type, List<int>> _index = new();
    private int _nextId = 1;

    public int EntityCount => _entities.Count;

    public int Create()
    {
        int id = _nextId++;
        _entities.Add(id, new Entity());
        return id;
    }

    public void Add<T>(int entity, T component) where T : struct, IComponent
    {
        Entity target = _entities[entity];
        Type type = typeof(T);
        if (!target.Components.ContainsKey(type))
        {
            target.Components.Add(type, component);
            if (!_index.TryGetValue(type, out List<int> list))
            {
                list = new List<int>();
                _index.Add(type, list);
            }

            list.Add(entity);
        }
        else
        {
            target.Components[type] = component;
        }
    }

    public void Add<T>(EntityId entity, T component) where T : struct, IComponent => Add(entity.Value, component);

    public void Set<T>(int entity, T component) where T : struct, IComponent => Add(entity, component);

    public void Set<T>(EntityId entity, T component) where T : struct, IComponent => Add(entity.Value, component);

    public void Remove<T>(EntityId entity) where T : struct, IComponent => Remove<T>(entity.Value);

    public void Remove<T>(int entity) where T : struct, IComponent
    {
        if (!_entities.TryGetValue(entity, out Entity target))
        {
            return;
        }

        Type type = typeof(T);
        if (target.Components.Remove(type) && _index.TryGetValue(type, out List<int> list))
        {
            list.Remove(entity);
        }
    }

    public void Destroy(int entity)
    {
        if (!_entities.TryGetValue(entity, out Entity target))
        {
            return;
        }

        foreach (Type type in target.Components.Keys)
        {
            if (_index.TryGetValue(type, out List<int> list))
            {
                list.Remove(entity);
            }
        }

        _entities.Remove(entity);
    }

    public bool Exists(EntityId entity) => _entities.ContainsKey(entity.Value);

    public bool Has<T>(EntityId entity) where T : struct, IComponent =>
        _entities.TryGetValue(entity.Value, out Entity target) && target.Components.ContainsKey(typeof(T));

    public T Get<T>(EntityId entity) where T : struct, IComponent
    {
        if (!_entities.TryGetValue(entity.Value, out Entity target)
            || !target.Components.TryGetValue(typeof(T), out object value))
        {
            throw new WorldException("实体 " + entity + " 上没有组件 " + typeof(T).Name + "。");
        }

        return (T)value;
    }

    public bool TryGet<T>(EntityId entity, out T component) where T : struct, IComponent
    {
        if (_entities.TryGetValue(entity.Value, out Entity target)
            && target.Components.TryGetValue(typeof(T), out object value))
        {
            component = (T)value;
            return true;
        }

        component = default;
        return false;
    }

    public int Count<T>() where T : struct, IComponent =>
        _index.TryGetValue(typeof(T), out List<int> list) ? list.Count : 0;

    public IReadOnlyList<EntityId> EntitiesWith<T>() where T : struct, IComponent
    {
        if (!_index.TryGetValue(typeof(T), out List<int> list) || list.Count == 0)
        {
            return Array.Empty<EntityId>();
        }

        var result = new EntityId[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            result[i] = new EntityId(list[i]);
        }

        return result;
    }

    public IReadOnlyList<EntityId> EntitiesWith<T1, T2>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent
    {
        if (!_index.TryGetValue(typeof(T1), out List<int> list) || list.Count == 0)
        {
            return Array.Empty<EntityId>();
        }

        var result = new List<EntityId>(list.Count);
        foreach (int id in list)
        {
            Entity entity = _entities[id];
            if (entity.Components.ContainsKey(typeof(T2)))
            {
                result.Add(new EntityId(id));
            }
        }

        return result;
    }

    public IReadOnlyList<EntityId> EntitiesWith<T1, T2, T3>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent
        where T3 : struct, IComponent
    {
        if (!_index.TryGetValue(typeof(T1), out List<int> list) || list.Count == 0)
        {
            return Array.Empty<EntityId>();
        }

        var result = new List<EntityId>(list.Count);
        foreach (int id in list)
        {
            Entity entity = _entities[id];
            if (entity.Components.ContainsKey(typeof(T2)) && entity.Components.ContainsKey(typeof(T3)))
            {
                result.Add(new EntityId(id));
            }
        }

        return result;
    }

    public bool TryFirst<T>(out EntityId entity) where T : struct, IComponent
    {
        if (_index.TryGetValue(typeof(T), out List<int> list) && list.Count > 0)
        {
            entity = new EntityId(list[0]);
            return true;
        }

        entity = EntityId.None;
        return false;
    }

    public bool TryFind<T>(int key, out EntityId entity) where T : struct, IKeyedComponent
    {
        if (_index.TryGetValue(typeof(T), out List<int> list))
        {
            foreach (int id in list)
            {
                if (_entities[id].Components[typeof(T)] is IKeyedComponent keyed && keyed.Key == key)
                {
                    entity = new EntityId(id);
                    return true;
                }
            }
        }

        entity = EntityId.None;
        return false;
    }

    public bool TryFind<T>(int keyA, int keyB, out EntityId entity) where T : struct, IPairKeyedComponent
    {
        if (_index.TryGetValue(typeof(T), out List<int> list))
        {
            foreach (int id in list)
            {
                if (_entities[id].Components[typeof(T)] is IPairKeyedComponent keyed
                    && keyed.KeyA == keyA
                    && keyed.KeyB == keyB)
                {
                    entity = new EntityId(id);
                    return true;
                }
            }
        }

        entity = EntityId.None;
        return false;
    }

    public IReadOnlyList<string> DynamicComponentIds => Array.Empty<string>();

    public bool HasDynamic(string componentId, EntityId entity) => false;

    public bool TryGetDynamic(string componentId, EntityId entity, out DynamicRow row)
    {
        row = default;
        return false;
    }

    public IReadOnlyList<EntityId> EntitiesWithDynamic(string componentId) => Array.Empty<EntityId>();
}
