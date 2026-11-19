using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using DataEditor.Core.Data;

namespace DataEditor.Core.Localization
{
    /// <summary>assets/lang/*.json 的 ID → 中文索引；缺失时为空。</summary>
    public sealed class LocalizationIndex
    {
        private readonly Dictionary<string, string> _texts =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count => _texts.Count;

        public static LocalizationIndex Load(string? langDir)
        {
            var index = new LocalizationIndex();
            if (string.IsNullOrWhiteSpace(langDir) || !Directory.Exists(langDir))
                return index;

            foreach (string file in Directory.GetFiles(langDir, "*.json"))
            {
                try
                {
                    JsonObject? obj = JsonIO.ParseObject(File.ReadAllText(file));
                    foreach (KeyValuePair<string, JsonNode?> pair in obj)
                    {
                        if (pair.Value is JsonValue value && value.TryGetValue(out string? text))
                            index._texts[pair.Key] = text;
                    }
                }
                catch (Exception)
                {
                    // 语言表损坏不应阻止内容编辑；预览退化为 ID。
                }
            }
            return index;
        }

        public bool Contains(string? key) => !string.IsNullOrEmpty(key) && _texts.ContainsKey(key!);

        public string Resolve(string? id, string? nameKey = null)
        {
            if (!string.IsNullOrEmpty(id) && _texts.TryGetValue(id!, out string? byId))
                return byId;
            if (!string.IsNullOrEmpty(nameKey) && _texts.TryGetValue(nameKey!, out string? byKey))
                return byKey;
            return id ?? nameKey ?? string.Empty;
        }

        public IReadOnlyDictionary<string, string> All => _texts;
    }
}
