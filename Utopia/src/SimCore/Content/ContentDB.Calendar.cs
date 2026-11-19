using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private SolarTermDto[] _solarTerms = Array.Empty<SolarTermDto>();

        /// <summary>24 节气行数(0 = 缺表)。</summary>
        public int SolarTermCount => _solarTerms.Length;

        /// <summary>按 0 起序号取节气。</summary>
        public bool TryGetSolarTerm(byte index, out SolarTermDto dto)
        {
            if (index >= _solarTerms.Length)
            {
                dto = default;
                return false;
            }
            dto = _solarTerms[index];
            return true;
        }

        /// <summary>第几天所属节气(0..23)。</summary>
        public byte TermOfDay(int dayOfYear) => CalendarTerms.TermOfDay(dayOfYear);

        /// <summary>第几天所属季节分组(0..3)。</summary>
        public byte SeasonOfDay(int dayOfYear) => CalendarTerms.SeasonOfDay(dayOfYear);

        private static SolarTermDto[] LoadSolarTerms(Dictionary<string, List<string>> files, List<string> errors)
        {
            if (!files.TryGetValue("calendar", out List<string>? list) || list.Count == 0)
                return Array.Empty<SolarTermDto>();
            if (list.Count > 1)
                errors.Add("calendar 表只允许一个 solar_terms.json");

            string file = list[0];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (!doc.RootElement.TryGetProperty("terms", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{file}: 缺少 terms 数组");
                    return Array.Empty<SolarTermDto>();
                }

                var result = new List<SolarTermDto>();
                int index = 0;
                foreach (JsonElement e in arr.EnumerateArray())
                {
                    if (!TryString(e, "id", out string id, errors, file)) continue;
                    if (!e.TryGetProperty("name_key", out JsonElement nk) || nk.ValueKind != JsonValueKind.String)
                    {
                        errors.Add($"{file}: {id} 缺少 name_key");
                        continue;
                    }
                    int start = ReqInt(e, "start_day", errors, file);
                    int days = ReqInt(e, "days", errors, file);
                    int season = ReqInt(e, "season", errors, file);
                    Fp32 temp = OptFp(e, "temp_base", Fp32.Zero, errors, file);
                    Fp32 hum = OptFp(e, "hum_base", Fp32.Zero, errors, file);
                    int rainPct = TermPct(e, "rain_pct", id, errors, file);
                    int snowPct = TermPct(e, "snow_pct", id, errors, file);
                    int stormPct = TermPct(e, "storm_pct", id, errors, file);
                    if (days < 1 || days > 16) errors.Add($"{file}: {id} days 必须在 1..16");
                    if (season < 0 || season > 3) errors.Add($"{file}: {id} season 必须在 0..3");
                    result.Add(new SolarTermDto((byte)index, id, nk.GetString()!, start, (byte)days,
                        (byte)season, temp, hum, rainPct, snowPct, stormPct));
                    index++;
                }

                if (result.Count != CalendarTerms.Count)
                    errors.Add($"{file}: 节气数 {result.Count} != {CalendarTerms.Count}");
                if (result.Count > 0 && result[0].StartDay != 0)
                    errors.Add($"{file}: 第一个节气必须从第 0 天开始");

                int total = 0;
                for (int i = 0; i < result.Count; i++)
                {
                    if (result[i].StartDay != total)
                        errors.Add($"{file}: 节气 {result[i].Id} 起始日 {result[i].StartDay} != 累计 {total}");
                    total += result[i].Days;
                }
                if (total != SimClock.YearDays)
                    errors.Add($"{file}: 节气总天数 {total} != {SimClock.YearDays}");

                return result.ToArray();
            }
            catch (JsonException ex)
            {
                errors.Add($"JSON 语法错误:{file}:{ex.Message}");
                return Array.Empty<SolarTermDto>();
            }
        }

        /// <summary>节气天气倍率(百分比):缺省 100;存在但非整数或越界时记错并回退 100。</summary>
        private static int TermPct(JsonElement e, string prop, string id, List<string> errors, string file)
        {
            if (!e.TryGetProperty(prop, out JsonElement el))
                return 100;
            if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out int v))
            {
                errors.Add($"{file}: {id} {prop} 必须是整数百分比");
                return 100;
            }
            if (v < 25 || v > 200)
            {
                errors.Add($"{file}: {id} {prop} {v} 越界(25..200)");
                return Math.Clamp(v, 25, 200);
            }
            return v;
        }
    }
}
