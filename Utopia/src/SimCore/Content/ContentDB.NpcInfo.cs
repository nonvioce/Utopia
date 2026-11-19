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

        /// <summary>按 NPC 角色取情报池(0 = 未配置)。</summary>
        public bool TryGetNpcInfo(byte role, out NpcInfoDto dto)
            => _npcInfo.TryGetValue(role, out dto);

        private void LoadNpcInfo(Dictionary<string, List<string>> files, List<string> errors)
        {
            _npcInfo.Clear();
            if (!files.TryGetValue("npc_info", out List<string>? list) || list.Count == 0) return;
            string file = list[0];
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
