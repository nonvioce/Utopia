using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DataEditor.Core.Data
{
    /// <summary>JSON 读写与类型转换的公共入口；保留中文、LF 与两空格缩进。</summary>
    public static class JsonIO
    {
        public static JsonSerializerOptions Options { get; } = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            return new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                PropertyNamingPolicy = null,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
        }

        public static JsonNode? Parse(string text)
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
        }

        public static JsonObject ParseObject(string text)
        {
            JsonNode? node = Parse(text);
            return node as JsonObject ?? throw new InvalidOperationException("JSON 根不是对象");
        }

        public static string ToText(JsonNode? node)
        {
            if (node == null)
                return string.Empty;
            string text = node.ToJsonString(Options);
            return text.EndsWith("\n", StringComparison.Ordinal) ? text : text + "\n";
        }

        public static JsonNode? Clone(JsonNode? node)
        {
            return node == null ? null : JsonNode.Parse(node.ToJsonString(Options));
        }

        public static JsonObject CloneObject(JsonObject obj)
        {
            return (JsonObject)Clone(obj)!;
        }

        public static string? String(JsonObject obj, string key)
        {
            if (!obj.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            if (node is JsonValue value && value.TryGetValue(out string? text))
                return text;
            return node.ToJsonString(Options);
        }

        public static long? Int64(JsonObject obj, string key)
        {
            if (!obj.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            if (node is JsonValue value)
            {
                if (value.TryGetValue(out long number))
                    return number;
                if (value.TryGetValue(out int i))
                    return i;
                if (value.TryGetValue(out decimal dec) && dec == decimal.Truncate(dec)
                    && dec >= long.MinValue && dec <= long.MaxValue)
                    return (long)dec;
                if (value.TryGetValue(out string? text) &&
                    long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
                    return parsed;
            }
            return null;
        }

        public static bool? Bool(JsonObject obj, string key)
        {
            if (!obj.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            if (node is JsonValue value)
            {
                if (value.TryGetValue(out bool flag))
                    return flag;
                if (value.TryGetValue(out string? text) && bool.TryParse(text, out bool parsed))
                    return parsed;
            }
            return null;
        }

        public static decimal? Decimal(JsonObject obj, string key)
        {
            if (!obj.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            return ToDecimal(node);
        }

        public static decimal? ToDecimal(JsonNode? node)
        {
            if (node is not JsonValue value)
                return null;
            if (value.TryGetValue(out decimal dec))
                return dec;
            if (value.TryGetValue(out long integer))
                return integer;
            if (value.TryGetValue(out int intValue))
                return intValue;
            if (value.TryGetValue(out double dbl))
            {
                if (double.IsNaN(dbl) || double.IsInfinity(dbl)) return null;
                try { return (decimal)dbl; }
                catch (OverflowException) { return null; }
            }
            if (value.TryGetValue(out string? text) &&
                decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
                return parsed;
            return null;
        }

        public static JsonNode? ToJsonValue(string? text)
        {
            return text == null ? null : JsonValue.Create(text);
        }

        public static string IdSuffix(string? id, string? prefix)
        {
            if (string.IsNullOrEmpty(id))
                return string.Empty;
            if (!string.IsNullOrEmpty(prefix) && id.StartsWith(prefix, StringComparison.Ordinal))
                return id.Substring(prefix.Length);
            int colon = id.IndexOf(':');
            return colon >= 0 ? id.Substring(colon + 1) : id;
        }

        public static string StableHash(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        public static string Pretty(JsonNode? node)
        {
            return node == null ? "null" : node.ToJsonString(Options);
        }
    }
}
