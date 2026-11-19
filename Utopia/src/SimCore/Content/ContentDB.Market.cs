using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private MarketTermDto[] _marketTerms = Array.Empty<MarketTermDto>();

        /// <summary>按节气取需求倍率;缺表 = 1.0。</summary>
        public bool TryGetMarketTerm(byte term, out MarketTermDto dto)
        {
            if (term >= _marketTerms.Length)
            {
                dto = default;
                return false;
            }
            dto = _marketTerms[term];
            return true;
        }

        private void LoadMarket(Dictionary<string, List<string>> files, List<string> errors)
        {
            _marketTerms = Array.Empty<MarketTermDto>();
            if (!files.TryGetValue("market", out List<string>? list) || list.Count == 0) return;
            string file = list[0];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (!doc.RootElement.TryGetProperty("terms", out JsonElement arr)
                    || arr.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{file}: 缺少 terms 数组");
                    return;
                }
                // 运行期按 term 直接下标取:必须按 term 落位,不能依赖文件行序。
                var result = new MarketTermDto[24];
                var seen = new bool[24];
                int count = 0;
                foreach (JsonElement e in arr.EnumerateArray())
                {
                    int term = OptInt(e, "term", count);
                    Fp32 mult = OptFp(e, "demand_mult", Fp32.One, errors, file);
                    if (term < 0 || term > 23) { errors.Add($"{file}: term 越界 {term}"); continue; }
                    if (seen[term]) { errors.Add($"{file}: term 重复 {term}"); continue; }
                    if (mult.Raw <= 0) errors.Add($"{file}: term {term} demand_mult 必须 > 0");
                    seen[term] = true;
                    result[term] = new MarketTermDto((byte)term, mult);
                    count++;
                }
                if (count != 24) errors.Add($"{file}: 行情节气数 {count} != 24");
                _marketTerms = result;
            }
            catch (JsonException ex)
            {
                errors.Add($"JSON 语法错误:{file}:{ex.Message}");
            }
        }
    }
}
