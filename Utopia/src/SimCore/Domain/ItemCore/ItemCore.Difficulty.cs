using System;
namespace SimCore.Domain.ItemCore
{
    public sealed partial class ItemCore
    {
        /// <summary>死亡是否保留背包(难度规则;true = 不掉背包)。</summary>
        private bool _deathKeepsItems;
        private int _goldLossPct;

        /// <summary>设置死亡保留背包规则(SimEngine.ApplyDifficulty 注入)。</summary>
        public void SetDeathKeepsItems(bool keep) => _deathKeepsItems = keep;

        /// <summary>死亡永久丢失金币百分比(噩梦 30;0 = 不掉)。</summary>
        public void SetGoldLoss(int pct) => _goldLossPct = Math.Clamp(pct, 0, 100);
    }
}
