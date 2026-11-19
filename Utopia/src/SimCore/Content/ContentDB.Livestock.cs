using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private readonly Dictionary<ushort, LivestockDto> _livestockByRace = new Dictionary<ushort, LivestockDto>();

        /// <summary>按种族句柄取家畜配置;未配置 = false(旧数据按普通繁殖处理)。</summary>
        public bool TryGetLivestock(ushort raceRef, out LivestockDto dto)
            => _livestockByRace.TryGetValue(raceRef, out dto);

        private void LoadLivestock(Dictionary<string, List<string>> files, List<string> errors)
        {
            _livestockByRace.Clear();
            if (!files.TryGetValue("livestock", out List<string>? list)) return;
            foreach (string file in list)
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                    JsonElement e = doc.RootElement;
                    if (!TryString(e, "id", out string id, errors, file)) continue;
                    if (!TryString(e, "race", out string raceId, errors, file)) continue;
                    ushort raceRef = RaceIdOf(raceId);
                    if (raceRef == 0) { errors.Add($"{file}: 家畜 {id} 引用未知种族 {raceId}"); continue; }

                    int maturityDays = ReqInt(e, "maturity_days", errors, file);
                    Fp32 adultPrice = OptFp(e, "adult_price", Fp32.Zero, errors, file);
                    Fp32 accelerate = OptFp(e, "accelerate_rate", Fp32.Zero, errors, file);
                    if (maturityDays < 1) errors.Add($"{file}: 家畜 {id} maturity_days 必须 >= 1");

                    var terms = new List<byte>();
                    if (e.TryGetProperty("breeding_terms", out JsonElement termArr) && termArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement t in termArr.EnumerateArray())
                        {
                            if (!t.TryGetInt32(out int term))
                            {
                                errors.Add($"{file}: 家畜 {id} breeding_terms 元素不是整数");
                                continue;
                            }
                            if (term < 0 || term > 23) errors.Add($"{file}: 家畜 {id} breeding_terms 越界 {term}");
                            else terms.Add((byte)term);
                        }
                    }

                    var products = new List<LivestockProductSpec>();
                    if (e.TryGetProperty("products", out JsonElement prodArr) && prodArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement p in prodArr.EnumerateArray())
                        {
                            string itemId = OptString(p, "item");
                            ushort itemRef = ItemIdOf(itemId);
                            if (itemRef == 0) { errors.Add($"{file}: 家畜 {id} 产物引用未知物品 {itemId}"); continue; }
                            products.Add(new LivestockProductSpec(itemRef, Math.Max(1, OptInt(p, "interval_days", 1))));
                        }
                    }

                    _livestockByRace[raceRef] = new LivestockDto(raceRef, maturityDays, terms.ToArray(),
                        products.ToArray(), adultPrice, accelerate);
                }
                catch (JsonException ex)
                {
                    errors.Add($"JSON 语法错误:{file}:{ex.Message}");
                }
            }
        }
    }
}
