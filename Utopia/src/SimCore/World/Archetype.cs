using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// ArchetypeId(02 §2.7):组件类型集(排序后)的哈希。
    /// 排序键 = 组件类型全名(序数比较),哈希 = 排序后类型名序列的 FNV-1a 32 位——
    /// 类型名是程序集内的稳定标识,同程序集跨平台/跨运行得到相同 Id(确定性)。
    /// </summary>
    public readonly struct ArchetypeId : IEquatable<ArchetypeId>
    {
        /// <summary>FNV-1a 初始偏移量。</summary>
        private const uint FnvOffset = 2166136261;

        /// <summary>FNV-1a 质数。</summary>
        private const uint FnvPrime = 16777619;

        /// <summary>哈希值。</summary>
        public readonly uint Hash;

        public ArchetypeId(uint hash) { Hash = hash; }

        /// <summary>由排序后的组件类型数组计算 Id(组件名按序数排序后 FNV-1a)。</summary>
        public static ArchetypeId Compute(ReadOnlySpan<Type> typesSorted)
        {
            uint hash = FnvOffset;
            for (int i = 0; i < typesSorted.Length; i++)
            {
                string name = typesSorted[i].FullName ?? typesSorted[i].Name;
                for (int c = 0; c < name.Length; c++)
                {
                    hash ^= name[c];
                    hash *= FnvPrime;
                }
                hash ^= 0xFF; // 类型名分隔符,防 "AB"+"C" 与 "A"+"BC" 同串
                hash *= FnvPrime;
            }
            return new ArchetypeId(hash);
        }

        public static bool operator ==(ArchetypeId a, ArchetypeId b) => a.Hash == b.Hash;
        public static bool operator !=(ArchetypeId a, ArchetypeId b) => a.Hash != b.Hash;
        public bool Equals(ArchetypeId other) => Hash == other.Hash;
        public override bool Equals(object? obj) => obj is ArchetypeId other && Equals(other);
        public override int GetHashCode() => (int)Hash;
        public override string ToString() => $"arch:0x{Hash:X8}";
    }

    /// <summary>
    /// Archetype(02 §2.7):组件类型集相同的实体群的 SoA 列存储。
    ///
    /// <para>布局:每组件类型一列(typed T[] 追加式分配),行 = 实体;行 → 实体的映射存于
    /// 本类实体数组(World 平行数组同时反向索引);删除 = 与末行交换(swap-remove)后行数 -1,
    /// 被移动的末行实体 ID 返回给 World 更新其行号。</para>
    ///
    /// <para><b>确定性</b>:行序只由操作序列决定(追加 / swap-remove 都是确定性的),同输入同布局;
    /// 这是查询遍历顺序的根基(02 §2.7 迭代顺序只来自存储行序)。</para>
    /// </summary>
    public sealed class Archetype
    {
        /// <summary>本 archetype 的 Id(组件集哈希)。</summary>
        public readonly ArchetypeId Id;

        /// <summary>组件类型集(排序后,固定序——查询与迁移的契约)。</summary>
        public readonly Type[] Types;

        private EntityId[] _entities;
        private readonly ColumnBase[] _columns;
        private int _rowCount;
        private readonly Dictionary<Type, int> _columnIndex = new Dictionary<Type, int>();

        /// <summary>当前行数(= 实体数)。</summary>
        public int RowCount => _rowCount;

        /// <summary>行 → 实体 ID(前 RowCount 项有效;数组随扩容重建,勿跨扩容持有 ref)。</summary>
        public ReadOnlySpan<EntityId> EntitySpan => _entities.AsSpan(0, _rowCount);

        internal Archetype(Type[] typesSorted)
        {
            Id = ArchetypeId.Compute(typesSorted);
            Types = typesSorted;
            _entities = new EntityId[8];
            _columns = new ColumnBase[typesSorted.Length];
            for (int i = 0; i < typesSorted.Length; i++)
            {
                _columns[i] = ColumnBase.Create(typesSorted[i]);
                _columnIndex.Add(typesSorted[i], i);
            }
        }

        /// <summary>是否含某组件类型(查询过滤)。</summary>
        public bool HasType<T>() where T : unmanaged, IComponent => _columnIndex.ContainsKey(typeof(T));

        /// <summary>取类型 T 的列(World.Get/Set 用)。</summary>
        internal Column<T> GetColumn<T>() where T : unmanaged, IComponent
        {
            if (!_columnIndex.TryGetValue(typeof(T), out int index))
                throw new SimException($"Archetype {Id} 无组件 {typeof(T).Name}");
            return (Column<T>)_columns[index];
        }

        /// <summary>按类型取列(迁移复制桥)。</summary>
        internal ColumnBase GetColumnByType(Type componentType)
        {
            if (!_columnIndex.TryGetValue(componentType, out int index))
                throw new SimException($"Archetype {Id} 无组件 {componentType.Name}");
            return _columns[index];
        }

        /// <summary>取第 row 行的实体 ID。</summary>
        internal EntityId GetEntityAt(int row) => _entities[row];

        /// <summary>追加一行(实体 + 各列 default),返回行号。</summary>
        internal int AppendRow(EntityId id)
        {
            if (_rowCount == _entities.Length) Grow();
            _entities[_rowCount] = id;
            for (int i = 0; i < _columns.Length; i++)
                _columns[i].AppendDefault();
            return _rowCount++;
        }

        /// <summary>
        /// swap-remove 第 row 行:末行实体的数据(含实体 ID)移到 row(返回被移动的末行实体 ID,
        /// 其行号变更为 row,由 World 更新平行数组);调用方保证 row &lt; RowCount。
        /// </summary>
        internal EntityId RemoveRowSwap(int row)
        {
            int last = _rowCount - 1;
            EntityId moved = _entities[last];
            _entities[row] = moved; // 实体 ID 同步换行(列数据已由 SwapRemove 处理)
            for (int i = 0; i < _columns.Length; i++)
                _columns[i].SwapRemove(row, last);
            _rowCount = last;
            return moved;
        }

        private void Grow()
        {
            int next = Math.Max(8, _rowCount * 2);
            Array.Resize(ref _entities, next);
            for (int i = 0; i < _columns.Length; i++)
                _columns[i].EnsureCapacity(next);
        }

        /// <summary>
        /// 清空全部行(读档重建前的世界重置;列容量保留)。列计数必须一起清零,
        /// 否则 AppendDefault 会写到旧行之后,新实体读到上一档第 0 行的残留组件。
        /// </summary>
        internal void ClearRows()
        {
            _rowCount = 0;
            for (int i = 0; i < _columns.Length; i++)
                _columns[i].Clear();
        }
    }

    // ========================================================================
    // 列存储(typed SoA 列)
    // ========================================================================

    /// <summary>列基类:类型擦除桥(迁移复制/swap-remove/扩容),实例由 <see cref="Create"/> 工厂生成。</summary>
    internal abstract class ColumnBase
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, Func<ColumnBase>> _factories =
            new System.Collections.Concurrent.ConcurrentDictionary<Type, Func<ColumnBase>>();

        /// <summary>当前行数。</summary>
        public abstract int Count { get; }

        /// <summary>追加一行 default 值。</summary>
        public abstract void AppendDefault();

        /// <summary>清空全部行(计数归零;容量保留)。</summary>
        public abstract void Clear();

        /// <summary>容量保证(扩容到至少 capacity)。</summary>
        public abstract void EnsureCapacity(int capacity);

        /// <summary>swap-remove:last 行数据移到 row,行数 -1。</summary>
        public abstract void SwapRemove(int row, int last);

        /// <summary>跨列复制:src 列第 srcRow 行 → 本列第 dstRow 行(调用方保证两列同组件类型)。</summary>
        public abstract void CopyFrom(ColumnBase src, int srcRow, int dstRow);

        /// <summary>
        /// 按组件类型创建列工厂(委托缓存:反射只在首次出现该类型的 archetype 时发生)。
        /// 锁保护静态缓存注册(并行装配竞态防御);运行期命中缓存 = 零锁。
        /// </summary>
        public static ColumnBase Create(Type componentType)
        {
            // ConstructorInfo 无法直接绑成委托(CreateDelegate 只收 MethodInfo),用
            // Activator 包一层缓存:反射成本仅首次注册该组件类型时发生一次。
            Func<ColumnBase> factory = _factories.GetOrAdd(componentType, static type =>
            {
                Type columnType = typeof(Column<>).MakeGenericType(type);
                return () => (ColumnBase)Activator.CreateInstance(columnType)!;
            });
            return factory();
        }
    }

    /// <summary>typed 列:追加式 T[] 数组,swap-remove 与跨列复制。</summary>
    internal sealed class Column<T> : ColumnBase where T : unmanaged
    {
        private T[] _data = new T[8];
        private int _count;

        /// <summary>当前行数。</summary>
        public override int Count => _count;

        public override void AppendDefault()
        {
            if (_count == _data.Length) EnsureCapacity(Math.Max(8, _count * 2));
            _data[_count++] = default;
        }

        public override void Clear() => _count = 0;

        public override void EnsureCapacity(int capacity)
        {
            if (capacity > _data.Length) Array.Resize(ref _data, capacity);
        }

        public override void SwapRemove(int row, int last)
        {
            _data[row] = _data[last];
            _count = last;
        }

        public override void CopyFrom(ColumnBase src, int srcRow, int dstRow)
        {
            _data[dstRow] = ((Column<T>)src)._data[srcRow];
        }

        /// <summary>取行值 ref(运行期只读纪律:扩容前取的 ref 在扩容后失效,02 §2.7)。</summary>
        public ref T GetValueRef(int row) => ref _data[row];
    }
}
