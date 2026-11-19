using System;
using System.Collections.Generic;

namespace SimCore.Infra
{
    /// <summary>事件处理器签名:装配期注册的静态方法/委托,运行期只读(02 §2.5)。</summary>
    /// <param name="ev">事件(含载荷句柄,handler 内可经 arena 读取)。</param>
    public delegate void SimEventHandler(in SimEvent ev);

    /// <summary>
    /// 事件总线(02 §2.5 / 01 §1.7):tick 内立即同步派发(T-03)。
    ///
    /// <para><b>派发算法</b>:
    /// <code>
    /// Publish → 若 Depth ≥ 3 丢弃+日志(递归守卫,ADR-0013)
    ///        → Depth++
    ///        → Directed:按 Type 查静态所有者处理器表,再查按实体定向表
    ///        → Broadcast:遍历该类型订阅者数组,按注册顺序调用
    ///        → Depth--
    /// </code>
    /// 发布顺序 = 派发顺序 = 确定性顺序;处理器内可再 Publish(被动级联)。</para>
    ///
    /// <para><b>性能约定</b>(02 §2.5):订阅者回调禁止分配(载荷走 TickArena),单 tick 事件总量
    /// ≤2000(含级联);订阅表装配期填充、运行期只读——零锁、确定性。</para>
    /// </summary>
    public sealed class EventBus : IEventBus
    {
        /// <summary>事件类型 ID 上限:0x1D0(01 §1.7 分段表最大段 GatheringCore 预留至 0x1CF,v0.3)。</summary>
        private const int MaxEventType = 0x200; // S 批:统一技能段 0x1E0-0x1EF;上限预留到 0x1FF

        /// <summary>广播订阅表:按事件类型索引的订阅者列表(装配期注册,运行期只读)。</summary>
        private readonly List<SimEventHandler>?[] _subscribers = new List<SimEventHandler>?[MaxEventType];

        /// <summary>定向请求的静态所有者处理器表:Type → 处理器(0x100→EntityCore、0x110→WorldCore…)。</summary>
        private readonly Dictionary<ushort, SimEventHandler> _directedByType = new Dictionary<ushort, SimEventHandler>();

        /// <summary>按实体定向处理器表:(Type &lt;&lt; 32) | entityId → 处理器(特殊实体自持处理器,可选扩展)。</summary>
        private readonly Dictionary<ulong, SimEventHandler> _directedByEntity = new Dictionary<ulong, SimEventHandler>();

        /// <summary>当前递归深度(全局共享,01 §1.7 递归守卫)。</summary>
        public int Depth { get; private set; }

        /// <summary>已发布事件总数(含被递归守卫丢弃的)。</summary>
        public int PublishedCount { get; private set; }

        /// <summary>因递归超限丢弃的事件数(ADR-0013,>3 层丢弃,开发面板计数)。</summary>
        public int DroppedRecursionCount { get; private set; }

        /// <summary>递归超限日志限频:前 10 条逐条打,之后每 500 条打一次(防止战斗反射链刷屏)。</summary>
        private int _lastRecursionLogCount;

        /// <summary>无处理器定向事件数(装配遗漏的诊断信号,不算错误但应归零)。</summary>
        public int UnhandledDirectedCount { get; private set; }

        /// <summary>
        /// 发布并立即同步派发(T-03)。
        /// 递归守卫:Depth ≥ 3 时丢弃 + 日志(允许 A→B→C 三层级联,D 的再发布被丢弃)。
        /// </summary>
        public void Publish(in SimEvent ev)
        {
            PublishedCount++;
            if (ev.Type >= MaxEventType)
            {
                // 广播订阅表是定长数组;越界类型会在 DispatchBroadcast 直接越界读。
                SimLog.Error($"EventBus.Publish 事件类型越界:0x{ev.Type:X4},已丢弃");
                return;
            }

            // 递归守卫:允许的嵌套派发深度为 0/1/2(三层级联),再深丢弃
            if (Depth >= 3)
            {
                DroppedRecursionCount++;
                if (DroppedRecursionCount <= 10 || DroppedRecursionCount - _lastRecursionLogCount >= 500)
                {
                    _lastRecursionLogCount = DroppedRecursionCount;
                    SimLog.Warn($"EventBus 递归超限(>3),事件 0x{ev.Type:X3} 丢弃(ADR-0013;累计 {DroppedRecursionCount})");
                }
                return;
            }

            Depth++;
            try
            {
                if (ev.IsDirected)
                    DispatchDirected(in ev);
                else
                    DispatchBroadcast(in ev);
            }
            finally
            {
                Depth--;
            }
        }

        /// <summary>订阅广播事件(装配期注册;运行期追加会破坏确定性,只允许构造阶段调用)。</summary>
        public void Subscribe(ushort type, SimEventHandler handler)
        {
            ValidateType(type);
            List<SimEventHandler>? list = _subscribers[type];
            if (list == null)
            {
                list = new List<SimEventHandler>(4);
                _subscribers[type] = list;
            }
            // 重复注册视为装配错误(同一模块订阅同一事件两次 = 双重结算)
            if (list.Contains(handler))
                throw new SimException($"EventBus.Subscribe 重复注册:事件 0x{type:X3}");
            list.Add(handler);
        }

        /// <summary>
        /// 注册定向请求的静态所有者处理器(装配期,01 §1.7):
        /// 0x100/0x101/0x102/0x103/0x104/0x105 → EntityCore、0x110 → WorldCore、0x120/0x121 → CombatCore…
        /// 定向事件按 Type 查本表派发,Target 仅为载荷上下文。同一 Type 只允许一个所有者(重复注册抛异常)。
        /// </summary>
        public void SubscribeDirected(ushort type, SimEventHandler handler)
        {
            ValidateType(type);
            if (_directedByType.ContainsKey(type))
                throw new SimException($"EventBus.SubscribeDirected 重复绑定:事件 0x{type:X3}");
            _directedByType.Add(type, handler);
        }

        /// <summary>
        /// 注册按实体定向的处理器(可选扩展:特定实体自行处理某类定向事件,优先级高于静态类型表)。
        /// </summary>
        public void SubscribeDirected(ushort type, EntityId owner, SimEventHandler handler)
        {
            ValidateType(type);
            if (!owner.IsValid) throw new SimException("EventBus.SubscribeDirected owner 无效");
            ulong key = ((ulong)type << 32) | owner.Value;
            if (_directedByEntity.ContainsKey(key))
                throw new SimException($"EventBus.SubscribeDirected 重复绑定:事件 0x{type:X3} 实体 {owner}");
            _directedByEntity.Add(key, handler);
        }

        // ==================== 内部派发 ====================

        /// <summary>定向派发:按实体定向表优先,其次静态类型表;无处理器 → 计数 + Debug 日志。</summary>
        private void DispatchDirected(in SimEvent ev)
        {
            ulong key = ((ulong)ev.Type << 32) | ev.Target.Value;
            if (_directedByEntity.TryGetValue(key, out SimEventHandler? handler)
                || _directedByType.TryGetValue(ev.Type, out handler))
            {
                handler(in ev);
                return;
            }
            UnhandledDirectedCount++;
            SimLog.Debug($"定向事件 0x{ev.Type:X3} 无处理器(装配遗漏?),Target={ev.Target}");
        }

        /// <summary>广播派发:按注册顺序调用该类型全部订阅者;无订阅者 = 正常空操作(如 0x12B 无 ItemCore)。</summary>
        private void DispatchBroadcast(in SimEvent ev)
        {
            List<SimEventHandler>? list = _subscribers[ev.Type];
            if (list == null) return;
            // 订阅者禁止在回调中修改订阅表(运行期只读约定)
            for (int i = 0; i < list.Count; i++)
                list[i](in ev);
        }

        private static void ValidateType(ushort type)
        {
            if (type >= MaxEventType)
                throw new SimException($"EventBus 事件类型越界:0x{type:X4}");
        }
    }

    /// <summary>事件总线接口(02 §2.5):域模块经 SimContext 持有的只发不订阅视图(订阅发生在装配期)。</summary>
    public interface IEventBus
    {
        /// <summary>发布并立即同步派发(T-03)。</summary>
        void Publish(in SimEvent ev);

        /// <summary>当前递归深度(递归守卫计数)。</summary>
        int Depth { get; }
    }
}
