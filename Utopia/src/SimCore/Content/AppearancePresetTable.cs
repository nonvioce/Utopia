using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>
    /// 外观预设表(data/appearance/presets.json):纯表现层配色。
    /// SimCore 只读取条目数与顺序(预设轮换边界/读档校验),颜色与显示名由表现层
    /// AppearanceTint.gd 直接读同一文件,避免在模拟层复制颜色数据。
    /// </summary>
    public sealed class AppearancePresetTable
    {
        /// <summary>预设条目数(≥1;句柄 0 起,0 = 默认不换色)。</summary>
        public int Count { get; }

        private AppearancePresetTable(int count) => Count = count;

        /// <summary>加载并校验;缺失/语法错/字段非法 = 抛 <see cref="SimException"/>(拒绝启动)。</summary>
        public static AppearancePresetTable Load(string dataDir)
        {
            string path = Path.Combine(dataDir, "appearance", "presets.json");
            if (!File.Exists(path))
                throw new SimException($"外观预设表缺失:{path}");

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(File.ReadAllBytes(path));
            }
            catch (JsonException ex)
            {
                throw new SimException($"外观预设表 JSON 语法错误:{path}:{ex.Message}");
            }
            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object
                    || !doc.RootElement.TryGetProperty("presets", out JsonElement presets)
                    || presets.ValueKind != JsonValueKind.Array)
                    throw new SimException($"{path}:根对象需包含 presets 数组");

                var ids = new HashSet<string>(StringComparer.Ordinal);
                int count = 0;
                foreach (JsonElement row in presets.EnumerateArray())
                {
                    string id = ReadId(row, path);
                    if (!ids.Add(id))
                        throw new SimException($"{path}:预设 id 重复:{id}");
                    ValidatePart(row, "hair", id, path);
                    ValidatePart(row, "skin", id, path);
                    ValidatePart(row, "cloth", id, path);
                    count++;
                }
                if (count == 0)
                    throw new SimException($"{path}:presets 不能为空");
                return new AppearancePresetTable(count);
            }
        }

        private static string ReadId(JsonElement row, string path)
        {
            if (row.ValueKind != JsonValueKind.Object
                || !row.TryGetProperty("id", out JsonElement idEl)
                || idEl.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(idEl.GetString()))
                throw new SimException($"{path}:预设条目缺 id");
            return idEl.GetString()!;
        }

        private static void ValidatePart(JsonElement row, string part, string id, string path)
        {
            if (!row.TryGetProperty(part, out JsonElement rgb)
                || rgb.ValueKind != JsonValueKind.Array || rgb.GetArrayLength() != 3)
                throw new SimException($"{path}:预设 {id} 的 {part} 必须是长度 3 的数组");
            foreach (JsonElement ch in rgb.EnumerateArray())
            {
                if (ch.ValueKind != JsonValueKind.Number
                    || !ch.TryGetInt32(out int value) || value < 0 || value > 255)
                    throw new SimException($"{path}:预设 {id} 的 {part} 通道必须是 0–255 整数");
            }
        }
    }
}
