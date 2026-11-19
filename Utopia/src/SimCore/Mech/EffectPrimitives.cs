using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 请求槽(03 §3.7 补充定义):效果原语的唯一出口。
    /// 原语只发定向请求(经 0x100/0x101/0x102/0x120),绝不调 IWorld.Set/Add/Remove、
    /// 绝不写 Comp*——CI 审查:Mech 出现 IWorld 写调用即失败。
    /// </summary>
    public interface IRequestSink
    {
        /// <summary>在 TickArena 分配载荷结构体,返回句柄。</summary>
        uint Alloc<T>(in T payload) where T : unmanaged;

        /// <summary>发送事件(立即同步派发,T-03)。</summary>
        void Send(in SimEvent ev);
    }

    /// <summary>
    /// RequestSink 默认实现:绑定 TickArena + IEventBus 的薄适配器。
    /// 无状态(仅持有引用),SimEngine 装配期创建一次,全局共享。
    /// </summary>
    public sealed class RequestSink : IRequestSink
    {
        private readonly TickArena _arena;
        private readonly IEventBus _bus;

        public RequestSink(TickArena arena, IEventBus bus)
        {
            _arena = arena;
            _bus = bus;
        }

        public uint Alloc<T>(in T payload) where T : unmanaged => _arena.Alloc(payload);

        public void Send(in SimEvent ev) => _bus.Publish(ev);
    }

    /// <summary>
    /// 效果执行上下文(03 §3.7 补充定义,字段固定六项):
    /// Actor = 被动持有者(施动者),Target = 效果目标,Value = 透传数值,
    /// Rng = 调用方注入的确定性随机流,Depth = 效果递归深度,Sink = 唯一请求出口。
    /// </summary>
    public ref struct EffectContext
    {
        /// <summary>施动者(被动持有者/技能施法者)。</summary>
        public EntityId Actor;
        /// <summary>效果目标。</summary>
        public EntityId Target;
        /// <summary>透传数值(触发事件的主数值)。</summary>
        public Fp32 Value;
        /// <summary>确定性随机流(引用语义,消耗顺序固定)。</summary>
        public ref RngStream Rng;
        /// <summary>效果嵌套深度(组合原语递归 +1,≥3 丢弃)。</summary>
        public int Depth;
        /// <summary>请求出口。</summary>
        public IRequestSink Sink;
        /// <summary>触发本效果的技能句柄(0 = 非技能;临时修正按它刷新而非叠加)。</summary>
        public ushort SkillRef;
    }

    /// <summary>效果执行器签名(03 §3.7 补充定义;EffectArgs ≡ <see cref="EffectSpec"/>,M0 校准)。</summary>
    public delegate void EffectExecutor(ref EffectContext ctx, in EffectSpec spec);

    /// <summary>
    /// EffectPrimitives:24 个数据驱动效果原语的注册表与执行器(03 §3.7)。
    ///
    /// <para><b>注册表纪律</b>:启动期按原语枚举固定序注册全部 24 项;运行期只 TryGetValue、
    /// 从不迭代字典(ContentDB 校验器以 TryGet false = 未知原语 = 校验失败)。</para>
    ///
    /// <para><b>出口唯一性</b>:原语唯一出口是 <see cref="IRequestSink"/>(定向请求事件);
    /// 效果按 DSL 数组序执行,随机消耗顺序固定;目标无效时除 summon/revive 外空操作。</para>
    ///
    /// <para><b>递归</b>:组合原语(chance/branch/target_select/condition_compare)递归执行子效果,
    /// Depth+1;嵌套 ≥3 层丢弃并计数(前三层仍发出,03 §3.7 测试)。</para>
    /// </summary>
    public sealed class EffectRegistry
    {
        /// <summary>效果嵌套上限:允许 3 层(第 4 层丢弃)。</summary>
        public const int MaxNesting = 3;

        /// <summary>概率判定刻度:随机数区间 [0,10000)。</summary>
        private const int ChanceScale = 10000;

        /// <summary>全部原语名(ContentDB 校验器引用,固定枚举序,05 §5.2 校验规则 2)。</summary>
        public static readonly string[] PrimitiveNames =
        {
            "stat_add", "stat_mult", "heal", "damage_mod", "apply_status", "remove_status",
            "chance", "cooldown_reduce", "cost_mod", "control", "displace", "summon", "revive",
            "drop_mod", "exp_mod", "lifesteal", "reflect", "shield", "crit_mod", "attack_speed_mod",
            "target_select", "condition_compare", "branch", "immunity", "damage",
            "flag_set", "grant_skill",
        };

        private readonly Dictionary<string, EffectExecutor> _executors = new Dictionary<string, EffectExecutor>(StringComparer.Ordinal);

        /// <summary>被深度守卫丢弃的效果数(开发面板计数)。</summary>
        public int DroppedByDepth { get; private set; }

        /// <summary>构造并注册全部 24 个原语(固定枚举序)。</summary>
        public EffectRegistry(in IContent content)
        {
            // 内容仅用于启动期校验辅助;运行期执行不依赖 content(载荷句柄由域模块解析)
            Register("stat_add", ExecStatAdd);
            Register("stat_mult", ExecStatMult);
            Register("heal", ExecHeal);
            Register("damage_mod", ExecDamageMod);
            Register("apply_status", ExecApplyStatus);
            Register("remove_status", ExecRemoveStatus);
            Register("chance", ExecChance);
            Register("cooldown_reduce", ExecCooldownReduce);
            Register("cost_mod", ExecCostMod);
            Register("control", ExecControl);
            Register("displace", ExecDisplace);
            Register("summon", ExecSummon);
            Register("revive", ExecRevive);
            Register("drop_mod", ExecDropMod);
            Register("exp_mod", ExecExpMod);
            Register("lifesteal", ExecLifesteal);
            Register("reflect", ExecReflect);
            Register("shield", ExecShield);
            Register("crit_mod", ExecCritMod);
            Register("attack_speed_mod", ExecAttackSpeedMod);
            Register("target_select", ExecTargetSelect);
            Register("condition_compare", ExecConditionCompare);
            Register("branch", ExecBranch);
            Register("immunity", ExecImmunity);
            Register("damage", ExecDamage); // M0 补充原语(8.7 #4)
            Register("flag_set", ExecFlagSet); // S-19:静态编译进 EntityState.SkillFlags
            Register("grant_skill", ExecGrantSkill); // 支线/天赋直接授予
        }

        /// <summary>按原语名查执行器(运行期只查不迭代;未知原语 = ContentDB 校验失败,此处返回 false)。</summary>
        public bool TryGet(string primitive, out EffectExecutor executor)
            => _executors.TryGetValue(primitive, out executor!);

        /// <summary>
        /// 执行一条效果规格(含深度守卫):执行期按枚举下标 O(1) 查执行器,不依赖字符串
        /// (字符串只在 ContentDB 加载期出现,04 §4.0 句柄化纪律)。
        /// </summary>
        public void Execute(ref EffectContext ctx, in EffectSpec spec)
        {
            if (ctx.Depth >= MaxNesting)
            {
                DroppedByDepth++;
                SimLog.Warn($"EffectPrimitives 嵌套超限(≥{MaxNesting}),原语 {spec.Primitive} 丢弃");
                return;
            }
            EffectExecutor? executor = _executorsByEnum[(int)spec.Primitive];
            if (executor == null)
                throw new SimException($"原语 {spec.Primitive} 未注册(ContentDB 校验应在启动期拦截)");
            executor(ref ctx, in spec);
        }

        // ==================== 注册与映射 ====================

        private readonly EffectExecutor?[] _executorsByEnum = new EffectExecutor?[27];

        private void Register(string name, EffectExecutor executor)
        {
            if (_executors.ContainsKey(name))
                throw new SimException($"EffectRegistry 重复注册原语:{name}");
            _executors.Add(name, executor);
            // 同时按枚举序建表(执行期 O(1),不依赖字符串)
            _executorsByEnum[(int)PrimitiveOf(name)] = executor;
        }

        private static EffectPrimitive PrimitiveOf(string name) => name switch
        {
            "stat_add" => EffectPrimitive.StatAdd,
            "stat_mult" => EffectPrimitive.StatMult,
            "heal" => EffectPrimitive.Heal,
            "damage_mod" => EffectPrimitive.DamageMod,
            "apply_status" => EffectPrimitive.ApplyStatus,
            "remove_status" => EffectPrimitive.RemoveStatus,
            "chance" => EffectPrimitive.Chance,
            "cooldown_reduce" => EffectPrimitive.CooldownReduce,
            "cost_mod" => EffectPrimitive.CostMod,
            "control" => EffectPrimitive.Control,
            "displace" => EffectPrimitive.Displace,
            "summon" => EffectPrimitive.Summon,
            "revive" => EffectPrimitive.Revive,
            "drop_mod" => EffectPrimitive.DropMod,
            "exp_mod" => EffectPrimitive.ExpMod,
            "lifesteal" => EffectPrimitive.Lifesteal,
            "reflect" => EffectPrimitive.Reflect,
            "shield" => EffectPrimitive.Shield,
            "crit_mod" => EffectPrimitive.CritMod,
            "attack_speed_mod" => EffectPrimitive.AttackSpeedMod,
            "target_select" => EffectPrimitive.TargetSelect,
            "condition_compare" => EffectPrimitive.ConditionCompare,
            "branch" => EffectPrimitive.Branch,
            "immunity" => EffectPrimitive.Immunity,
            "damage" => EffectPrimitive.Damage,
            "flag_set" => EffectPrimitive.FlagSet,
            "grant_skill" => EffectPrimitive.GrantSkill,
            _ => throw new SimException($"未知原语名:{name}"),
        };

        // ==================== 24 个执行器 ====================
        // 通用约定:Send 填 Flags=Directed、Source=Actor、Target=Target、Payload=Alloc(...);
        // 目标无效时除 summon/revive 外空操作;子效果按数组序执行(随机消耗顺序固定)。

        /// <summary>stat_add → 0x101(Add):属性加法修正。</summary>
        private void ExecStatAdd(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new AttrChangePayload(spec.StatKey, StatModes.Add, spec.Value, spec.DurationTicks, ctx.SkillRef);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.AttributeChangeRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>stat_mult → 0x101(Mult):属性乘法修正。</summary>
        private void ExecStatMult(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new AttrChangePayload(spec.StatKey, StatModes.Mult, spec.Value, spec.DurationTicks, ctx.SkillRef);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.AttributeChangeRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>heal → 0x100(Value = -raw):负值即治疗由 EntityCore 解释。</summary>
        private void ExecHeal(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new DamagePayload(DamageType.True, 0);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.DamageRequest, ctx.Target, ctx.Actor, -spec.Value, h));
        }

        /// <summary>damage_mod → 0x101(damage_out)。</summary>
        private void ExecDamageMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.DamageOut, StatModes.Mult);

        /// <summary>apply_status → 0x102(mode=apply)。</summary>
        private void ExecApplyStatus(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new StatusApplyPayload(spec.RefId, spec.DurationTicks < 0 ? -1 : spec.DurationTicks,
                (byte)Math.Max(1, spec.Value.ToIntRounded()), StatusModes.Apply, ctx.Actor);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.StatusApplyRequest, ctx.Target, ctx.Actor, Fp32.FromInt(spec.RefId), h));
        }

        /// <summary>remove_status → 0x102(mode=remove)。</summary>
        private void ExecRemoveStatus(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new StatusApplyPayload(spec.RefId, 0, 0, StatusModes.Remove, ctx.Actor);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.StatusApplyRequest, ctx.Target, ctx.Actor, Fp32.FromInt(spec.RefId), h));
        }

        /// <summary>chance → 无请求:按 Value 概率执行子效果(子效果 Depth+1)。</summary>
        private void ExecChance(ref EffectContext ctx, in EffectSpec spec)
        {
            if (spec.Children == null) return;
            // 概率判定:[0,10000) 均匀抽取,Value clamp [0,1] 由校验器保证
            Fp32 p = Fp32.Clamp(spec.Value, Fp32.Zero, Fp32.One);
            int threshold = (p.Raw * ChanceScale) >> Fp32.FractionBits;
            if (ctx.Rng.NextInt(0, ChanceScale) >= threshold) return;

            ctx.Depth++;
            for (int i = 0; i < spec.Children.Length; i++)
                Execute(ref ctx, in spec.Children[i]);
            ctx.Depth--;
        }

        /// <summary>cooldown_reduce → 0x101(cooldown_mult)。</summary>
        private void ExecCooldownReduce(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.CooldownMult, StatModes.Mult);

        /// <summary>cost_mod → 0x101(cost_mult)。</summary>
        private void ExecCostMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.CostMult, StatModes.Mult);

        /// <summary>control → 0x102(stun/slow/root 状态,RefId = 控制状态句柄)。</summary>
        private void ExecControl(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new StatusApplyPayload(spec.RefId, spec.DurationTicks, 1, StatusModes.Apply, ctx.Actor);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.StatusApplyRequest, ctx.Target, ctx.Actor, Fp32.FromInt(spec.RefId), h));
        }

        /// <summary>displace → 0x120(verb=displace)。</summary>
        private void ExecDisplace(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new SkillEffectPayload(SkillVerbs.Displace, spec.RefId, spec.Value, default);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.SkillEffectRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>summon → 0x120(verb=summon,CombatCore 再经 0x104 SpawnRequest 生成实体)。目标无效也允许(召唤落点非实体)。</summary>
        private void ExecSummon(ref EffectContext ctx, in EffectSpec spec)
        {
            var payload = new SkillEffectPayload(SkillVerbs.Summon, spec.RefId, spec.Value, default);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.SkillEffectRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>revive → 0x120(verb=revive)。目标无效也允许(复活对象可能已死亡)。</summary>
        private void ExecRevive(ref EffectContext ctx, in EffectSpec spec)
        {
            var payload = new SkillEffectPayload(SkillVerbs.Revive, spec.RefId, spec.Value, default);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.SkillEffectRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>drop_mod → 0x101(drop_rate)。</summary>
        private void ExecDropMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.DropRate, StatModes.Add);

        /// <summary>exp_mod → 0x101(exp_rate)。</summary>
        private void ExecExpMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.ExpRate, StatModes.Mult);

        /// <summary>lifesteal → 0x101(lifesteal)。</summary>
        private void ExecLifesteal(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.Lifesteal, StatModes.Add);

        /// <summary>reflect → 0x101(reflect)。</summary>
        private void ExecReflect(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.Reflect, StatModes.Add);

        /// <summary>shield → 0x102(shield 状态,Value = 池量换算层数)。</summary>
        private void ExecShield(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            // 层数 = ceil(Value),每层盾量由状态表 shield_per_stack 决定
            byte stacks = (byte)Math.Max(1, spec.Value.ToIntCeil());
            var payload = new StatusApplyPayload(spec.RefId, spec.DurationTicks, stacks, StatusModes.Apply, ctx.Actor);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.StatusApplyRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>crit_mod → 0x101(crit)。</summary>
        private void ExecCritMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.CritChance, StatModes.Add);

        /// <summary>attack_speed_mod → 0x101(attack_speed)。</summary>
        private void ExecAttackSpeedMod(ref EffectContext ctx, in EffectSpec spec)
            => SendAttr(ref ctx, in spec, (ushort)Components.StatKey.AttackSpeed, StatModes.Mult);

        /// <summary>target_select → 无请求(产出目标列表)。M0 简化:以当前 Target 执行子效果(完整目标选择 M2 随 AICore)。</summary>
        private void ExecTargetSelect(ref EffectContext ctx, in EffectSpec spec)
        {
            if (spec.Children == null) return;
            ctx.Depth++;
            for (int i = 0; i < spec.Children.Length; i++)
                Execute(ref ctx, in spec.Children[i]);
            ctx.Depth--;
        }

        /// <summary>condition_compare → 无请求(比较结果供 branch)。M0 简化:恒真执行子效果(完整条件 DSL M1 随被动铺量)。</summary>
        private void ExecConditionCompare(ref EffectContext ctx, in EffectSpec spec)
        {
            if (spec.Children == null) return;
            ctx.Depth++;
            for (int i = 0; i < spec.Children.Length; i++)
                Execute(ref ctx, in spec.Children[i]);
            ctx.Depth--;
        }

        /// <summary>branch → 无请求(按条件选子效果)。M0 简化:执行第一个子分支(同上,M1 校准)。</summary>
        private void ExecBranch(ref EffectContext ctx, in EffectSpec spec)
        {
            if (spec.Children == null || spec.Children.Length == 0) return;
            ctx.Depth++;
            Execute(ref ctx, in spec.Children[0]);
            ctx.Depth--;
        }

        /// <summary>immunity → 0x102(免疫状态,RefId = 免疫状态句柄)。</summary>
        private void ExecImmunity(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new StatusApplyPayload(spec.RefId, spec.DurationTicks, 1, StatusModes.Apply, ctx.Actor);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.StatusApplyRequest, ctx.Target, ctx.Actor, Fp32.FromInt(spec.RefId), h));
        }

        /// <summary>damage → 0x100(正值伤害,M0 补充原语):被动附伤直伤路径,不走 DamagePipeline
        /// (管线由 CombatCore 在技能/平 A 路径执行,03 §3.5 职责边界);目标无效空操作。</summary>
        private void ExecDamage(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new DamagePayload(spec.DamageType, 0);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.DamageRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }

        /// <summary>
        /// flag_set(静态):RefId = <see cref="SkillFlagBits"/> 位下标。标志位由 EntityCore 在
        /// 静态编译时扫描并写入 <c>EntityState.SkillFlags</c>;执行器本身不需要发请求。
        /// 放在这里注册是为了让 content-validate 能识别该原语。
        /// </summary>
        private void ExecFlagSet(ref EffectContext ctx, in EffectSpec spec)
        {
            _ = ctx;
            _ = spec;
        }

        /// <summary>grant_skill → 0x1E0:授予技能(支线/天赋奖励)。RefId = 技能句柄。</summary>
        private void ExecGrantSkill(ref EffectContext ctx, in EffectSpec spec)
        {
            if (!ctx.Target.IsValid || spec.RefId == 0) return;
            var payload = new SkillGrantPayload(spec.RefId, (byte)SkillSource.Quest);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.SkillGrantRequest, ctx.Target, ctx.Actor, Fp32.Zero, h));
        }

        // ==================== 内部 ====================

        /// <summary>0x101 通用发送。</summary>
        private static void SendAttr(ref EffectContext ctx, in EffectSpec spec, ushort statKey, byte mode)
        {
            if (!ctx.Target.IsValid) return;
            var payload = new AttrChangePayload(statKey, mode, spec.Value, spec.DurationTicks, ctx.SkillRef);
            uint h = ctx.Sink.Alloc(payload);
            ctx.Sink.Send(SimEvent.Directed(EventIds.AttributeChangeRequest, ctx.Target, ctx.Actor, spec.Value, h));
        }
    }
}
