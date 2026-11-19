using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    public sealed partial class EntityCore
    {
        /// <summary>难度规则(困难档 = 全乘率 1,原样)。</summary>
        private DifficultyRules _difficulty = DifficultyRules.Hard;

        /// <summary>注入难度规则(SimEngine 开档时调用;仅野生怪受属性缩放)。</summary>
        public void SetDifficulty(in DifficultyRules rules) => _difficulty = rules;

        /// <summary>野生怪派生属性缩放(仅 IsWild 生成;倍率 1 时逐位原样)。</summary>
        private void ApplyWildStatScaling(EntityState state, bool isWild)
        {
            if (!isWild || _difficulty.MonsterStatMult.Raw == Fp32.OneRaw) return;
            state.Base[(int)StatKey.MaxHp] = _difficulty.ScaleMonsterStat(Fp32.FromRaw(state.Base[(int)StatKey.MaxHp])).Raw;
            state.Base[(int)StatKey.Attack] = _difficulty.ScaleMonsterStat(Fp32.FromRaw(state.Base[(int)StatKey.Attack])).Raw;
            state.Base[(int)StatKey.Armor] = _difficulty.ScaleMonsterStat(Fp32.FromRaw(state.Base[(int)StatKey.Armor])).Raw;
            state.Base[(int)StatKey.Resist] = _difficulty.ScaleMonsterStat(Fp32.FromRaw(state.Base[(int)StatKey.Resist])).Raw;
        }

        /// <summary>
        /// 玩家掉落/经验加成(难度规则;仅玩家,非野生)。两者都无操作(困难档)则不改不重编译。
        /// SimEngine 在玩家生成后调用(掉落加成加到 DropRate,经验倍率乘到 ExpRate)。
        /// </summary>
        public void ApplyPlayerDifficulty(EntityId player, in DifficultyRules rules)
        {
            if (!_states.TryGetValue(player, out EntityState? state)) return;
            bool changed = false;
            if (rules.LootBonus.Raw != 0)
            {
                state.Base[(int)StatKey.DropRate] = CheckedAdd(
                    state.Base[(int)StatKey.DropRate], rules.LootBonus.Raw, (ushort)StatKey.DropRate);
                changed = true;
            }
            if (rules.ExpRateMult.Raw != Fp32.OneRaw)
            {
                state.Base[(int)StatKey.ExpRate] =
                    (Fp32.FromRaw(state.Base[(int)StatKey.ExpRate]) * rules.ExpRateMult).Raw;
                changed = true;
            }
            if (!changed) return;
            Recompile(player);
        }
    }
}
