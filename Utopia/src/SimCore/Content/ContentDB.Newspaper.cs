using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private NewspaperDto? _newspaper;

        /// <summary>报纸配置(缺表 = false)。</summary>
        public bool TryGetNewspaper(out NewspaperDto dto)
        {
            if (_newspaper.HasValue)
            {
                dto = _newspaper.Value;
                return true;
            }
            dto = default;
            return false;
        }

        private void LoadNewspaper(Dictionary<string, List<string>> files, List<string> errors)
        {
            _newspaper = null;
            if (!files.TryGetValue("newspaper", out List<string>? list) || list.Count == 0) return;
            string file = list[0];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                JsonElement e = doc.RootElement;
                Fp32 noise = OptFp(e, "forecast_noise", Fp32.FromRatio(1, 4), errors, file);
                var sections = new List<NewspaperSectionDto>();
                if (e.TryGetProperty("sections", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement s in arr.EnumerateArray())
                    {
                        string key = OptString(s, "key");
                        string title = OptString(s, "title");
                        if (key.Length == 0 || title.Length == 0)
                        {
                            errors.Add($"{file}: 报纸版面缺 key/title");
                            continue;
                        }
                        sections.Add(new NewspaperSectionDto(key, title));
                    }
                }
                if (sections.Count != 4) errors.Add($"{file}: 报纸必须 4 版(当前 {sections.Count})");
                _newspaper = new NewspaperDto(sections.ToArray(), noise);
            }
            catch (JsonException ex)
            {
                errors.Add($"JSON 语法错误:{file}:{ex.Message}");
            }
        }
    }
}
