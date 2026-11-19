using SimCore.Infra;

namespace SimCore.Content
{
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
