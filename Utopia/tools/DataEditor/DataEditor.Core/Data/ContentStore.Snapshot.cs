using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    public sealed class TableSnapshot
    {
        public string TableKey { get; init; } = string.Empty;
        public List<DocSnapshot> Docs { get; init; } = new List<DocSnapshot>();
        public List<string> DeletedFiles { get; init; } = new List<string>();
        public Dictionary<string, string> DeletedVersions { get; init; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class DocSnapshot
    {
        public string RowKey { get; init; } = string.Empty;
        public string? FilePath { get; init; }
        public string? CollectionKey { get; init; }
        public bool InRows { get; init; }
        public bool IsContainer { get; init; }
        public bool WasDirty { get; init; }
        public string NodeJson { get; init; } = "{}";
        public bool IsArray { get; init; }
    }

    public sealed partial class ContentStore
    {
        public TableSnapshot CaptureTable(string tableKey)
        {
            lock (_gate)
            {
                TableData table = GetTable(tableKey);
                var docs = new List<DocSnapshot>();
                if (table.Container != null)
                    docs.Add(CaptureDoc(table.Container, table.Rows.Contains(table.Container)));
                foreach (RowDocument row in table.Rows)
                {
                    if (ReferenceEquals(row, table.Container))
                        continue;
                    docs.Add(CaptureDoc(row, true));
                }
                return new TableSnapshot
                {
                    TableKey = tableKey,
                    Docs = docs,
                    DeletedFiles = new List<string>(_deletedFiles),
                    DeletedVersions = new Dictionary<string, string>(_deletedVersions, StringComparer.OrdinalIgnoreCase),
                };
            }
        }

        private static DocSnapshot CaptureDoc(RowDocument row, bool inRows)
        {
            JsonNode? node = row.RootNode;
            return new DocSnapshot
            {
                RowKey = row.RowKey,
                FilePath = row.FilePath,
                CollectionKey = row.CollectionKey,
                InRows = inRows,
                IsContainer = row.IsContainer,
                WasDirty = row.IsDirty,
                NodeJson = node?.ToJsonString(JsonIO.Options) ?? "{}",
                IsArray = row.Array != null,
            };
        }

        public void RestoreTable(TableSnapshot snapshot)
        {
            lock (_gate)
            {
                EnsureWritable();
                TableData table = GetTable(snapshot.TableKey);

                // 先在局部完整构建,任何解析/重复键失败都不破坏当前表(撤销/回滚路径必须安全)。
                RowDocument? container = null;
                var rows = new List<RowDocument>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (DocSnapshot doc in snapshot.Docs)
                {
                    RowDocument row = CreateRestoredDoc(table, doc, container);
                    if (doc.IsContainer) container = row;
                    if (doc.InRows)
                    {
                        if (!keys.Add(row.RowKey))
                            throw new InvalidOperationException("恢复快照时行键重复: " + row.RowKey);
                        rows.Add(row);
                    }
                }

                table.ClearRows();
                table.Container = container;
                foreach (RowDocument row in rows)
                    table.Add(row);
                ReindexTable(table);
                _deletedFiles.Clear();
                _deletedFiles.AddRange(snapshot.DeletedFiles);
                _deletedVersions.Clear();
                foreach (KeyValuePair<string, string> pair in snapshot.DeletedVersions)
                    _deletedVersions[pair.Key] = pair.Value;
                RaiseChanged();
            }
        }

        private static RowDocument CreateRestoredDoc(TableData table, DocSnapshot doc, RowDocument? container)
        {
            JsonNode node = JsonIO.Parse(doc.NodeJson) ?? new JsonObject();
            RowDocument row;
            if (doc.IsArray && node is JsonArray array)
                row = new RowDocument(table.Schema, array, doc.RowKey, doc.FilePath ?? "");
            else
                row = new RowDocument(table.Schema, (JsonObject)node, doc.RowKey, doc.FilePath,
                    container, doc.CollectionKey);
            row.IsContainer = doc.IsContainer;
            if (doc.WasDirty) row.MarkDirty(); // MarkDirty(false) 会向上清理容器脏标记,不能调用
            return row;
        }
    }
}
