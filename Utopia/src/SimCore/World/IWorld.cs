using System;
using SimCore.Components;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// 实体世界接口(02 §2.7):archetype-lite ECS 存储的对外视图。
    ///
    /// <para><b>确定性遍历纪律</b>(关键,02 §2.7):
    /// <list type="bullet">
    /// <item>查询按 archetype id 升序遍历匹配 archetype,行序 = 存储行序(迁移只做确定性
    ///       swap-remove/append,同输入同布局);</item>
    /// <item>禁止任何"按字典序/哈希序迭代实体集合"的写法——迭代顺序只来自存储行序;</item>
    /// <item>Get 返回 ref,运行期(系统 tick 中)不得触发结构变更(Add/Remove/Spawn 会迁移行列、
    ///       重分配列数组,使已取 ref 失效)——结构变更只允许发生在请求处理器/装配点。</item>
    /// </list></para>
    ///
    /// <para><b>生命周期</b>:<see cref="Despawn"/> 置死亡标记并排队,tick 末由
    /// <see cref="World.ReclaimDespawned"/> 回收(generation+1,防悬垂引用)。</para>
    /// </summary>
    public interface IWorld
    {
        /// <summary>按 archetype 生成实体(组件初值 = default),返回带 generation 的 ID。</summary>
        EntityId Spawn(ArchetypeId arch);

        /// <summary>按指定 ID 生成实体(读档重建;世界须已 Clear,M1)。</summary>
        EntityId SpawnWithId(ArchetypeId arch, EntityId id);

        /// <summary>清空全部实体(读档重建前,M1)。</summary>
        void Clear();

        /// <summary>置死亡标记并排队回收(立即可见为不存在;行移除在 tick 末)。</summary>
        void Despawn(EntityId id);

        /// <summary>实体是否存在且存活(未 Despawn、generation 匹配)。</summary>
        bool Exists(EntityId id);

        /// <summary>实体是否持有组件 T(不存在的实体返回 false,不抛异常)。</summary>
        bool Has<T>(EntityId id) where T : unmanaged, IComponent;

        /// <summary>取组件 ref(只读语境请配合只读代码纪律;实体不存在/无组件 = 内部错误,抛 <see cref="SimException"/>)。</summary>
        ref T Get<T>(EntityId id) where T : unmanaged, IComponent;

        /// <summary>整体写入组件值。</summary>
        void Set<T>(EntityId id, in T value) where T : unmanaged, IComponent;

        /// <summary>添加组件:跨 archetype 迁移(确定性 swap-remove + 目标 archetype 追加,02 §2.7)。</summary>
        void Add<T>(EntityId id, in T value) where T : unmanaged, IComponent;

        /// <summary>移除组件:跨 archetype 迁移(Add 的逆过程)。</summary>
        void Remove<T>(EntityId id) where T : unmanaged, IComponent;

        /// <summary>持有 A、B 两组件(且存活)的实体数(QueryInto 缓冲尺寸用)。</summary>
        int Count<A, B>() where A : unmanaged, IComponent where B : unmanaged, IComponent;

        /// <summary>持有 A、B、C 三组件的实体数。</summary>
        int Count<A, B, C>() where A : unmanaged, IComponent where B : unmanaged, IComponent where C : unmanaged, IComponent;

        /// <summary>
        /// 收集持有 A、B 的实体 ID 到缓冲(返回写入数)。
        /// 顺序 = archetype id 升序 → 存储行序(确定性);缓冲不足时截断(调用方按 Count 开缓冲)。
        /// </summary>
        int QueryInto<A, B>(Span<EntityId> buffer)
            where A : unmanaged, IComponent where B : unmanaged, IComponent;

        /// <summary>收集持有 A、B、C 的实体 ID 到缓冲,顺序语义同 <see cref="QueryInto{A,B}"/>。</summary>
        int QueryInto<A, B, C>(Span<EntityId> buffer)
            where A : unmanaged, IComponent where B : unmanaged, IComponent where C : unmanaged, IComponent;

        /// <summary>
        /// tick 末回收 Despawn 队列:swap-remove 出行、generation+1、槽位复用。
        /// 由 EntityCore 在 0x001 TickEnd 处理末尾调用(02 §2.7 "tick 末回收")。
        /// </summary>
        void ReclaimDespawned();

        /// <summary>当前存活实体总数(存活口径,已 Despawn 的不计)。</summary>
        int AliveCount { get; }
    }
}
