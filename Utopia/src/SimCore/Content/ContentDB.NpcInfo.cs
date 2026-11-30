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
            // 同目录多文件:B2b-1c 的 ai_schedule.json 与 roles.json 共用 npc_info 表组。
            // 按文件名白名单解析,其余文件(说明/扩展/临时文件)一律跳过——不因目录里
            // 多了一个无关 json 就记 hard error 拒绝启动。
            for (int i = 0; i < list.Count; i++)
            {
                string file = list[i];
                string name = Path.GetFileName(file);
                if (name == "ai_schedule.json")
                {
                    _aiSchedule = ParseAiSchedule(file);
                    continue;
                }
                if (name == "roles.json") { LoadNpcRoles(file, errors); continue; }
                // 白名单之外:保持「不拒绝启动」契约,但必须留可追踪诊断——
                // 文件名写错(role.json / Roles.json)会让整张表静默丢失,
                // 上层 QueriesM3 只会拿到 "{}",Validator 也不查 npc_info。
                SimLog.Warn($"{file}: npc_info 目录内未识别的文件,已跳过(只解析 ai_schedule.json / roles.json)");
            }
        }

        private void LoadNpcRoles(string file, List<string> errors)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{file}: 根节点必须是对象");
                    return;
                }
                if (!doc.RootElement.TryGetProperty("roles", out JsonElement arr)
                    || arr.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{file}: 缺少 roles 数组");
                    return;
                }
                foreach (JsonElement e in arr.EnumerateArray())
                {
                    // 元素必须是对象:数组/字符串等非对象元素上 TryGetProperty 抛的是
                    // InvalidOperationException(不是 JsonException),会逃出 catch 打崩启动。
                    if (e.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{file}: roles 元素必须是对象(实际 {e.ValueKind})");
                        continue;
                    }
                    int role = OptInt(e, "role", 0);
                    if (role < 1 || role > 3) { errors.Add($"{file}: role 越界 {role}"); continue; }
                    string[] truths = ReadLines(e, "truths");
                    string[] lies = ReadLines(e, "lies");
                    // OptFp 的字符串("abc")与超量程数值路径会抛 SimException(不是
                    // JsonException),逃出本方法的 catch 会让 ContentDB.Load 直接抛错,
                    // 违背「记入 Errors、不拒绝启动」口径:记错并回落到默认 1/10。
                    Fp32 lie = Fp32.FromRatio(1, 10);
                    try
                    {
                        lie = OptFp(e, "lie_chance", lie, errors, file);
                    }
                    catch (SimException ex)
                    {
                        errors.Add($"{file}: role {role} lie_chance 非法({ex.Message})");
                    }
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
                // 根不是对象时 TryGetProperty 会抛 InvalidOperationException(不是 JsonException),
                // 逃出 catch 会让 SimEngine.Create 直接抛错——违背「回落默认、不拒绝启动」契约。
                if (e.ValueKind != JsonValueKind.Object)
                {
                    SimLog.Warn($"{file}: 根节点不是对象,使用默认调度参数");
                    return AiScheduleDto.Default;
                }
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
