using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.SurvivalCore
{
    public sealed partial class SurvivalCore
    {
        /// <summary>玩家实体(难度衰减只作用于玩家)。</summary>
        private EntityId _player;

        /// <summary>需求衰减倍率(困难档 = 1,原样衰减)。</summary>
        private Fp32 _decayMult = Fp32.One;

        /// <summary>玩家饥饿衰减的定点残差(单位 1/65536 raw):逐 tick 累加,满 1 raw 扣一点。long 防大倍率溢出。</summary>
        private long _hungerCarry;

        /// <summary>玩家口渴衰减的定点残差。</summary>
        private long _thirstCarry;

        /// <summary>玩家饥饿衰减残差(测试/存档往返校验)。</summary>
        public long HungerCarry => _hungerCarry;

        /// <summary>玩家口渴衰减残差(测试/存档往返校验)。</summary>
        public long ThirstCarry => _thirstCarry;

        /// <summary>注入难度规则(SimEngine 开档时调用;只对玩家实体施加衰减倍率)。</summary>
        public void SetDifficulty(in DifficultyRules rules, EntityId player)
        {
            _player = player;
            _decayMult = rules.SurvivalDecayMult;
            _hungerCarry = 0;
            _thirstCarry = 0;
        }

        /// <summary>清零玩家衰减残差(玩家死亡/复活时调用,避免陈旧残差污染下一次衰减)。</summary>
        public void ResetNeedCarries()
        {
            _hungerCarry = 0;
            _thirstCarry = 0;
        }

        /// <summary>
        /// 定点残差累加(难度衰减专用):把 decayRaw × multRaw(64 位积)累加进 carry,
        /// 返回本 tick 应扣减的整数 raw,余数(低 16 位)写回 carry。
        /// carry 用 long 累加,避免大倍率下 int 溢出后 mask 得到错误余数(回归测试见 DifficultyRulesTests)。
        /// </summary>
        public static int AccumulateDecay(ref long carry, int decayRaw, int multRaw)
        {
            carry += (long)decayRaw * multRaw;
            int whole = (int)(carry >> Fp32.FractionBits);
            carry &= Fp32.OneRaw - 1;
            return whole;
        }

        /// <summary>
        /// 饥饿/口渴衰减:玩家按难度倍率,NPC/宠物恒原样;倍率 1 时逐位不变。
        /// 衰减量本身仅 1 raw/tick,若直接 `1 × 0.7` 会被逐 tick 舍入回 1 raw 而丢失难度差异,
        /// 故玩家路径用定点残差累加,精确施加分数倍率。
        /// </summary>
        private void ApplyNeedDecay(EntityId id, ref CompNeeds needs)
        {
            // D.2:免疫按 1 - clamp(stat,0,1) 线性减免(0 = 无,1 = 完全免疫)。
            Fp32 hungerFactor = Fp32.One - Immunity(id, StatKey.HungerImmunity);
            Fp32 thirstFactor = Fp32.One - Immunity(id, StatKey.ThirstImmunity);
            if (hungerFactor.Raw <= 0 && thirstFactor.Raw <= 0) return;

            Fp32 hungerDecay = HungerDecayPerTick * hungerFactor;
            Fp32 thirstDecay = ThirstDecayPerTick * thirstFactor;
            if (id == _player && _decayMult.Raw != Fp32.OneRaw)
            {
                int hungerWhole = AccumulateDecay(ref _hungerCarry, hungerDecay.Raw, _decayMult.Raw);
                int thirstWhole = AccumulateDecay(ref _thirstCarry, thirstDecay.Raw, _decayMult.Raw);
                needs.Hunger = Fp32.Max(needs.Hunger - Fp32.FromRaw(hungerWhole), Fp32.Zero);
                needs.Thirst = Fp32.Max(needs.Thirst - Fp32.FromRaw(thirstWhole), Fp32.Zero);
            }
            else
            {
                needs.Hunger = Fp32.Max(needs.Hunger - hungerDecay, Fp32.Zero);
                needs.Thirst = Fp32.Max(needs.Thirst - thirstDecay, Fp32.Zero);
            }
        }
    }
}
