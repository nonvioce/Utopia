using System;
using System.Globalization;
using System.Text.Json.Nodes;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.App.Services
{
    /// <summary>字段值与 JSON 节点互转；校验失败抛出中文异常。</summary>
    public static class FieldValueCodec
    {
        public static string GetText(JsonObject? obj, FieldSchema field)
        {
            if (obj == null || !obj.TryGetPropertyValue(field.Key, out JsonNode? node) || node == null)
                return field.Type == FieldType.Bool ? "false" : string.Empty;
            if (node is JsonValue value && value.TryGetValue(out string? text))
                return text;
            if (field.Type == FieldType.Bool)
                return node.GetValue<bool>() ? "true" : "false";
            if (field.Type == FieldType.Int || field.Type == FieldType.Fp32)
                return JsonIO.ToDecimal(node)?.ToString(CultureInfo.InvariantCulture) ?? "";
            return node.ToJsonString(JsonIO.Options);
        }

        public static void SetText(JsonObject obj, FieldSchema field, string text)
        {
            if (field.Type == FieldType.Bool)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (field.Required)
                        throw new FormatException($"{field.Label} 为必填");
                    obj.Remove(field.Key);
                    return;
                }
                if (!bool.TryParse(text.Trim(), out bool flag))
                    throw new FormatException($"{field.Label} 应为 true 或 false");
                obj[field.Key] = flag;
                return;
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                if (field.Required)
                    throw new FormatException($"{field.Label} 为必填");
                obj.Remove(field.Key);
                return;
            }
            switch (field.Type)
            {
                case FieldType.String:
                case FieldType.Ref:
                case FieldType.Enum:
                    obj[field.Key] = text;
                    break;
                case FieldType.Int:
                    if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
                        throw new FormatException($"{field.Label} 应为整数");
                    obj[field.Key] = number;
                    break;
                case FieldType.Fp32:
                    if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal dec))
                        throw new FormatException($"{field.Label} 应为数值");
                    obj[field.Key] = text.Trim();
                    break;
                case FieldType.EnumArray:
                case FieldType.RefArray:
                case FieldType.StringArray:
                case FieldType.IntArray:
                case FieldType.Object:
                case FieldType.ObjectArray:
                case FieldType.Json:
                    obj[field.Key] = ParseJson(text, field);
                    break;
                default:
                    obj[field.Key] = text;
                    break;
            }
        }

        private static JsonNode ParseJson(string text, FieldSchema field)
        {
            JsonNode? node = JsonIO.Parse(text);
            if (node == null)
                throw new FormatException($"{field.Label} 不是合法 JSON");
            bool expectArray = field.Type is FieldType.EnumArray or FieldType.RefArray
                or FieldType.StringArray or FieldType.IntArray or FieldType.ObjectArray;
            if (expectArray && node is not JsonArray)
                throw new FormatException($"{field.Label} 应为 JSON 数组");
            if (field.Type == FieldType.Object && node is not JsonObject)
                throw new FormatException($"{field.Label} 应为 JSON 对象");
            return node;
        }

        public static void SetNode(JsonObject obj, string key, JsonNode? node)
        {
            if (node == null)
                obj.Remove(key);
            else
                obj[key] = node;
        }
    }
}
