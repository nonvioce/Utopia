using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>
    /// NPC 显式派令调度参数(data/npc_info/ai_schedule.json;B2b-1c)。
    /// 字段与 JSON 同名;范围夹取在构造期完成,缺字段/坏值由加载器回落默认。
    /// </summary>
    public readonly struct AiScheduleDto
    {
        /// <summary>默认让位周期(每 N 个决策让位 farm 一次)。</summary>
        public const int DefaultExplicitYieldPeriod = 5;
        /// <summary>默认连续失败尝试上限。</summary>
        public const int DefaultMaxExplicitAttempts = 8;
        /// <summary>默认无进展超时(tick,≈20s @30Hz)。</summary>
        public const int DefaultExplicitTaskBudgetTicks = 600;
        /// <summary>默认 R3 显式补偿阈值。</summary>
        public const int DefaultStarvationThreshold = 5;
        /// <summary>默认 R4 非安全点抢占被拒上限。</summary>
        public const int DefaultSafePointBlockLimit = 5;

        public readonly int ExplicitYieldPeriod;
        public readonly int MaxExplicitAttempts;
        public readonly int ExplicitTaskBudgetTicks;
        public readonly int StarvationThreshold;
        public readonly int SafePointBlockLimit;

        public AiScheduleDto(int explicitYieldPeriod, int maxExplicitAttempts,
            int explicitTaskBudgetTicks, int starvationThreshold, int safePointBlockLimit)
        {
            ExplicitYieldPeriod = Math.Clamp(explicitYieldPeriod, 1, 20);
            MaxExplicitAttempts = Math.Clamp(maxExplicitAttempts, 1, 32);
            ExplicitTaskBudgetTicks = Math.Clamp(explicitTaskBudgetTicks, 30, 3600);
            StarvationThreshold = Math.Clamp(starvationThreshold, 1, 20);
            SafePointBlockLimit = Math.Clamp(safePointBlockLimit, 1, 20);
        }

        /// <summary>缺表/缺字段时的默认值。</summary>
        public static AiScheduleDto Default => new AiScheduleDto(
            DefaultExplicitYieldPeriod, DefaultMaxExplicitAttempts,
            DefaultExplicitTaskBudgetTicks, DefaultStarvationThreshold,
            DefaultSafePointBlockLimit);
    }

    /// <summary>NPC 身份情报(data/npc_info/roles.json)。</summary>
    public readonly struct NpcInfoDto
    {
        public readonly byte Role;
        public readonly string[] Truths;
        public readonly string[] Lies;
        public readonly Fp32 LieChance;

        public NpcInfoDto(byte role, string[] truths, string[] lies, Fp32 lieChance)
        {
            Role = role;
            Truths = truths;
            Lies = lies;
            LieChance = lieChance;
        }
    }

    /// <summary>NPC 情报纯函数:按说谎率从真话/假话池取一条。</summary>
    public static class NpcInfoService
    {
        public static string GetLine(in NpcInfoDto dto, ref RngStream rng)
        {
            int liePct = (dto.LieChance * Fp32.FromInt(100)).ToIntRounded();
            bool lie = liePct > 0 && rng.NextChance(liePct, 100);
            string[] pool = lie && dto.Lies.Length > 0 ? dto.Lies : dto.Truths;
            if (pool.Length == 0) return "";
            return pool[rng.NextInt(0, pool.Length)];
        }
    }
}
