using SimCore.Infra;

namespace SimCore.World
{
    public sealed partial class SimEngine
    {
        /// <summary>当前难度是否允许睡觉跳夜(噩梦 = false)。</summary>
        public bool SleepAllowed => _difficulty.SleepAllowed;

        /// <summary>
        /// 睡觉到次日黎明:按正常 Tick 推进到下一个 TicksPerDay 边界。
        /// 不做瞬时跳 tick,保证作物/需求/天气/机器等按正常规则结算。
        /// </summary>
        public bool TrySleepUntilDawn()
        {
            if (!Player.IsValid) return false;
            if (!_difficulty.SleepAllowed) return false;

            ulong target = ((_tick / (ulong)SimClock.TicksPerDay) + 1) * (ulong)SimClock.TicksPerDay;
            int guard = 0;
            while (_tick < target && guard++ < SimClock.TicksPerDay)
                Tick();
            return _tick >= target;
        }
    }
}
