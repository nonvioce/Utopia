using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DataEditor.Core.Schema
{
    /// <summary>加载并做基本一致性检查的 Schema 读取器。</summary>
    public static class SchemaLoader
    {
        public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                WriteIndented = true,
            };
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }

        public static SchemaDocument Load(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Schema 文件不存在", path);

            string json = File.ReadAllText(path);
            SchemaDocument? doc = JsonSerializer.Deserialize<SchemaDocument>(json, JsonOptions);
            if (doc == null)
                throw new InvalidDataException("Schema 文件为空或格式错误: " + path);

            Validate(doc, path);
            return doc;
        }

        public static SchemaDocument Parse(string json)
        {
            SchemaDocument? doc = JsonSerializer.Deserialize<SchemaDocument>(json, JsonOptions);
            if (doc == null)
                throw new InvalidDataException("Schema 内容为空或格式错误");
            Validate(doc, "<string>");
            return doc;
        }

        public static void Validate(SchemaDocument doc, string source)
        {
            var errors = new List<string>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (TableSchema table in doc.Tables)
            {
                if (string.IsNullOrWhiteSpace(table.Key))
                    errors.Add("存在空表 key");
                else if (!keys.Add(table.Key))
                    errors.Add($"表 key 重复: {table.Key}");
                if (string.IsNullOrWhiteSpace(table.DisplayName))
                    table.DisplayName = table.Key;
                ValidateFields(table.Fields, $"{table.Key}", errors, doc);
                foreach (CollectionSchema collection in table.Collections)
                {
                    if (string.IsNullOrWhiteSpace(collection.Key))
                        errors.Add($"{table.Key}: 存在空集合 key");
                    ValidateFields(collection.Fields, $"{table.Key}.{collection.Key}", errors, doc);
                }
                foreach (KeyValuePair<string, List<FieldSchema>> variant in table.Variants)
                    ValidateFields(variant.Value, $"{table.Key}[{variant.Key}]", errors, doc);
            }
            if (errors.Count > 0)
                throw new InvalidDataException($"Schema 校验失败 ({source}):\n  " + string.Join("\n  ", errors));
        }

        private static void ValidateFields(List<FieldSchema> fields, string scope,
            List<string> errors, SchemaDocument doc)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (FieldSchema field in fields)
            {
                if (string.IsNullOrWhiteSpace(field.Key))
                    errors.Add($"{scope}: 存在空字段 key");
                else if (!keys.Add(field.Key))
                    errors.Add($"{scope}: 字段重复 {field.Key}");
                if (string.IsNullOrWhiteSpace(field.Label))
                    field.Label = field.Key;

                if ((field.Type == FieldType.Enum || field.Type == FieldType.EnumArray) &&
                    string.IsNullOrEmpty(field.EnumRef))
                    errors.Add($"{scope}.{field.Key}: 枚举字段缺少 enumRef");
                if (!string.IsNullOrEmpty(field.EnumRef))
                {
                    if (!doc.Enums.ContainsKey(field.EnumRef))
                        errors.Add($"{scope}.{field.Key}: 未知枚举 {field.EnumRef}");
                    else
                        field.ResolvedEnumValues = doc.Enums[field.EnumRef];
                }
                if ((field.Type == FieldType.Ref || field.Type == FieldType.RefArray) &&
                    string.IsNullOrEmpty(field.RefTable))
                    errors.Add($"{scope}.{field.Key}: 引用字段缺少 refTable");
                if (field.Fields != null)
                    ValidateFields(field.Fields, $"{scope}.{field.Key}", errors, doc);
                if (field.ItemFields != null)
                    ValidateFields(field.ItemFields, $"{scope}.{field.Key}[]", errors, doc);
            }
        }
    }
}
