using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private readonly Dictionary<byte, NpcInfoDto> _npcInfo = new Dictionary<byte, NpcInfoDto>();

        /// <summary>显式派令调度参数(data/npc_info/ai_schedule.json;缺表 = 默认)。</summary>
        private AiScheduleDto _aiSchedule = AiScheduleDto.Default;

        /// <summary>B2b-1c 显式派令调度参数(缺表/缺字段 = <see cref="AiScheduleDto.Default"/>)。</summary>
        public AiScheduleDto AiSchedule => _aiSchedule;

        /// <summary>按 NPC 角色取情报池(0 = 未配置)。</summary>
        public bool TryGetNpcInfo(byte role, out NpcInfoDto dto)
            => _npcInfo.TryGetValue(role, out dto);

        private void LoadNpcInfo(Dictionary<string, List<string>> files, List<string> errors)
        {
            _npcInfo.Clear();
            _aiSchedule = AiScheduleDto.Default;
            if (!files.TryGetValue("npc_info", out List<string>? list) || list.Count == 0) return;
            // 同目录多文件:B2b-1c 的 ai_schedule.json 与 roles.json 共用 npc_info 表组,
            // 按文件名分流,不新建加载器。其余文件保持旧行为(按 roles 表解析)。
            for (int i = 0; i < list.Count; i++)
            {
                string file = list[i];
                if (Path.GetFileName(file) == "ai_schedule.json")
                {
                    _aiSchedule = ParseAiSchedule(file);
                    continue;
                }
                LoadNpcRoles(file, errors);
            }
        }

        private void LoadNpcRoles(string file, List<string> errors)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (!doc.RootElement.TryGetProperty("roles", out JsonElement arr)
                    || arr.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{file}: 缺少 roles 数组");
                    return;
                }
                foreach (JsonElement e in arr.EnumerateArray())
                {
                    int role = OptInt(e, "role", 0);
                    if (role < 1 || role > 3) { errors.Add($"{file}: role 越界 {role}"); continue; }
                    string[] truths = ReadLines(e, "truths");
                    string[] lies = ReadLines(e, "lies");
                    Fp32 lie = OptFp(e, "lie_chance", Fp32.FromRatio(1, 10), errors, file);
                    if (truths.Length == 0) errors.Add($"{file}: role {role} truths 为空");
                    if (lie.Raw < 0 || lie.Raw > Fp32.OneRaw) errors.Add($"{file}: role {role} lie_chance 越界");
                    _npcInfo[(byte)role] = new NpcInfoDto((byte)role, truths, lies, lie);
                }
            }
            catch (JsonException ex)
            {
                errors.Add($"JSON 语法错误:{file}:{ex.Message}");
            }
        }

        /// <summary>
        /// 解析 ai_schedule.json。缺失/语法错误/字段缺失一律回落默认值,不拒绝启动
        /// (与「可选调参表」口径一致;范围由 <see cref="AiScheduleDto"/> 构造期夹取)。
        /// </summary>
        private static AiScheduleDto ParseAiSchedule(string file)
        {
            AiScheduleDto d = AiScheduleDto.Default;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                JsonElement e = doc.RootElement;
                return new AiScheduleDto(
                    OptInt(e, "explicitYieldPeriod", d.ExplicitYieldPeriod),
                    OptInt(e, "maxExplicitAttempts", d.MaxExplicitAttempts),
                    OptInt(e, "explicitTaskBudgetTicks", d.ExplicitTaskBudgetTicks),
                    OptInt(e, "starvationThreshold", d.StarvationThreshold),
                    OptInt(e, "safePointBlockLimit", d.SafePointBlockLimit));
            }
            catch (JsonException ex)
            {
                SimLog.Warn($"{file}: 解析失败,使用默认调度参数: {ex.Message}");
                return AiScheduleDto.Default;
            }
        }

        private static string[] ReadLines(JsonElement e, string key)
        {
            if (!e.TryGetProperty(key, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return Array.Empty<string>();
            var list = new List<string>();
            foreach (JsonElement line in arr.EnumerateArray())
                if (line.ValueKind == JsonValueKind.String) list.Add(line.GetString()!);
            return list.ToArray();
        }
    }
}
