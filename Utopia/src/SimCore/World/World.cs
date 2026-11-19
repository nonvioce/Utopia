using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// World:archetype-lite ECS 存储实现(02 §2.7),<see cref="IWorld"/> 的唯一直实实现。
    ///
    /// <para><b>实体索引</b>:EntityId → (Archetype, row) 平行数组,index 为 24 位槽位;
    /// generation 防复用悬垂——回收时 generation+1,旧引用立即失效。</para>
    ///
    /// <para><b>迁移</b>:Add/Remove = 从源 archetype swap-remove 该行(与末行交换并更新末行
    /// 实体的行号)→ 目标 archetype 追加。迁移是确定性操作:同操作序列 → 同存储布局。</para>
    ///
    /// <para><b>查询顺序</b>:archetype 按 Id.Hash 升序遍历,行序 = 存储行序(02 §2.7 确定性遍历纪律)。</para>
    /// </summary>
    public sealed class World : IWorld
    {
        // ==================== Archetype 注册 ====================

        /// <summary>Id → Archetype(注册表,只查不迭代)。</summary>
        private readonly Dictionary<uint, Archetype> _archetypes = new Dictionary<uint, Archetype>();

        /// <summary>全部 archetype,按 Id.Hash 升序维持(查询遍历序,02 §2.7)。</summary>
        private readonly List<Archetype> _archetypesSorted = new List<Archetype>();

        // ==================== 实体平行数组(02 §2.7) ====================

        private const int InitialCapacity = 1024;

        private Archetype?[] _archOf = new Archetype?[InitialCapacity]; // entityIndex → archetype
        private int[] _rowOf = new int[InitialCapacity];                // entityIndex → 行号(-1 = 空)
        private byte[] _generation = new byte[InitialCapacity];         // entityIndex → 当前代数(0 = 从未使用)
        private bool[] _dead = new bool[InitialCapacity];               // 已 Despawn 待回收
        private readonly Queue<int> _freeIndices = new Queue<int>();    // 回收后复用的槽位
        private int _nextIndex;                                         // 已分配的最大 index + 1
        private readonly List<EntityId> _pendingReclaim = new List<EntityId>();

        /// <summary>存活实体数(已 Despawn 的不计)。</summary>
        public int AliveCount { get; private set; }

        // ==================== Archetype 管理 ====================

        /// <summary>
        /// 注册/取得 archetype(组件类型集去重后排序)。同类型集重复调用返回同一 Id。
        /// 哈希碰撞(不同类型集同哈希)是理论灾难,直接抛 <see cref="SimException"/>。
        /// </summary>
        public ArchetypeId CreateArchetype(params Type[] types)
        {
            return GetOrCreateByTypes(types).Id;
        }

        private Archetype GetOrCreateByTypes(Type[] types)
        {
            // 排序键 = 类型全名序数比较(确定性,与 ArchetypeId.Compute 一致)
            Array.Sort(types, static (a, b) => string.CompareOrdinal(a.FullName, b.FullName));
            ArchetypeId id = ArchetypeId.Compute(types);

            if (_archetypes.TryGetValue(id.Hash, out Archetype? existing))
            {
                // 碰撞/重复防御:哈希相同但类型集不同 = 不可能事件,抛出而不是悄悄复用
                if (!TypesEqual(existing.Types, types))
                    throw new SimException($"ArchetypeId 哈希碰撞:0x{id.Hash:X8}");
                return existing;
            }

            var arch = new Archetype(types);
            _archetypes.Add(id.Hash, arch);

            // 按 Id.Hash 升序插入(二分定位,确定性)
            int pos = _archetypesSorted.BinarySearch(arch, ArchetypeComparer.Instance);
            _archetypesSorted.Insert(~pos, arch);
            return arch;
        }

        private static bool TypesEqual(Type[] a, Type[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private sealed class ArchetypeComparer : IComparer<Archetype>
        {
            public static readonly ArchetypeComparer Instance = new ArchetypeComparer();
            public int Compare(Archetype? x, Archetype? y) => x!.Id.Hash.CompareTo(y!.Id.Hash);
        }

        // ==================== 实体生命周期 ====================

        /// <summary>按 archetype 生成实体(各组件初值 = default)。</summary>
        public EntityId Spawn(ArchetypeId archId)
        {
            if (!_archetypes.TryGetValue(archId.Hash, out Archetype? arch))
                throw new SimException($"Spawn 未知 archetype:{archId}");

            int index = _freeIndices.Count > 0 ? _freeIndices.Dequeue() : _nextIndex++;
            EnsureCapacity(index);
            if (_generation[index] == 0) _generation[index] = 1; // 首次使用,代数从 1 起(0 = 无效)

            EntityId id = EntityId.FromParts(index, _generation[index]);
            int row = arch.AppendRow(id);
            _archOf[index] = arch;
            _rowOf[index] = row;
            AliveCount++;
            return id;
        }

        /// <summary>
        /// 按指定 EntityId 生成实体(读档重建专用,M1):保留存档中的 index/generation,
        /// 使库存/驯服/任务等跨域引用无需重映射。调用前世界必须已 <see cref="Clear"/>。
        /// </summary>
        public EntityId SpawnWithId(ArchetypeId archId, EntityId id)
        {
            if (!_archetypes.TryGetValue(archId.Hash, out Archetype? arch))
                throw new SimException($"SpawnWithId 未知 archetype:{archId}");
            if (!id.IsValid)
                throw new SimException("SpawnWithId 拒绝无效 EntityId");

            int index = id.Index;
            if (index >= (1 << 24))
                throw new SimException($"SpawnWithId 索引越界:{index}");
            EnsureCapacity(index);
            if (_generation[index] != 0 || _archOf[index] != null)
                throw new SimException($"SpawnWithId 槽位冲突:{id}");

            _generation[index] = id.Generation;
            if (index >= _nextIndex) _nextIndex = index + 1;

            EntityId stored = EntityId.FromParts(index, id.Generation);
            int row = arch.AppendRow(stored);
            _archOf[index] = arch;
            _rowOf[index] = row;
            AliveCount++;
            return stored;
        }

        /// <summary>
        /// 清空全部实体(读档重建前调用):保留 archetype 注册,行数据/槽位/回收队列全部复位。
        /// 调用后既有 EntityId 全部失效;实体引用由存档原样重建。
        /// </summary>
        public void Clear()
        {
            for (int i = 0; i < _archetypesSorted.Count; i++)
                _archetypesSorted[i].ClearRows();
            Array.Clear(_archOf, 0, _archOf.Length);
            Array.Clear(_rowOf, 0, _rowOf.Length);
            Array.Clear(_generation, 0, _generation.Length);
            Array.Clear(_dead, 0, _dead.Length);
            _freeIndices.Clear();
            _nextIndex = 0;
            _pendingReclaim.Clear();
            AliveCount = 0;
        }

        /// <summary>置死亡标记并排队回收:立即可见为不存在;行移除在 tick 末(<see cref="ReclaimDespawned"/>)。</summary>
        public void Despawn(EntityId id)
        {
            int index = id.Index;
            ValidateAlive(id, index);
            _dead[index] = true;
            AliveCount--;
            _pendingReclaim.Add(id);
        }

        /// <summary>
        /// tick 末回收队列中的死亡实体:swap-remove 出行、generation+1、槽位复用
        /// (02 §2.7 "tick 末回收"——EntityCore 在 0x001 TickEnd 完成后调用)。
        /// </summary>
        public void ReclaimDespawned()
        {
            for (int i = 0; i < _pendingReclaim.Count; i++)
            {
                EntityId id = _pendingReclaim[i];
                int index = id.Index;
                Archetype arch = _archOf[index]!;
                int row = _rowOf[index];

                EntityId moved = arch.RemoveRowSwap(row);
                if (moved != id)
                    _rowOf[moved.Index] = row; // 末行实体被移到 row,更新其行号

                _archOf[index] = null;
                _rowOf[index] = -1;
                _dead[index] = false;

                // generation+1(255 回绕到 1,跳过 0):旧 ID 引用全部失效
                byte gen = _generation[index];
                _generation[index] = gen == 255 ? (byte)1 : (byte)(gen + 1);
                _freeIndices.Enqueue(index);
            }
            _pendingReclaim.Clear();
        }

        // ==================== 组件访问 ====================

        /// <summary>实体是否存在且存活(未 Despawn、generation 匹配)。</summary>
        public bool Exists(EntityId id)
        {
            if (!id.IsValid) return false;
            int index = id.Index;
            return index < _nextIndex && _generation[index] == id.Generation && !_dead[index];
        }

        public bool Has<T>(EntityId id) where T : unmanaged, IComponent
        {
            if (!Exists(id)) return false;
            return _archOf[id.Index]!.HasType<T>();
        }

        /// <summary>取组件 ref。实体不存在/无组件 = 内部不变量破坏,抛 <see cref="SimException"/>。</summary>
        public ref T Get<T>(EntityId id) where T : unmanaged, IComponent
        {
            int index = id.Index;
            ValidateAlive(id, index);
            Archetype arch = _archOf[index]!;
            if (!arch.HasType<T>())
                throw new SimException($"实体 {id} 无组件 {typeof(T).Name}");
            return ref arch.GetColumn<T>().GetValueRef(_rowOf[index]);
        }

        public void Set<T>(EntityId id, in T value) where T : unmanaged, IComponent
        {
            Get<T>(id) = value;
        }

        /// <summary>添加组件:跨 archetype 迁移(02 §2.7)。已持有该组件 = 内部错误,抛异常。</summary>
        public void Add<T>(EntityId id, in T value) where T : unmanaged, IComponent
        {
            int index = id.Index;
            ValidateAlive(id, index);
            Archetype src = _archOf[index]!;
            int srcRow = _rowOf[index];

            if (src.HasType<T>())
                throw new SimException($"实体 {id} 已持有组件 {typeof(T).Name}(Add 前应先 Has 判断)");

            // 目标类型集 = 源集 + T(排序)
            Type[] targetTypes = new Type[src.Types.Length + 1];
            Array.Copy(src.Types, targetTypes, src.Types.Length);
            targetTypes[src.Types.Length] = typeof(T);
            Archetype dst = GetOrCreateByTypes(targetTypes);

            int dstRow = dst.AppendRow(id);
            // 目标各列填值:T 列用入参,其余列从源行复制
            for (int t = 0; t < dst.Types.Length; t++)
            {
                Type type = dst.Types[t];
                if (type == typeof(T)) continue;
                dst.GetColumnByType(type).CopyFrom(src.GetColumnByType(type), srcRow, dstRow);
            }
            dst.GetColumn<T>().GetValueRef(dstRow) = value;

            FinishMigration(id, index, src, srcRow, dst, dstRow);
        }

        /// <summary>移除组件:跨 archetype 迁移(Add 的逆过程)。无该组件 = 内部错误,抛异常。</summary>
        public void Remove<T>(EntityId id) where T : unmanaged, IComponent
        {
            int index = id.Index;
            ValidateAlive(id, index);
            Archetype src = _archOf[index]!;
            int srcRow = _rowOf[index];

            if (!src.HasType<T>())
                throw new SimException($"实体 {id} 无组件 {typeof(T).Name}(Remove 前应先 Has 判断)");

            // 目标类型集 = 源集 - T
            Type[] targetTypes = new Type[src.Types.Length - 1];
            int w = 0;
            for (int t = 0; t < src.Types.Length; t++)
                if (src.Types[t] != typeof(T)) targetTypes[w++] = src.Types[t];
            Archetype dst = GetOrCreateByTypes(targetTypes);

            int dstRow = dst.AppendRow(id);
            for (int t = 0; t < dst.Types.Length; t++)
            {
                Type type = dst.Types[t];
                dst.GetColumnByType(type).CopyFrom(src.GetColumnByType(type), srcRow, dstRow);
            }

            FinishMigration(id, index, src, srcRow, dst, dstRow);
        }

        /// <summary>迁移收尾:源行 swap-remove(末行实体行号更新)+ 实体索引指向目标。</summary>
        private void FinishMigration(EntityId id, int index, Archetype src, int srcRow, Archetype dst, int dstRow)
        {
            EntityId moved = src.RemoveRowSwap(srcRow);
            if (moved != id)
                _rowOf[moved.Index] = srcRow;
            _archOf[index] = dst;
            _rowOf[index] = dstRow;
        }

        // ==================== 查询(02 §2.7 确定性遍历) ====================

        public int Count<A, B>()
            where A : unmanaged, IComponent where B : unmanaged, IComponent
        {
            int total = 0;
            for (int i = 0; i < _archetypesSorted.Count; i++)
            {
                Archetype arch = _archetypesSorted[i];
                if (!arch.HasType<A>() || !arch.HasType<B>()) continue;
                // 口径与 QueryInto 一致:只计存活行(despawn 排队行不计,防缓冲区尺寸失配)
                ReadOnlySpan<EntityId> ids = arch.EntitySpan;
                for (int r = 0; r < arch.RowCount; r++)
                    if (!_dead[ids[r].Index]) total++;
            }
            return total;
        }

        public int Count<A, B, C>()
            where A : unmanaged, IComponent where B : unmanaged, IComponent where C : unmanaged, IComponent
        {
            int total = 0;
            for (int i = 0; i < _archetypesSorted.Count; i++)
            {
                Archetype arch = _archetypesSorted[i];
                if (!arch.HasType<A>() || !arch.HasType<B>() || !arch.HasType<C>()) continue;
                // 口径与 QueryInto 一致:只计存活行(despawn 排队行不计)
                ReadOnlySpan<EntityId> ids = arch.EntitySpan;
                for (int r = 0; r < arch.RowCount; r++)
                    if (!_dead[ids[r].Index]) total++;
            }
            return total;
        }

        /// <summary>
        /// 收集持有 A、B 的存活实体 ID:archetype Id 升序 → 存储行序(确定性),缓冲满截断。
        /// </summary>
        public int QueryInto<A, B>(Span<EntityId> buffer)
            where A : unmanaged, IComponent where B : unmanaged, IComponent
        {
            int n = 0;
            for (int i = 0; i < _archetypesSorted.Count && n < buffer.Length; i++)
            {
                Archetype arch = _archetypesSorted[i];
                if (!arch.HasType<A>() || !arch.HasType<B>()) continue;
                for (int r = 0; r < arch.RowCount && n < buffer.Length; r++)
                {
                    EntityId e = arch.GetEntityAt(r);
                    if (!_dead[e.Index]) buffer[n++] = e;
                }
            }
            return n;
        }

        /// <summary>三组件查询,顺序语义同 <see cref="QueryInto{A,B}"/>。</summary>
        public int QueryInto<A, B, C>(Span<EntityId> buffer)
            where A : unmanaged, IComponent where B : unmanaged, IComponent where C : unmanaged, IComponent
        {
            int n = 0;
            for (int i = 0; i < _archetypesSorted.Count && n < buffer.Length; i++)
            {
                Archetype arch = _archetypesSorted[i];
                if (!arch.HasType<A>() || !arch.HasType<B>() || !arch.HasType<C>()) continue;
                for (int r = 0; r < arch.RowCount && n < buffer.Length; r++)
                {
                    EntityId e = arch.GetEntityAt(r);
                    if (!_dead[e.Index]) buffer[n++] = e;
                }
            }
            return n;
        }

        // ==================== 内部 ====================

        private void ValidateAlive(EntityId id, int index)
        {
            if (!id.IsValid || index < 0 || index >= _nextIndex
                || _generation[index] != id.Generation || _dead[index])
                throw new SimException($"实体 {id} 不存在或已死亡(内部引用悬垂?)");
        }

        private void EnsureCapacity(int index)
        {
            if (index < _archOf.Length) return;
            int next = Math.Max(_archOf.Length * 2, index + 1);
            Array.Resize(ref _archOf, next);
            Array.Resize(ref _rowOf, next);
            Array.Resize(ref _generation, next);
            Array.Resize(ref _dead, next);
        }
    }
}
