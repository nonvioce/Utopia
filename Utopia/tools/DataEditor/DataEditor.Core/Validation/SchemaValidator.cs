using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Validation
{
    /// <summary>Schema 级校验：类型、必填、枚举、引用、句柄连续性与文件名。</summary>
    public static class SchemaValidator
    {
        public static ValidationReport ValidateAll(ContentStore store)
        {
            var report = new ValidationReport();
            var reportedPools = new HashSet<string>(StringComparer.Ordinal);
            foreach (TableData table in store.Tables)
            {
                if (!table.Schema.LoadedBySim)
                {
                    report.Warning(table.Schema.Key, null, null,
                        "ContentDB 当前不加载此文件；修改不会影响游戏运行。", table.Container?.FilePath);
                }
                ValidateRows(store, table, report);
                ReportHandleProblems(store, table, report, reportedPools);
            }
            return report;
        }

        public static ValidationReport ValidateTable(ContentStore store, TableData table)
        {
            var report = new ValidationReport();
            ValidateRows(store, table, report);
            ReportHandleProblems(store, table, report, null);
            return report;
        }

        private static void ReportHandleProblems(ContentStore store, TableData table,
            ValidationReport report, HashSet<string>? reportedPools)
        {
            if (table.Schema.Handle == HandleKind.None)
            {
                ValidateSpecialIds(table, report);
                return;
            }
            string key = table.Schema.HandlePool ?? "__table:" + table.Schema.Key;
            if (reportedPools != null && !reportedPools.Add(key))
                return;
            var rows = new List<(RowDocument, string)>();
            long cap = table.Schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue;
            foreach (TableData other in store.Tables)
            {
                if (other.Schema.Handle == HandleKind.None)
                    continue;
                string otherKey = other.Schema.HandlePool ?? "__table:" + other.Schema.Key;
                if (otherKey != key)
                    continue;
                cap = Math.Min(cap, other.Schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue);
                foreach (RowDocument row in other.Rows)
                    rows.Add((row, other.Schema.Key));
            }
            foreach (string problem in HandleAllocator.ValidateHandles(rows, cap, key.TrimStart('_')))
            {
                if (problem.Contains("空洞", StringComparison.Ordinal))
                    report.Warning(table.Schema.Key, null, "handle", problem);
                else
                    report.Error(table.Schema.Key, null, "handle", problem);
            }
            ValidateSpecialIds(table, report);
        }

        private static void ValidateSpecialIds(TableData table, ValidationReport report)
        {
            string field = table.Schema.Key switch
            {
                "blocks" => "block_id",
                "morality" => "act_type",
                "difficulties" => "order",
                _ => string.Empty,
            };
            if (field.Length == 0)
                return;
            var seen = new HashSet<long>();
            foreach (RowDocument row in table.Rows)
            {
                long? value = row.Node == null ? null : JsonIO.Int64(row.Node, field);
                if (!value.HasValue || value.Value < 1)
                {
                    report.Error(table.Schema.Key, row.RowKey, field, field + " 必须为正整数");
                    continue;
                }
                if (!seen.Add(value.Value))
                    report.Error(table.Schema.Key, row.RowKey, field, field + " 重复: " + value.Value);
            }
        }

        private static void ValidateRows(ContentStore store, TableData table, ValidationReport report)
        {
            if (table.Schema.Kind == TableKind.Aggregate && table.Container != null)
                ValidateRow(store, table, table.Container, report);
            foreach (CollectionSchema collection in table.Schema.Collections)
            {
                var identities = new HashSet<string>(StringComparer.Ordinal);
                foreach (RowDocument row in table.Rows)
                {
                    if (row.CollectionKey != collection.Key || row.Node == null)
                        continue;
                    string? identity = JsonIO.String(row.Node, collection.IdentityField);
                    if (!string.IsNullOrEmpty(identity) && !identities.Add(identity!))
                        report.Error(table.Schema.Key, row.RowKey, collection.IdentityField,
                            "集合标识重复: " + identity);
                }
            }
            foreach (RowDocument row in table.Rows)
            {
                if (row.CollectionKey != null)
                {
                    CollectionSchema? collection = table.Schema.Collection(row.CollectionKey);
                    if (collection != null)
                        ValidateCollectionRow(store, table.Schema, collection, row, report);
                    else
                        ValidateRow(store, table, row, report);
                }
                else
                {
                    ValidateRow(store, table, row, report);
                }
            }
        }

        public static void ValidateRow(ContentStore store, TableData table, RowDocument row,
            ValidationReport report)
        {
            if (row.Node == null)
            {
                report.Error(table.Schema.Key, row.RowKey, null, "行数据为空，无法校验", row.FilePath);
                return;
            }
            ValidationIssue? fileIssue = ValidateFileName(table.Schema, row);
            if (fileIssue != null)
                report.Add(fileIssue);

            if (table.Schema.IdentityField == "id")
            {
                string? id = JsonIO.String(row.Node!, "id");
                if (string.IsNullOrWhiteSpace(id))
                {
                    report.Error(table.Schema.Key, row.RowKey, "id", "缺少 id");
                }
                else if (!string.IsNullOrEmpty(table.Schema.IdPrefix) &&
                         !id!.StartsWith(table.Schema.IdPrefix, StringComparison.Ordinal))
                {
                    report.Error(table.Schema.Key, row.RowKey, "id",
                        $"ID 前缀非法：{id}（应为 {table.Schema.IdPrefix}*）");
                }
            }

            if (table.Schema.Handle != HandleKind.None)
            {
                long? handle = JsonIO.Int64(row.Node, "handle");
                if (!handle.HasValue)
                    report.Error(table.Schema.Key, row.RowKey, "handle", "缺少 handle");
                else
                {
                    long cap = table.Schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue;
                    if (handle.Value < 1 || handle.Value > cap)
                        report.Error(table.Schema.Key, row.RowKey, "handle",
                            $"handle 超出 1..{cap}");
                }
            }

            foreach (FieldSchema field in table.Schema.Fields)
                ValidateField(store, table.Schema, row, row.Node, field, report);
        }

        public static void ValidateCollectionRow(ContentStore store, TableSchema table,
            CollectionSchema collection, RowDocument row, ValidationReport report)
        {
            if (row.Node == null)
            {
                report.Error(table.Key, row.RowKey, null, "行数据为空，无法校验", row.FilePath);
                return;
            }
            string? id = JsonIO.String(row.Node, collection.IdentityField);
            if (string.IsNullOrWhiteSpace(id))
                report.Error(table.Key, row.RowKey, collection.IdentityField,
                    "缺少 " + collection.IdentityField);
            else if (!string.IsNullOrEmpty(collection.IdPrefix) &&
                     !id!.StartsWith(collection.IdPrefix, StringComparison.Ordinal))
                report.Error(table.Key, row.RowKey, collection.IdentityField,
                    $"ID 前缀非法：{id}（应为 {collection.IdPrefix}*）");
            foreach (FieldSchema field in collection.Fields)
                ValidateField(store, table, row, row.Node, field, report);
        }

        private static ValidationIssue? ValidateFileName(TableSchema table, RowDocument row)
        {
            if (row.FilePath == null || row.Container != null || !table.EnforceFileName ||
                table.Kind != TableKind.RowFile && table.Kind != TableKind.RowFileNoHandle)
                return null;
            if (table.IdentityField != "id")
                return null;
            string? id = JsonIO.String(row.Node!, "id");
            if (string.IsNullOrEmpty(id))
                return null;
            string expected = IdGenerator.MakeFileName(table, id!);
            string actual = Path.GetFileName(row.FilePath);
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                return new ValidationIssue(IssueSeverity.Error, table.Key, row.RowKey, "id",
                    $"文件名与 ID 不匹配：期望 {expected}，实际 {actual}", row.FilePath);
            return null;
        }

        private static void ValidateField(ContentStore store, TableSchema table, RowDocument row,
            JsonObject obj, FieldSchema field, ValidationReport report)
        {
            bool present = obj.TryGetPropertyValue(field.Key, out JsonNode? node) && node != null;
            if (!present)
            {
                if (field.Required)
                    report.Error(table.Key, row.RowKey, field.Key, "必填字段缺失");
                return;
            }
            if (field.Required && IsEmpty(node))
            {
                report.Error(table.Key, row.RowKey, field.Key, "必填字段为空");
                return;
            }
            switch (field.Type)
            {
                case FieldType.String:
                case FieldType.Ref:
                    ValidateStringField(store, table, row, field, node!, report);
                    break;
                case FieldType.Int:
                    ValidateIntField(store, table, row, field, node!, report);
                    break;
                case FieldType.Fp32:
                    ValidateFp32Field(table, row, field, node!, report);
                    break;
                case FieldType.Bool:
                    if (!IsBool(node!))
                        report.Error(table.Key, row.RowKey, field.Key, "应为布尔值");
                    break;
                case FieldType.Enum:
                    ValidateEnumField(store, table, row, field, node!, report);
                    break;
                case FieldType.EnumArray:
                    ValidateEnumArray(store, table, row, field, node!, report);
                    break;
                case FieldType.RefArray:
                case FieldType.StringArray:
                case FieldType.IntArray:
                    ValidateArrayField(store, table, row, field, node!, report);
                    break;
                case FieldType.Object:
                    ValidateObjectField(store, table, row, field, node!, report);
                    break;
                case FieldType.ObjectArray:
                    ValidateObjectArrayField(store, table, row, field, node!, report);
                    break;
                case FieldType.Json:
                    break;
            }
        }

        private static void ValidateStringField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (!TryGetString(node, out string? text))
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为字符串");
                return;
            }
            if (field.Type == FieldType.Ref && !string.IsNullOrEmpty(text))
            {
                string? target = field.RefTable;
                if (string.IsNullOrEmpty(target))
                    return;
                if (store.FindById(target!, text!) == null)
                    report.Warning(table.Key, row.RowKey, field.Key,
                        $"引用不存在：{text}（表 {target}）");
            }
        }

        private static void ValidateIntField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            decimal? parsed = JsonIO.ToDecimal(node);
            long? value = parsed.HasValue && parsed.Value == decimal.Truncate(parsed.Value)
                          && parsed.Value >= long.MinValue && parsed.Value <= long.MaxValue
                ? (long)parsed.Value
                : null;
            if (!value.HasValue)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为整数");
                return;
            }
            CheckRange(table, row, field, value.Value, report);
            if (IsBlockIdField(field.Key) && value.Value > 0 && table.Key != "blocks" &&
                !store.BlockIdExists((int)value.Value))
                report.Warning(table.Key, row.RowKey, field.Key,
                    $"方块 ID 不存在：{value.Value}（data/blocks）");
        }

        private static void ValidateFp32Field(TableSchema table, RowDocument row, FieldSchema field,
            JsonNode node, ValidationReport report)
        {
            decimal? value = JsonIO.ToDecimal(node);
            if (!value.HasValue)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为数值或十进制字符串");
                return;
            }
            CheckRange(table, row, field, (double)value.Value, report);
        }

        private static void ValidateEnumField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (!TryGetString(node, out string? text))
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为字符串枚举");
                return;
            }
            if (string.IsNullOrEmpty(text))
                return;
            if (!EnumContains(store, field.EnumRef, text!))
                report.Error(table.Key, row.RowKey, field.Key,
                    $"非法枚举值：{text}（{field.EnumRef}）");
        }

        private static void ValidateEnumArray(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (node is not JsonArray array)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为字符串数组");
                return;
            }
            foreach (JsonNode? item in array)
            {
                if (!TryGetString(item, out string? text))
                {
                    report.Error(table.Key, row.RowKey, field.Key, "数组元素应为字符串");
                    continue;
                }
                if (!string.IsNullOrEmpty(text) && !EnumContains(store, field.EnumRef, text!))
                    report.Error(table.Key, row.RowKey, field.Key,
                        $"非法枚举值：{text}（{field.EnumRef}）");
            }
        }

        private static void ValidateArrayField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (node is not JsonArray array)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为数组");
                return;
            }
            foreach (JsonNode? item in array)
            {
                if (field.Type == FieldType.IntArray)
                {
                    if (JsonIO.ToDecimal(item) is not decimal dec || dec != decimal.Truncate(dec))
                        report.Error(table.Key, row.RowKey, field.Key, "数组元素应为整数");
                    continue;
                }
                if (!TryGetString(item, out string? text))
                {
                    report.Error(table.Key, row.RowKey, field.Key, "数组元素应为字符串");
                    continue;
                }
                if (field.Type == FieldType.RefArray && !string.IsNullOrEmpty(text) &&
                    !string.IsNullOrEmpty(field.RefTable) &&
                    store.FindById(field.RefTable!, text!) == null)
                    report.Warning(table.Key, row.RowKey, field.Key,
                        $"引用不存在：{text}（表 {field.RefTable}）");
            }
        }

        private static void ValidateObjectField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (node is not JsonObject obj)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为对象");
                return;
            }
            if (field.Fields == null)
                return;
            foreach (FieldSchema child in field.Fields)
                ValidateField(store, table, row, obj, child, report);
        }

        private static void ValidateObjectArrayField(ContentStore store, TableSchema table, RowDocument row,
            FieldSchema field, JsonNode node, ValidationReport report)
        {
            if (node is not JsonArray array)
            {
                report.Error(table.Key, row.RowKey, field.Key, "应为对象数组");
                return;
            }
            if (field.ItemFields == null)
                return;
            foreach (JsonNode? item in array)
            {
                if (item is not JsonObject obj)
                {
                    report.Error(table.Key, row.RowKey, field.Key, "数组元素应为对象");
                    continue;
                }
                foreach (FieldSchema child in field.ItemFields)
                    ValidateField(store, table, row, obj, child, report);
            }
        }

        private static void CheckRange(TableSchema table, RowDocument row, FieldSchema field,
            double value, ValidationReport report)
        {
            if (field.Min.HasValue && value < field.Min.Value)
                report.Error(table.Key, row.RowKey, field.Key, $"小于最小值 {field.Min.Value}");
            if (field.Max.HasValue && value > field.Max.Value)
                report.Error(table.Key, row.RowKey, field.Key, $"大于最大值 {field.Max.Value}");
        }

        private static bool EnumContains(ContentStore store, string? enumRef, string text)
        {
            foreach (string value in store.Schema.EnumValues(enumRef))
            {
                if (string.Equals(value, text, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool TryGetString(JsonNode? node, out string? text)
        {
            text = null;
            if (node is not JsonValue value)
                return false;
            if (value.TryGetValue(out text))
                return true;
            return false;
        }

        private static bool IsBool(JsonNode node)
        {
            return node is JsonValue value && value.TryGetValue(out bool _);
        }

        private static bool IsEmpty(JsonNode node)
        {
            if (node is JsonValue value && value.TryGetValue(out string? text))
                return string.IsNullOrEmpty(text);
            return false;
        }

        private static bool IsBlockIdField(string key)
        {
            return key == "block" || key == "block_id";
        }
    }
}
