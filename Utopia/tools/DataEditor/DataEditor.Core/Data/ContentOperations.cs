using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    /// <summary>MCP / IPC / GUI 共用的工具语义；所有写操作走 ContentStore 的保存管线。</summary>
    public sealed class ContentOperations
    {
        private readonly ContentStore _store;

        public ContentOperations(ContentStore store)
        {
            _store = store;
        }

        public ContentStore Store => _store;

        public JsonObject ListTables()
        {
            var tables = new JsonArray();
            foreach (TableData table in _store.Tables)
            {
                tables.Add(new JsonObject
                {
                    ["key"] = table.Schema.Key,
                    ["display_name"] = table.Schema.DisplayName,
                    ["kind"] = table.Schema.Kind.ToString(),
                    ["dir"] = table.Schema.Dir,
                    ["file"] = table.Schema.FilePath,
                    ["id_prefix"] = table.Schema.IdPrefix,
                    ["handle"] = table.Schema.Handle.ToString(),
                    ["row_count"] = table.Rows.Count,
                    ["loaded_by_sim"] = table.Schema.LoadedBySim,
                });
            }
            return Ok(new JsonObject { ["tables"] = tables, ["data_root"] = _store.DataRoot });
        }

        public JsonObject GetSchema(string tableKey)
        {
            TableData? table = _store.TryGetTable(tableKey);
            if (table == null)
                return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
            JsonNode? schema = JsonSerializer.SerializeToNode(table.Schema, SchemaLoader.JsonOptions);
            return Ok(new JsonObject { ["table"] = tableKey, ["schema"] = schema });
        }

        public JsonObject QueryRows(string tableKey, string? search, string? filterField,
            string? filterValue, int offset, int limit)
        {
            TableData? table = _store.TryGetTable(tableKey);
            if (table == null)
                return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
            if (offset < 0) offset = 0;
            if (limit <= 0) limit = 100;
            if (limit > 500) limit = 500;

            var matched = new List<RowDocument>();
            foreach (RowDocument row in table.Rows)
            {
                if (row.Node == null || row.Deleted)
                    continue;
                if (!MatchesSearch(row, search))
                    continue;
                if (!MatchesFilter(row, filterField, filterValue))
                    continue;
                matched.Add(row);
            }
            var rows = new JsonArray();
            int end = Math.Min(matched.Count, offset + limit);
            for (int i = offset; i < end; i++)
                rows.Add(RowSummary(matched[i]));
            return Ok(new JsonObject
            {
                ["table"] = tableKey,
                ["total"] = matched.Count,
                ["offset"] = offset,
                ["limit"] = limit,
                ["rows"] = rows,
            });
        }

        public JsonObject GetRow(string tableKey, string rowKey)
        {
            TableData? table = _store.TryGetTable(tableKey);
            if (table == null)
                return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
            RowDocument? row = table.Find(Normalize(rowKey) ?? rowKey);
            if (row == null)
                return Error("行不存在: " + rowKey, "UNKNOWN_ROW");
            return Ok(RowDetail(row));
        }

        public JsonObject CreateRow(string tableKey, string idSuffix, string? collectionKey, string? rowJson)
        {
            try
            {
                collectionKey = string.IsNullOrWhiteSpace(collectionKey) ? null : collectionKey;
                JsonObject? template = null;
                if (!string.IsNullOrWhiteSpace(rowJson))
                    template = JsonIO.ParseObject(rowJson!);
                RowDocument row = _store.CreateRow(tableKey, idSuffix, collectionKey, template);
                return Ok(RowDetail(row));
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "CREATE_FAILED");
            }
        }

        public JsonObject UpdateRow(string tableKey, string rowKey, string patchJson, string? expectedVersion)
        {
            try
            {
                TableData? table = _store.TryGetTable(tableKey);
                if (table == null)
                    return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
                RowDocument? row = table.Find(rowKey);
                if (row == null || row.Node == null)
                    return Error("行不存在: " + rowKey, "UNKNOWN_ROW");
                rowKey = Normalize(rowKey) ?? rowKey;
                if (!string.IsNullOrEmpty(expectedVersion) &&
                    !string.Equals(expectedVersion, row.Version, StringComparison.OrdinalIgnoreCase))
                    return Error("版本已变化，请重新读取后再写。", "VERSION_MISMATCH");
                JsonObject patch = JsonIO.ParseObject(patchJson);
                JsonObject merged = JsonIO.CloneObject(row.Node);
                foreach (KeyValuePair<string, JsonNode?> pair in patch)
                    merged[pair.Key] = pair.Value?.DeepClone();
                RowDocument updated = _store.UpdateRow(tableKey, rowKey, merged);
                return Ok(RowDetail(updated));
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "UPDATE_FAILED");
            }
        }

        public JsonObject DeleteRow(string tableKey, string rowKey, bool confirm)
        {
            rowKey = Normalize(rowKey) ?? rowKey;
            if (!confirm)
                return Error("delete_row 需要 confirm=true", "CONFIRM_REQUIRED");
            try
            {
                _store.DeleteRow(tableKey, rowKey);
                return Ok(new JsonObject { ["deleted"] = rowKey, ["table"] = tableKey });
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "DELETE_FAILED");
            }
        }

        public JsonObject Validate(string? tableKey, string? rowKey)
        {
            try
            {
                ValidationReport report = _store.ValidateWithSim(Normalize(tableKey), Normalize(rowKey));
                return new JsonObject
                {
                    ["ok"] = !report.HasErrors,
                    ["has_errors"] = report.HasErrors,
                    ["issues"] = report.ToJson(),
                };
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "VALIDATE_FAILED");
            }
        }

        public JsonObject AssignHandle(string tableKey, string? rowKey)
        {
            try
            {
                TableData? table = _store.TryGetTable(tableKey);
                if (table == null)
                    return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
                string? key = Normalize(rowKey);
                // 先确认行存在再预留句柄,避免失败调用消耗句柄空间
                RowDocument? row = null;
                if (key != null)
                {
                    row = table.Find(key);
                    if (row == null || row.Node == null)
                        return Error("行不存在: " + key, "UNKNOWN_ROW");
                }
                long? next = _store.NextHandle(table, key != null);
                if (!next.HasValue)
                    return Error("该表没有句柄或句柄已耗尽", "NO_HANDLE");
                if (key == null)
                    return Ok(new JsonObject { ["table"] = tableKey, ["next_handle"] = next.Value });
                JsonObject updated = JsonIO.CloneObject(row!.Node!);
                updated["handle"] = next.Value;
                _store.UpdateRow(tableKey, key, updated);
                return Ok(new JsonObject { ["table"] = tableKey, ["row_key"] = key, ["handle"] = next.Value });
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "ASSIGN_HANDLE_FAILED");
            }
        }

        public JsonObject ExportTable(string tableKey)
        {
            try
            {
                TableData? table = _store.TryGetTable(tableKey);
                if (table == null)
                    return Error("未知表: " + tableKey, "UNKNOWN_TABLE");
                return Ok(new JsonObject
                {
                    ["table"] = tableKey,
                    ["kind"] = table.Schema.Kind.ToString(),
                    ["content"] = _store.ExportTable(tableKey),
                });
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "EXPORT_FAILED");
            }
        }

        public JsonObject ImportTable(string tableKey, string contentJson, string mode, bool confirm)
        {
            try
            {
                JsonNode? content = JsonIO.Parse(contentJson);
                if (content == null)
                    return Error("导入内容为空", "BAD_CONTENT");
                ImportResult result = _store.ImportTable(tableKey, content, mode, confirm);
                return result.ToJson();
            }
            catch (Exception ex)
            {
                return Error(ex.Message, "IMPORT_FAILED");
            }
        }

        private static string? Normalize(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value;

        private static JsonObject RowSummary(RowDocument row)
        {
            return new JsonObject
            {
                ["row_key"] = row.RowKey,
                ["id"] = row.StringId,
                ["handle"] = row.HandleText,
                ["file"] = row.FileDisplay,
                ["name"] = row.Node == null ? null : JsonIO.String(row.Node, "name_key"),
            };
        }

        private JsonObject RowDetail(RowDocument row)
        {
            return new JsonObject
            {
                ["table"] = row.TableKey,
                ["row_key"] = row.RowKey,
                ["file"] = row.FileDisplay,
                ["version"] = row.Version,
                ["row"] = row.Node?.DeepClone(),
            };
        }

        private bool MatchesSearch(RowDocument row, string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
                return true;
            if (row.Node == null)
                return false;
            string text = row.Node.ToJsonString(JsonIO.Options);
            return text.Contains(search!, StringComparison.OrdinalIgnoreCase) ||
                   row.RowKey.Contains(search!, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesFilter(RowDocument row, string? field, string? value)
        {
            if (string.IsNullOrWhiteSpace(field) || row.Node == null)
                return true;
            if (!row.Node.TryGetPropertyValue(field!, out JsonNode? node) || node == null)
                return false;
            if (string.IsNullOrEmpty(value))
                return true;
            string text = node is JsonValue v && v.TryGetValue(out string? s) ? s ?? "" : node.ToJsonString();
            return text.Equals(value, StringComparison.OrdinalIgnoreCase);
        }

        private static JsonObject Ok(JsonObject payload)
        {
            payload["ok"] = true;
            return payload;
        }

        private static JsonObject Error(string message, string code)
        {
            return new JsonObject
            {
                ["ok"] = false,
                ["error"] = message,
                ["code"] = code,
            };
        }
    }
}
