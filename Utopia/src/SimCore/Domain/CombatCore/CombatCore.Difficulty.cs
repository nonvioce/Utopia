using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.CombatCore
{
    public sealed partial class CombatCore
    {
        /// <summary>玩家实体(受伤倍率只作用于玩家)。</summary>
        private EntityId _player;

        /// <summary>玩家受伤倍率(困难档 = 1,原样)。</summary>
        private Fp32 _takenMult = Fp32.One;

        /// <summary>注入难度规则(SimEngine 开档时调用;仅目标为玩家时施加受伤倍率)。</summary>
        public void SetDifficulty(in DifficultyRules rules, EntityId player)
        {
            _player = player;
            _takenMult = rules.PlayerDamageTakenMult;
        }
    }
}
