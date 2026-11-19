using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>
    /// EffectPrimitives 全原语覆盖(03 §3.7):25 个原语各发一条定向请求;
    /// 组合原语递归/深度守卫/无效目标空操作。
    /// </summary>
    public class EffectPrimitivesTests
    {
        private sealed class CountingSink : IRequestSink
        {
            public readonly TickArena Arena = new TickArena();
            public readonly List<SimEvent> Events = new List<SimEvent>();

            public uint Alloc<T>(in T payload) where T : unmanaged => Arena.Alloc(payload);

            public void Send(in SimEvent ev) => Events.Add(ev);
        }

        private static EffectSpec Spec(EffectPrimitive primitive, Fp32 value = default, ushort refId = 0,
            ushort statKey = 0, int duration = 0, EffectSpec[]? children = null)
            => new EffectSpec(primitive, value, refId, statKey, duration, DamageType.Physical, children);

        private static (EffectRegistry, CountingSink, RngStream) NewRegistry()
        {
            var sink = new CountingSink();
            // 构造器不读取 content(仅启动期校验辅助),null 可安全通过。
            var registry = new EffectRegistry(null!);
            return (registry, sink, RngStream.Create(1234));
        }

        private static int Run(EffectRegistry registry, CountingSink sink, ref RngStream rng,
            EffectSpec spec, EntityId target, int depth = 0)
        {
            var ctx = new EffectContext
            {
                Actor = EntityId.FromParts(1, 1),
                Target = target,
                Value = Fp32.FromInt(5),
                Rng = ref rng,
                Depth = depth,
                Sink = sink,
            };
            int before = sink.Events.Count;
            registry.Execute(ref ctx, in spec);
            return sink.Events.Count - before;
        }

        [Fact]
        public void PrimitiveNames_AllRegistered()
        {
            (EffectRegistry registry, _, _) = NewRegistry();
            Assert.Equal(27, EffectRegistry.PrimitiveNames.Length);
            foreach (string name in EffectRegistry.PrimitiveNames)
                Assert.True(registry.TryGet(name, out _), name);
            Assert.False(registry.TryGet("not_a_primitive", out _));
        }

        [Fact]
        public void AllPrimitives_EmitDirectedRequest()
        {
            (EffectRegistry registry, CountingSink sink, RngStream rng) = NewRegistry();
            var target = EntityId.FromParts(7, 1);
            var child = Spec(EffectPrimitive.StatAdd, Fp32.One, statKey: 9);

            var expected = new (EffectPrimitive Primitive, ushort EventType)[]
            {
                (EffectPrimitive.StatAdd, EventIds.AttributeChangeRequest),
                (EffectPrimitive.StatMult, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Heal, EventIds.DamageRequest),
                (EffectPrimitive.DamageMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.ApplyStatus, EventIds.StatusApplyRequest),
                (EffectPrimitive.RemoveStatus, EventIds.StatusApplyRequest),
                (EffectPrimitive.CooldownReduce, EventIds.AttributeChangeRequest),
                (EffectPrimitive.CostMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Control, EventIds.StatusApplyRequest),
                (EffectPrimitive.Displace, EventIds.SkillEffectRequest),
                (EffectPrimitive.Summon, EventIds.SkillEffectRequest),
                (EffectPrimitive.Revive, EventIds.SkillEffectRequest),
                (EffectPrimitive.DropMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.ExpMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Lifesteal, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Reflect, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Shield, EventIds.StatusApplyRequest),
                (EffectPrimitive.CritMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.AttackSpeedMod, EventIds.AttributeChangeRequest),
                (EffectPrimitive.Immunity, EventIds.StatusApplyRequest),
                (EffectPrimitive.Damage, EventIds.DamageRequest),
            };

            foreach ((EffectPrimitive primitive, ushort eventType) in expected)
            {
                sink.Events.Clear();
                int n = Run(registry, sink, ref rng, Spec(primitive, Fp32.One, refId: 2, statKey: 9, duration: 30), target);
                Assert.Equal(1, n);
                Assert.Equal(eventType, sink.Events[0].Type);
                Assert.Equal(target, sink.Events[0].Target);
            }

            // 组合原语:chance(必中)/target_select/condition_compare/branch
            foreach (EffectPrimitive combinator in new[]
                     { EffectPrimitive.Chance, EffectPrimitive.TargetSelect, EffectPrimitive.ConditionCompare, EffectPrimitive.Branch })
            {
                sink.Events.Clear();
                int n = Run(registry, sink, ref rng, Spec(combinator, Fp32.One, children: new[] { child }), target);
                Assert.Equal(1, n);
            }

            // chance(必不中)
            sink.Events.Clear();
            Assert.Equal(0, Run(registry, sink, ref rng, Spec(EffectPrimitive.Chance, Fp32.Zero, children: new[] { child }), target));
            // 组合原语无子效果
            foreach (EffectPrimitive combinator in new[]
                     { EffectPrimitive.Chance, EffectPrimitive.TargetSelect, EffectPrimitive.ConditionCompare, EffectPrimitive.Branch })
                Assert.Equal(0, Run(registry, sink, ref rng, Spec(combinator, Fp32.One), target));
        }

        [Fact]
        public void InvalidTarget_NoOpExceptSummonRevive()
        {
            (EffectRegistry registry, CountingSink sink, RngStream rng) = NewRegistry();
            EntityId invalid = default;
            foreach (EffectPrimitive primitive in Enum.GetValues<EffectPrimitive>())
            {
                if (primitive is EffectPrimitive.Summon or EffectPrimitive.Revive or EffectPrimitive.Chance
                    or EffectPrimitive.TargetSelect or EffectPrimitive.ConditionCompare or EffectPrimitive.Branch)
                    continue;
                Assert.Equal(0, Run(registry, sink, ref rng, Spec(primitive, Fp32.One, refId: 1, statKey: 9), invalid));
            }
            Assert.Equal(1, Run(registry, sink, ref rng, Spec(EffectPrimitive.Summon, Fp32.One, refId: 1), invalid));
            Assert.Equal(1, Run(registry, sink, ref rng, Spec(EffectPrimitive.Revive, Fp32.One, refId: 1), invalid));
        }

        [Fact]
        public void DepthGuard_DropsFourthLayer()
        {
            (EffectRegistry registry, CountingSink sink, RngStream rng) = NewRegistry();
            var target = EntityId.FromParts(7, 1);
            int n = Run(registry, sink, ref rng, Spec(EffectPrimitive.StatAdd, Fp32.One, statKey: 9), target, depth: 3);
            Assert.Equal(0, n);
            Assert.Equal(1, registry.DroppedByDepth);
        }
    }
}
