using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    public sealed partial class ContentStore
    {
        public ImportResult ImportTable(string tableKey, JsonNode content, string mode, bool confirm)
        {
            lock (_gate)
            {
                TableSnapshot? snapshot = null;
                Dictionary<string, long>? watermarks = null;
                try
                {
                    EnsureWritable();
                    TableData table = GetTable(tableKey);
                    // 导入是事务性的:任一步失败都恢复表行、删除标记与句柄水位,
                    // 避免 ValidateFinalIdentities 在 Clear/Add 之后失败留下半导入状态。
                    snapshot = CaptureTable(tableKey);
                    watermarks = _watermarks.Capture();
                    string normalized = (mode ?? "merge").Trim().ToLowerInvariant();
                    if (normalized != "merge" && normalized != "replace")
                        return ImportResult.Fail("mode 只能是 merge 或 replace", "BAD_MODE");
                    if (normalized == "replace" && !confirm)
                        return ImportResult.Fail("import_table(replace) 需要 confirm=true", "CONFIRM_REQUIRED");
                    bool replace = normalized == "replace";
                    ImportResult result = table.Schema.Kind switch
                    {
                        TableKind.RowFile or TableKind.RowFileNoHandle =>
                            ImportRowTable(table, content, replace),
                        TableKind.ArrayFile => ImportArrayTable(table, content, replace),
                        TableKind.Aggregate => ImportAggregateTable(table, content, replace),
                        TableKind.Singleton or TableKind.SingletonVariant or TableKind.RootReference =>
                            ImportSingleton(table, content, replace),
                        _ => ImportResult.Fail("不支持导入该表形态", "BAD_CONTENT"),
                    };
                    if (result.Ok)
                    {
                        result = new ImportResult
                        {
                            Ok = true, Table = tableKey, Created = result.Created,
                            Updated = result.Updated, Deleted = result.Deleted,
                            Paths = result.Paths, DeletedPaths = result.DeletedPaths,
                        };
                        SeedWatermarks();
                        RaiseChanged();
                    }
                    else if (snapshot != null && watermarks != null)
                    {
                        RestoreTable(snapshot);
                        _watermarks.Restore(watermarks);
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    if (snapshot != null && watermarks != null)
                    {
                        RestoreTable(snapshot);
                        _watermarks.Restore(watermarks);
                    }
                    return ImportResult.Fail(ex.Message, "IMPORT_FAILED");
                }
            }
        }

        private ImportResult ImportRowTable(TableData table, JsonNode content, bool replace)
        {
            if (content is not JsonArray array)
                return ImportResult.Fail("该表需要 JSON 数组", "BAD_CONTENT");
            TableSchema schema = table.Schema;
            var prepared = new List<(JsonObject Obj, string Id, string Path)>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonNode? node in array)
            {
                if (node is not JsonObject obj)
                    return ImportResult.Fail("数组元素必须是对象", "BAD_CONTENT");
                string? id = JsonIO.String(obj, "id");
                if (string.IsNullOrWhiteSpace(id))
                    return ImportResult.Fail("导入行缺少 id（不允许静默跳过）", "BAD_CONTENT");
                if (!IdGenerator.TryNormalizeSuffix(JsonIO.IdSuffix(id, schema.IdPrefix),
                        out string suffix, out string error))
                    return ImportResult.Fail(error, "BAD_CONTENT");
                string canonicalId = IdGenerator.MakeId(schema.IdPrefix, suffix);
                if (!ids.Add(canonicalId))
                    return ImportResult.Fail("导入 id 重复: " + canonicalId, "BAD_CONTENT");
                string fileName = IdGenerator.MakeFileName(schema, canonicalId);
                string path = Path.Combine(DataRoot, schema.Dir ?? schema.Key, fileName);
                if (!paths.Add(path))
                    return ImportResult.Fail("导入文件名重复: " + fileName, "BAD_CONTENT");
                obj["id"] = canonicalId;
                prepared.Add((obj, canonicalId, path));
            }

            int created = 0;
            int updated = 0;
            var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newRows = new List<RowDocument>();
            foreach ((JsonObject obj, string id, string path) in prepared)
            {
                RowDocument? existing = replace ? null : table.Rows.FirstOrDefault(r => r.StringId == id);
                if (existing != null)
                {
                    JsonObject merged = MergeRow(existing, obj);
                    ApplyMergedIdentity(schema, obj, merged, existing);
                    UpdateRow(schema.Key, existing.RowKey, merged);
                    touched.Add(Relative(existing.FilePath!));
                    updated++;
                    continue;
                }
                JsonObject rowObj = obj.DeepClone().AsObject();
                ApplyNewIdentity(table, schema, rowObj);
                newRows.Add(new RowDocument(schema, rowObj, id, path));
                touched.Add(Relative(path));
                created++;
            }

            var oldDeleted = new List<string>();
            if (replace)
            {
                var oldPaths = new HashSet<string>(
                    table.Rows.Where(r => r.FilePath != null).Select(r => Relative(r.FilePath!)),
                    StringComparer.OrdinalIgnoreCase);
                var newPaths = new HashSet<string>(
                    newRows.Select(r => Relative(r.FilePath!)), StringComparer.OrdinalIgnoreCase);
                foreach (RowDocument oldRow in table.Rows)
                {
                    if (oldRow.FilePath != null)
                        _deletedVersions[Relative(oldRow.FilePath)] = oldRow.Version;
                }
                table.ClearRows();
                foreach (RowDocument row in newRows)
                {
                    table.Add(row);
                    row.MarkDirty();
                    TrackDoc(row);
                }
                foreach (string oldPath in oldPaths.Where(p => !newPaths.Contains(p)))
                {
                    if (File.Exists(Path.Combine(DataRoot, oldPath)))
                    {
                        _deletedFiles.Add(oldPath);
                        oldDeleted.Add(oldPath);
                    }
                    TrackDelete(oldPath);
                }
                foreach (string newPath in newPaths)
                {
                    _deletedFiles.RemoveAll(p => string.Equals(p, newPath, StringComparison.OrdinalIgnoreCase));
                    _deletedVersions.Remove(newPath);
                    _recreatedPaths.Add(newPath);
                }
            }
            else
            {
                foreach (RowDocument row in newRows)
                {
                    table.Add(row);
                    IndexRow(table, row);
                    row.MarkDirty();
                    TrackDoc(row);
                }
            }
            ReindexTable(table);
            var finalRows = replace ? newRows : table.Rows.ToList();
            ValidateFinalIdentities(schema, finalRows);
            foreach (string path in touched)
                TrackPath(path);
            return new ImportResult
            {
                Ok = true, Created = created, Updated = updated, Deleted = oldDeleted.Count,
                Paths = touched.ToList(),
                DeletedPaths = replace ? oldDeleted : new List<string>(),
            };
        }

        private static JsonObject MergeRow(RowDocument existing, JsonObject incoming)
        {
            JsonObject merged = existing.CloneNode();
            foreach (KeyValuePair<string, JsonNode?> pair in incoming)
                merged[pair.Key] = pair.Value?.DeepClone();
            merged["id"] = existing.StringId;
            return merged;
        }

        private void ApplyNewIdentity(TableData table, TableSchema schema, JsonObject obj)
        {
            if (schema.Handle != HandleKind.None)
            {
                long? imported = JsonIO.Int64(obj, "handle");
                if (!imported.HasValue || !IsValidHandle(imported.Value, schema))
                {
                    long? next = NextHandle(table) ?? throw new InvalidOperationException("句柄已耗尽");
                    obj["handle"] = next.Value;
                    imported = next;
                }
                _watermarks.Set(HandleKey(schema), imported!.Value);
            }
            if (TrySpecialField(schema, out string field))
            {
                long? imported = JsonIO.Int64(obj, field);
                if (!imported.HasValue || !IsValidSpecial(field, imported.Value))
                {
                    AssignSpecialIds(schema, table, obj);
                    imported = JsonIO.Int64(obj, field);
                }
                if (imported.HasValue)
                    _watermarks.Set("special:" + schema.Key + "." + field, imported.Value);
            }
        }

        private void ApplyMergedIdentity(TableSchema schema, JsonObject incoming, JsonObject merged,
            RowDocument existing)
        {
            if (schema.Handle != HandleKind.None)
            {
                long? imported = JsonIO.Int64(incoming, "handle");
                if (imported.HasValue && IsValidHandle(imported.Value, schema))
                {
                    merged["handle"] = imported.Value;
                    _watermarks.Set(HandleKey(schema), imported.Value);
                }
                else if (existing.Node?["handle"] is JsonNode oldHandle)
                {
                    merged["handle"] = oldHandle.DeepClone();
                }
            }
            if (TrySpecialField(schema, out string field))
            {
                long? imported = JsonIO.Int64(incoming, field);
                if (imported.HasValue && IsValidSpecial(field, imported.Value))
                {
                    merged[field] = imported.Value;
                    _watermarks.Set("special:" + schema.Key + "." + field, imported.Value);
                }
                else if (existing.Node?[field] is JsonNode oldValue)
                {
                    merged[field] = oldValue.DeepClone();
                }
            }
        }

        private static bool TrySpecialField(TableSchema schema, out string field)
        {
            field = schema.Key switch
            {
                "blocks" => "block_id",
                "morality" => "act_type",
                "difficulties" => "order",
                _ => string.Empty,
            };
            return field.Length > 0;
        }

        private bool IsValidHandle(long value, TableSchema schema)
        {
            return value >= 1 && value <= HandleCap(schema);
        }

        private static long SpecialCap(string field) =>
            field == "block_id" ? ushort.MaxValue : int.MaxValue;

        private static bool IsValidSpecial(string field, long value) =>
            value >= 1 && value <= SpecialCap(field);

        private void ValidateFinalIdentities(TableSchema schema, IReadOnlyList<RowDocument> rows)
        {
            var handles = new HashSet<long>();
            var special = new HashSet<long>();
            string? field = TrySpecialField(schema, out string specialField) ? specialField : null;
            foreach (RowDocument row in rows)
            {
                if (schema.Handle != HandleKind.None)
                {
                    long? handle = row.Node == null ? null : JsonIO.Int64(row.Node, "handle");
                    if (!handle.HasValue || !IsValidHandle(handle.Value, schema))
                        throw new InvalidOperationException("导入后 handle 非法: " + row.RowKey);
                    if (!handles.Add(handle.Value))
                        throw new InvalidOperationException("导入后 handle 重复: " + handle.Value);
                }
                if (field != null)
                {
                    long? value = row.Node == null ? null : JsonIO.Int64(row.Node, field);
                    if (!value.HasValue || !IsValidSpecial(field, value.Value) || !special.Add(value.Value))
                        throw new InvalidOperationException("导入后 " + field + " 重复或非法: " + row.RowKey);
                }
            }
        }

        private ImportResult ImportArrayTable(TableData table, JsonNode content, bool replace)
        {
            if (content is not JsonArray incoming || table.Container?.Array == null)
                return ImportResult.Fail("该表需要 JSON 数组", "BAD_CONTENT");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? node in incoming)
            {
                if (node is not JsonObject obj || JsonIO.String(obj, "id") is not string id ||
                    string.IsNullOrWhiteSpace(id))
                    return ImportResult.Fail("数组元素必须含 id", "BAD_CONTENT");
                if (!ids.Add(id))
                    return ImportResult.Fail("导入 id 重复: " + id, "BAD_CONTENT");
            }
            int created = 0;
            int updated = 0;
            JsonArray target = table.Container.Array;
            foreach (JsonNode? node in incoming)
            {
                if (node is not JsonObject obj)
                    continue;
                string id = JsonIO.String(obj, "id")!;
                JsonObject? existing = replace ? null : FindArrayElement(target, id);
                if (existing != null)
                {
                    JsonObject merged = JsonIO.CloneObject(existing);
                    foreach (KeyValuePair<string, JsonNode?> pair in obj)
                        merged[pair.Key] = pair.Value?.DeepClone();
                    CopyInto(existing, merged);
                    updated++;
                }
                else
                {
                    if (!replace)
                        target.Add(obj.DeepClone());
                    created++;
                }
            }
            if (replace)
            {
                target.Clear();
                foreach (JsonNode? node in incoming)
                    target.Add(node?.DeepClone());
            }
            RebuildArrayRows(table);
            table.Container.MarkDirty();
            TrackDoc(table.Container);
            return new ImportResult
            {
                Ok = true, Created = created, Updated = updated,
                Paths = new List<string> { Relative(table.Container.FilePath!) },
            };
        }

        private static JsonObject? FindArrayElement(JsonArray array, string id)
        {
            foreach (JsonNode? node in array)
            {
                if (node is JsonObject obj && JsonIO.String(obj, "id") == id)
                    return obj;
            }
            return null;
        }

        private void RebuildArrayRows(TableData table)
        {
            table.ClearRows();
            if (table.Container?.Array == null)
                return;
            for (int i = 0; i < table.Container.Array.Count; i++)
            {
                if (table.Container.Array[i] is not JsonObject element)
                    continue;
                string rowKey = MakeRowKey(element, table.Schema.IdentityField, "row:" + i);
                var row = new RowDocument(table.Schema, element, rowKey,
                    table.Container.FilePath, table.Container);
                table.Add(row);
            }
            ReindexTable(table);
        }

        private ImportResult ImportAggregateTable(TableData table, JsonNode content, bool replace)
        {
            if (content is not JsonObject obj || table.Container?.Node == null)
                return ImportResult.Fail("聚合表需要 JSON 对象", "BAD_CONTENT");
            string? oldId = JsonIO.String(table.Container.Node, "id");
            bool hasNewId = obj.TryGetPropertyValue("id", out JsonNode? newIdNode);
            string? newId = newIdNode is JsonValue idValue && idValue.TryGetValue(out string? idText)
                ? idText : null;
            if (hasNewId && (newId == null || (oldId != null && oldId != newId)))
                return ImportResult.Fail("不允许通过导入修改表根 id(且 id 必须是字符串)", "BAD_CONTENT");
            int created = 0;
            int updated = 0;
            foreach (CollectionSchema collection in table.Schema.Collections)
            {
                if (obj[collection.Key] is not JsonArray incoming)
                {
                    if (replace) GetOrCreateCollection(table.Container.Node, collection.Key).Clear();
                    continue;
                }
                var identities = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonNode? node in incoming)
                {
                    if (node is not JsonObject element)
                        return ImportResult.Fail("集合元素必须是对象", "BAD_CONTENT");
                    string key = MakeRowKey(element, collection.IdentityField, "");
                    if (string.IsNullOrEmpty(key) || !identities.Add(key))
                        return ImportResult.Fail("集合 " + collection.Key + " 的标识重复或缺失", "BAD_CONTENT");
                }
                JsonArray target = GetOrCreateCollection(table.Container.Node, collection.Key);
                if (replace)
                {
                    target.Clear();
                    foreach (JsonNode? node in incoming)
                        target.Add(node?.DeepClone());
                    created += incoming.Count;
                    continue;
                }
                foreach (JsonNode? node in incoming)
                {
                    if (node is not JsonObject element)
                        continue;
                    string key = MakeRowKey(element, collection.IdentityField, "");
                    JsonObject? existing = FindAggregateElement(target, collection.IdentityField, key);
                    if (existing != null)
                    {
                        JsonObject merged = JsonIO.CloneObject(existing);
                        foreach (KeyValuePair<string, JsonNode?> pair in element)
                            merged[pair.Key] = pair.Value?.DeepClone();
                        CopyInto(existing, merged);
                        updated++;
                    }
                    else
                    {
                        target.Add(element.DeepClone());
                        created++;
                    }
                }
            }
            if (replace)
            {
                var collectionKeys = new HashSet<string>(
                    table.Schema.Collections.Select(c => c.Key), StringComparer.Ordinal);
                foreach (string key in table.Container.Node.Select(p => p.Key).ToList())
                    if (key != "id" && !collectionKeys.Contains(key) && !obj.ContainsKey(key))
                        table.Container.Node.Remove(key);
            }
            foreach (KeyValuePair<string, JsonNode?> pair in obj)
            {
                if (table.Schema.Collections.Any(c => c.Key == pair.Key))
                    continue;
                if (pair.Key == "id") continue; // 根 id 已校验,保持原值
                table.Container.Node[pair.Key] = pair.Value?.DeepClone();
            }
            RebuildAggregateRows(table);
            table.Container.MarkDirty();
            TrackDoc(table.Container);
            return new ImportResult
            {
                Ok = true, Created = created, Updated = updated,
                Paths = new List<string> { Relative(table.Container.FilePath!) },
            };
        }

        private static JsonArray GetOrCreateCollection(JsonObject root, string key)
        {
            if (root[key] is JsonArray array)
                return array;
            var created = new JsonArray();
            root[key] = created;
            return created;
        }

        private static JsonObject? FindAggregateElement(JsonArray array, string identity, string key)
        {
            foreach (JsonNode? node in array)
            {
                if (node is JsonObject obj && MakeRowKey(obj, identity, "") == key)
                    return obj;
            }
            return null;
        }

        private void RebuildAggregateRows(TableData table)
        {
            table.ClearRows();
            if (table.Container?.Node == null)
                return;
            foreach (CollectionSchema collection in table.Schema.Collections)
            {
                if (table.Container.Node[collection.Key] is not JsonArray array)
                    continue;
                for (int i = 0; i < array.Count; i++)
                {
                    if (array[i] is not JsonObject element)
                        continue;
                    string rowKey = MakeRowKey(element, collection.IdentityField,
                        collection.Key + ":" + i);
                    table.Add(new RowDocument(table.Schema, element, rowKey,
                        table.Container.FilePath, table.Container, collection.Key));
                }
            }
            ReindexTable(table);
        }

        private ImportResult ImportSingleton(TableData table, JsonNode content, bool replace)
        {
            if (content is not JsonObject obj || table.Container?.Node == null)
                return ImportResult.Fail("该表需要 JSON 对象", "BAD_CONTENT");
            string? oldId = JsonIO.String(table.Container.Node, "id");
            string? newId = JsonIO.String(obj, "id");
            if (oldId != null && newId != null && oldId != newId)
                return ImportResult.Fail("不允许通过导入修改 id", "BAD_CONTENT");
            JsonObject target = replace ? new JsonObject() : JsonIO.CloneObject(table.Container.Node);
            foreach (KeyValuePair<string, JsonNode?> pair in obj)
                target[pair.Key] = pair.Value?.DeepClone();
            if (!replace)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in table.Container.Node)
                {
                    if (!target.ContainsKey(pair.Key))
                        target[pair.Key] = pair.Value?.DeepClone();
                }
            }
            if (oldId != null)
                target["id"] = oldId;
            table.Container.Node = target;
            table.Container.MarkDirty();
            TrackDoc(table.Container);
            return new ImportResult
            {
                Ok = true, Updated = 1,
                Paths = new List<string> { Relative(table.Container.FilePath!) },
            };
        }

        private static void CopyInto(JsonObject target, JsonObject source)
        {
            target.Clear();
            foreach (KeyValuePair<string, JsonNode?> pair in source)
                target[pair.Key] = pair.Value?.DeepClone();
        }
    }
}
