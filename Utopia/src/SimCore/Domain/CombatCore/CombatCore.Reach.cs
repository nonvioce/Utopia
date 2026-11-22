using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.CombatCore
{
    /// <summary>
    /// B5-e 长肢体:平 A 射程 = max(近战基线, 武器 attack_range) + 变异 reach_bonus。
    /// 自动平 A(TickBasicAttacks)与单击(BasicAttackNow)共用本入口,射程只有一份。
    /// </summary>
    public sealed partial class CombatCore
    {
        /// <summary>平 A 射程(整数格,Chebyshev):基础 1 格,武器更大者生效,再叠加变异加成。</summary>
        public int BasicAttackRange(EntityId attacker)
        {
            int range = 1;
            if (_itemQuery != null && _content.TryGetItem(_itemQuery.GetEquipped(attacker, 1), out ItemDto weapon)
                && weapon.AttackRange > range)
            {
                range = weapon.AttackRange;
            }
            return range + _entities.MutationReachBonus(attacker);
        }
    }
}
