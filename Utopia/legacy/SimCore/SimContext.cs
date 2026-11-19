using SimCore.Content;
using SimCore.Infra;
using DomainCombat = SimCore.Domain.CombatCore;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.World
{
    /// <summary>
    /// SimContext(02 §2.8):tick 上下文,系统纯函数纪律的依赖视图。
    ///
    /// <para>ref struct:仅在调用栈内传递(系统 Tick(in SimContext)),不可存储——
    /// 跨 tick 状态只能存在于组件或机制模块内部结构中(02 §2.8 系统纯函数纪律)。</para>
    ///
    /// <para>读接口由域模块装配时注入,SimEngine 汇总;其余查询接口(ISurvivalQuery/
    /// IItemQuery/IEconomyQuery/IMoralityQuery/IAIQuery/IAutoQuery/IQuestQuery)随各自里程碑加入。</para>
    /// </summary>
    public readonly ref struct SimContext
    {
        /// <summary>当前 tick(ulong,从 0 单调递增,30Hz)。</summary>
        public readonly ulong Tick;

        /// <summary>实体世界(ECS 存储,02 §2.7)。</summary>
        public readonly IWorld World;

        /// <summary>事件总线(01 §1.7)。</summary>
        public readonly IEventBus Bus;

        /// <summary>tick 载荷暂存区(01 §1.8)。</summary>
        public readonly TickArena Arena;

        /// <summary>内容只读视图(02 §2.6)。</summary>
        public readonly IContent Content;

        /// <summary>实体查询(04 §4.2)。</summary>
        public readonly DomainEntity.IEntityQuery Entities;

        /// <summary>世界查询(04 §4.1)。</summary>
        public readonly DomainWorld.IWorldQuery WorldQ;

        /// <summary>战斗查询(04 §4.3)。</summary>
        public readonly DomainCombat.ICombatQuery CombatQ;

        public SimContext(ulong tick, IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entities, DomainWorld.IWorldQuery worldQ, DomainCombat.ICombatQuery combatQ)
        {
            Tick = tick;
            World = world;
            Bus = bus;
            Arena = arena;
            Content = content;
            Entities = entities;
            WorldQ = worldQ;
            CombatQ = combatQ;
        }
    }
}
