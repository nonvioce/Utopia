using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    /// <summary>ID、文件名与新建行默认模板。</summary>
    public static class IdGenerator
    {
        public static bool TryNormalizeSuffix(string? input, out string suffix, out string error)
        {
            suffix = (input ?? string.Empty).Trim().ToLowerInvariant();
            error = string.Empty;
            if (suffix.Length == 0)
            {
                error = "ID 后缀不能为空";
                return false;
            }
            var builder = new StringBuilder(suffix.Length);
            foreach (char ch in suffix)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_')
                    builder.Append(ch);
                else if (ch == '-' || ch == ' ')
                    builder.Append('_');
                else
                {
                    error = $"ID 后缀包含非法字符: {ch}（只允许 a-z 0-9 _）";
                    return false;
                }
            }
            suffix = builder.ToString();
            return suffix.Length > 0;
        }

        public static string MakeId(string? prefix, string suffix) => (prefix ?? string.Empty) + suffix;

        public static string MakeFileName(TableSchema table, string id)
        {
            string suffix = JsonIO.IdSuffix(id, table.IdPrefix);
            return table.FileName.Replace("{idSuffix}", suffix, StringComparison.Ordinal)
                .Replace("{id}", id, StringComparison.Ordinal);
        }

        public static JsonObject CreateDefaultObject(TableSchema table, string id, long? handle)
        {
            var obj = new JsonObject { ["id"] = id };
            if (handle.HasValue)
                obj["handle"] = handle.Value;
            foreach (FieldSchema field in table.Fields)
            {
                if (field.Key == "id" || field.Key == "handle")
                    continue;
                JsonNode? value = DefaultValue(field);
                if (value != null)
                    obj[field.Key] = value;
            }
            return obj;
        }

        public static JsonObject CreateDefaultCollectionRow(CollectionSchema collection, string id)
        {
            var obj = new JsonObject { [collection.IdentityField] = id };
            foreach (FieldSchema field in collection.Fields)
            {
                if (field.Key == collection.IdentityField)
                    continue;
                JsonNode? value = DefaultValue(field);
                if (value != null)
                    obj[field.Key] = value;
            }
            return obj;
        }

        public static JsonNode? DefaultValue(FieldSchema field)
        {
            if (!string.IsNullOrEmpty(field.Default))
                return JsonIO.Parse(field.Default);
            return field.Type switch
            {
                FieldType.String => JsonValue.Create(string.Empty),
                FieldType.Int => JsonValue.Create(field.Min.HasValue && field.Min.Value > 0
                    ? (long)field.Min.Value : 0),
                FieldType.Fp32 => JsonValue.Create(field.Min.HasValue
                    ? field.Min.Value.ToString(CultureInfo.InvariantCulture) : "0"),
                FieldType.Bool => JsonValue.Create(false),
                FieldType.Enum => JsonValue.Create(field.EnumValues().Count > 0 ? field.EnumValues()[0] : string.Empty),
                FieldType.EnumArray => new JsonArray(),
                FieldType.Ref => JsonValue.Create(string.Empty),
                FieldType.RefArray => new JsonArray(),
                FieldType.StringArray => new JsonArray(),
                FieldType.IntArray => new JsonArray(),
                FieldType.Object => BuildObjectFromFields(field.Fields ?? new List<FieldSchema>(), null),
                FieldType.ObjectArray => new JsonArray(),
                FieldType.Json => null,
                _ => null,
            };
        }

        public static JsonObject BuildObjectFromFields(List<FieldSchema> fields, JsonObject? source)
        {
            var result = new JsonObject();
            foreach (FieldSchema field in fields)
            {
                if (source != null && source.TryGetPropertyValue(field.Key, out JsonNode? existing))
                {
                    result[field.Key] = existing?.DeepClone();
                    continue;
                }
                JsonNode? value = DefaultValue(field);
                if (value != null)
                    result[field.Key] = value;
            }
            return result;
        }

        public static List<string> AllIds(TableData table)
        {
            var ids = new List<string>();
            foreach (RowDocument row in table.Rows)
            {
                string? id = row.StringId;
                if (!string.IsNullOrEmpty(id))
                    ids.Add(id!);
            }
            return ids;
        }
    }
}
