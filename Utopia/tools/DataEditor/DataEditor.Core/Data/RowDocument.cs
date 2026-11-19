using System;
using System.IO;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    /// <summary>一行内容（文件行 / 聚合表嵌套行 / 数组根元素 / 容器）。</summary>
    public sealed class RowDocument
    {
        public RowDocument(TableSchema table, JsonObject node, string rowKey,
            string? filePath = null, RowDocument? container = null, string? collectionKey = null)
        {
            Table = table;
            Node = node;
            RowKey = rowKey;
            FilePath = filePath;
            Container = container;
            CollectionKey = collectionKey;
            OriginalText = filePath != null && File.Exists(filePath) ? File.ReadAllText(filePath) : string.Empty;
            Version = OriginalText.Length > 0 ? JsonIO.StableHash(OriginalText) : string.Empty;
        }

        public RowDocument(TableSchema table, JsonArray array, string rowKey, string filePath)
        {
            Table = table;
            Array = array;
            RowKey = rowKey;
            FilePath = filePath;
            IsContainer = true;
            OriginalText = File.Exists(filePath) ? File.ReadAllText(filePath) : string.Empty;
            Version = OriginalText.Length > 0 ? JsonIO.StableHash(OriginalText) : string.Empty;
        }

        public TableSchema Table { get; }
        public string RowKey { get; }
        public string? FilePath { get; }
        public string? CollectionKey { get; }
        public RowDocument? Container { get; }
        public JsonObject? Node { get; internal set; }
        public JsonArray? Array { get; internal set; }
        public string OriginalText { get; internal set; }
        public string Version { get; internal set; }
        public bool IsContainer { get; internal set; }
        public bool Deleted { get; internal set; }
        public bool LoadFailed { get; internal set; }

        private bool _dirty;
        public bool IsDirty
        {
            get => _dirty || (Container != null && Container != this && Container.IsDirty);
            internal set => _dirty = value;
        }

        public string TableKey => Table.Key;

        public string? StringId => Node == null ? null : JsonIO.String(Node, "id");

        public string DisplayName
        {
            get
            {
                string? id = StringId;
                if (!string.IsNullOrEmpty(id))
                    return id!;
                return RowKey;
            }
        }

        public string? HandleText
        {
            get
            {
                if (Node == null)
                    return null;
                long? handle = JsonIO.Int64(Node, "handle");
                return handle?.ToString();
            }
        }

        public string FileDisplay => FilePath == null ? "(嵌套行)" : Path.GetFileName(FilePath);

        public JsonNode? RootNode => Node ?? (JsonNode?)Array;

        public void MarkDirty(bool dirty = true)
        {
            _dirty = dirty;
            if (Container != null && Container != this)
                Container.MarkDirty(dirty);
        }

        public void MarkClean()
        {
            _dirty = false;
            if (FilePath != null && File.Exists(FilePath))
            {
                OriginalText = File.ReadAllText(FilePath);
                Version = JsonIO.StableHash(OriginalText);
            }
        }

        public JsonObject CloneNode()
        {
            if (Node == null)
                throw new InvalidOperationException("容器行不是对象");
            return JsonIO.CloneObject(Node);
        }
    }
}
