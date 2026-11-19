using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json.Nodes;
using DataEditor.Core.Localization;
using DataEditor.Core.Schema;
using DataEditor.Core.Validation;

namespace DataEditor.Core.Data
{
    /// <summary>data/ 全库的内存视图与唯一写入入口。可跨线程调用，内部串行化。</summary>
    public sealed partial class ContentStore
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, TableData> _tables =
            new Dictionary<string, TableData>(StringComparer.Ordinal);
        private readonly Dictionary<string, RowDocument> _rows =
            new Dictionary<string, RowDocument>(StringComparer.Ordinal);
        private readonly Dictionary<string, RowDocument> _ids =
            new Dictionary<string, RowDocument>(StringComparer.Ordinal);
        private readonly HashSet<int> _blockIds = new HashSet<int>();
        private readonly List<string> _deletedFiles = new List<string>();
        private readonly Dictionary<string, string> _deletedVersions =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _trackedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _trackedDeletes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _recreatedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _tracking;

        private ContentStore(ContentStoreOptions options, SchemaDocument schema)
        {
            Options = options;
            Schema = schema;
            Localization = LocalizationIndex.Load(options.LocalizationRoot);
        }

        public ContentStoreOptions Options { get; }
        public SchemaDocument Schema { get; }
        public LocalizationIndex Localization { get; }
        public bool ReadOnly => Options.ReadOnly;

        /// <summary>是否存在未保存修改。</summary>
        public bool HasDirty
        {
            get
            {
                lock (_gate)
                {
                    if (_deletedFiles.Count > 0)
                        return true;
                    foreach (TableData table in _tables.Values)
                    {
                        foreach (RowDocument row in table.AllDocuments())
                        {
                            if (row.IsDirty)
                                return true;
                        }
                    }
                    return false;
                }
            }
        }
        public string DataRoot => Options.DataRoot;
        public IReadOnlyList<TableData> Tables
        {
            get
            {
                var list = new List<TableData>(_tables.Values);
                list.Sort((a, b) => string.CompareOrdinal(a.Schema.Key, b.Schema.Key));
                return list;
            }
        }

        public ValidationReport LoadIssues { get; } = new ValidationReport();

        public event EventHandler? Changed;
        public event EventHandler? ExternalChanged;

        public static ContentStore Load(ContentStoreOptions options)
        {
            options.Validate();
            SchemaDocument schema = SchemaLoader.Load(options.SchemaPath);
            var store = new ContentStore(options, schema);
            store.InitializeWatermarks();
            store.BuildAll();
            store.SeedWatermarks();
            store.RebuildBlockIds();
            return store;
        }

        private void BuildAll()
        {
            foreach (TableSchema tableSchema in Schema.Tables)
            {
                var table = new TableData(tableSchema);
                _tables[tableSchema.Key] = table;
                switch (tableSchema.Kind)
                {
                    case TableKind.RowFile:
                    case TableKind.RowFileNoHandle:
                        LoadRowFiles(table, tableSchema);
                        break;
                    case TableKind.Singleton:
                    case TableKind.SingletonVariant:
                    case TableKind.RootReference:
                        LoadSingle(table, tableSchema);
                        break;
                    case TableKind.Aggregate:
                        LoadAggregate(table, tableSchema);
                        break;
                    case TableKind.ArrayFile:
                        LoadArray(table, tableSchema);
                        break;
                }
                foreach (RowDocument row in table.Rows)
                    IndexRow(table, row);
            }
        }

        private void LoadRowFiles(TableData table, TableSchema schema)
        {
            string dir = Path.Combine(DataRoot, schema.Dir ?? schema.Key);
            if (!Directory.Exists(dir))
                return;
            string[] files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                if (schema.ExcludeFiles.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
                    continue;
                try
                {
                    JsonObject obj = JsonIO.ParseObject(File.ReadAllText(file));
                    string fallback = Path.GetFileNameWithoutExtension(file);
                    string rowKey = MakeRowKey(obj, schema.IdentityField, fallback);
                    if (table.Find(rowKey) != null)
                    {
                        LoadIssues.Error(schema.Key, rowKey, "id", "行键重复", file);
                        continue;
                    }
                    table.Add(new RowDocument(schema, obj, rowKey, file));
                }
                catch (Exception ex)
                {
                    LoadIssues.Error(schema.Key, null, null, "解析失败: " + ex.Message, file);
                }
            }
        }

        private void LoadSingle(TableData table, TableSchema schema)
        {
            string path = Path.Combine(DataRoot, schema.FilePath ?? schema.Key + ".json");
            JsonObject obj;
            bool failed = false;
            if (File.Exists(path))
            {
                try { obj = JsonIO.ParseObject(File.ReadAllText(path)); }
                catch (Exception ex)
                {
                    LoadIssues.Error(schema.Key, null, null, "解析失败: " + ex.Message, path);
                    obj = new JsonObject();
                    failed = true;
                }
            }
            else
            {
                obj = new JsonObject();
            }
            string rowKey = MakeRowKey(obj, schema.IdentityField, schema.Key);
            var row = new RowDocument(schema, obj, rowKey, path) { IsContainer = true };
            row.LoadFailed = failed;
            table.Container = row;
            table.Add(row);
        }

        private void LoadAggregate(TableData table, TableSchema schema)
        {
            string path = Path.Combine(DataRoot, schema.FilePath ?? schema.Key + ".json");
            if (!File.Exists(path))
            {
                LoadIssues.Warning(schema.Key, null, null, "聚合表文件不存在", path);
                return;
            }
            JsonObject root;
            try { root = JsonIO.ParseObject(File.ReadAllText(path)); }
            catch (Exception ex)
            {
                LoadIssues.Error(schema.Key, null, null, "解析失败: " + ex.Message, path);
                return;
            }
            var container = new RowDocument(schema, root, "__root__", path)
            {
                IsContainer = true,
            };
            table.Container = container;
            foreach (CollectionSchema collection in schema.Collections)
            {
                if (!root.TryGetPropertyValue(collection.Key, out JsonNode? node) || node is not JsonArray array)
                    continue;
                for (int i = 0; i < array.Count; i++)
                {
                    if (array[i] is not JsonObject element)
                        continue;
                    string rowKey = MakeRowKey(element, collection.IdentityField, collection.Key + ":" + i);
                    if (table.Find(rowKey) != null)
                    {
                        LoadIssues.Error(schema.Key, rowKey, collection.IdentityField, "嵌套行键重复", path);
                        container.LoadFailed = true;
                        continue;
                    }
                    table.Add(new RowDocument(schema, element, rowKey, path, container, collection.Key));
                }
            }
        }

        private void LoadArray(TableData table, TableSchema schema)
        {
            string path = Path.Combine(DataRoot, schema.FilePath ?? schema.Key + ".json");
            if (!File.Exists(path))
            {
                LoadIssues.Warning(schema.Key, null, null, "数组表文件不存在", path);
                return;
            }
            JsonArray array;
            try
            {
                JsonNode? node = JsonIO.Parse(File.ReadAllText(path));
                array = node as JsonArray ?? throw new InvalidDataException("根不是数组");
            }
            catch (Exception ex)
            {
                LoadIssues.Error(schema.Key, null, null, "解析失败: " + ex.Message, path);
                return;
            }
            var container = new RowDocument(schema, array, "__root__", path);
            table.Container = container;
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i] is not JsonObject element)
                    continue;
                string rowKey = MakeRowKey(element, schema.IdentityField, "row:" + i);
                if (table.Find(rowKey) != null)
                {
                    LoadIssues.Error(schema.Key, rowKey, schema.IdentityField, "数组行键重复", path);
                    container.LoadFailed = true;
                    continue;
                }
                table.Add(new RowDocument(schema, element, rowKey, path, container));
            }
        }

        private void IndexRow(TableData table, RowDocument row)
        {
            _rows[RowIndexKey(table.Schema.Key, row.RowKey)] = row;
            string? id = row.StringId;
            if (!string.IsNullOrEmpty(id))
                _ids[IdIndexKey(table.Schema.Key, id!)] = row;
            if (table.Schema.Key == "blocks" && row.Node != null)
            {
                long? blockId = JsonIO.Int64(row.Node, "block_id");
                if (blockId.HasValue && blockId.Value > 0 && blockId.Value <= int.MaxValue)
                    _blockIds.Add((int)blockId.Value);
            }
        }

        public TableData GetTable(string key)
        {
            return _tables.TryGetValue(key, out TableData? table)
                ? table
                : throw new KeyNotFoundException("未知表: " + key);
        }

        public TableData? TryGetTable(string key)
        {
            return _tables.TryGetValue(key, out TableData? table) ? table : null;
        }

        public RowDocument? FindRow(string tableKey, string rowKey)
        {
            lock (_gate)
            {
                if (_rows.TryGetValue(RowIndexKey(tableKey, rowKey), out RowDocument? row))
                    return row;
                return rowKey == "__root__" && _tables.TryGetValue(tableKey, out TableData? table)
                    ? table.Container
                    : null;
            }
        }

        public RowDocument? FindById(string tableKey, string id)
        {
            lock (_gate)
            {
                if (_ids.TryGetValue(IdIndexKey(tableKey, id), out RowDocument? row))
                    return row;
                if (_tables.TryGetValue(tableKey, out TableData? table) &&
                    table.Container?.StringId == id)
                    return table.Container;
                return null;
            }
        }

        public bool BlockIdExists(int blockId)
        {
            lock (_gate)
                return _blockIds.Contains(blockId);
        }

        public bool IdExists(string tableKey, string id) => FindById(tableKey, id) != null;

        public RowDocument CreateRow(string tableKey, string idSuffix, string? collectionKey = null,
            JsonObject? template = null)
        {
            lock (_gate)
            {
                EnsureWritable();
                TableData table = GetTable(tableKey);
                if (!table.Schema.SupportsCreate)
                    throw new InvalidOperationException($"表 {tableKey} 不允许新建行");
                return table.Schema.Kind switch
                {
                    TableKind.RowFile or TableKind.RowFileNoHandle => CreateFileRow(table, idSuffix, template),
                    TableKind.ArrayFile => CreateArrayRow(table, idSuffix, template),
                    TableKind.Aggregate => CreateAggregateRow(table, idSuffix, collectionKey, template),
                    _ => throw new InvalidOperationException($"表 {tableKey} 不支持新建行"),
                };
            }
        }

        private RowDocument CreateFileRow(TableData table, string idSuffix, JsonObject? template)
        {
            TableSchema schema = table.Schema;
            if (!IdGenerator.TryNormalizeSuffix(idSuffix, out string suffix, out string error))
                throw new InvalidOperationException(error);
            string id = IdGenerator.MakeId(schema.IdPrefix, suffix);
            if (IdExists(schema.Key, id))
                throw new InvalidOperationException("ID 已存在: " + id);

            long? handle = NextHandle(table);
            JsonObject obj = IdGenerator.CreateDefaultObject(schema, id, handle);
            ApplyTemplate(obj, template);
            obj["id"] = id;
            if (schema.Handle != HandleKind.None)
            {
                if (!handle.HasValue)
                    throw new InvalidOperationException("句柄已耗尽");
                obj["handle"] = handle.Value;
            }
            AssignSpecialIds(schema, table, obj);

            string fileName = IdGenerator.MakeFileName(schema, id);
            string path = Path.Combine(DataRoot, schema.Dir ?? schema.Key, fileName);
            string relative = Relative(path);
            if (File.Exists(path) && !_deletedFiles.Contains(relative, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("目标文件已存在: " + path);
            bool wasDeleted = _deletedFiles.Contains(relative, StringComparer.OrdinalIgnoreCase);
            _deletedFiles.RemoveAll(p => string.Equals(p, relative, StringComparison.OrdinalIgnoreCase));
            _deletedVersions.Remove(relative);
            if (wasDeleted && File.Exists(path))
                _recreatedPaths.Add(relative);
            var row = new RowDocument(schema, obj, id, path);
            table.Add(row);
            IndexRow(table, row);
            row.MarkDirty();
            TrackDoc(row);
            RebuildBlockIds();
            RaiseChanged();
            return row;
        }

        private RowDocument CreateArrayRow(TableData table, string idSuffix, JsonObject? template)
        {
            if (table.Container?.Array == null)
                throw new InvalidOperationException("数组根不可用");
            if (!IdGenerator.TryNormalizeSuffix(idSuffix, out string suffix, out string error))
                throw new InvalidOperationException(error);
            string id = IdGenerator.MakeId(table.Schema.IdPrefix, suffix);
            if (IdExists(table.Schema.Key, id))
                throw new InvalidOperationException("ID 已存在: " + id);
            JsonObject obj = IdGenerator.CreateDefaultObject(table.Schema, id, null);
            ApplyTemplate(obj, template);
            obj["id"] = id;
            table.Container.Array.Add(obj);
            var row = new RowDocument(table.Schema, obj, id, table.Container.FilePath, table.Container);
            table.Add(row);
            IndexRow(table, row);
            table.Container.MarkDirty();
            row.MarkDirty();
            TrackDoc(table.Container);
            RaiseChanged();
            return row;
        }

        private RowDocument CreateAggregateRow(TableData table, string idSuffix, string? collectionKey,
            JsonObject? template)
        {
            if (table.Container?.Node == null)
                throw new InvalidOperationException("聚合表根不可用");
            CollectionSchema? collection = collectionKey == null
                ? table.Schema.Collections.Count > 0 ? table.Schema.Collections[0] : null
                : table.Schema.Collection(collectionKey);
            if (collection == null)
                throw new InvalidOperationException("未知嵌套集合: " + collectionKey);
            if (!IdGenerator.TryNormalizeSuffix(idSuffix, out string suffix, out string error))
                throw new InvalidOperationException(error);
            string id = IdGenerator.MakeId(collection.IdPrefix, suffix);
            if (IdExists(table.Schema.Key, id))
                throw new InvalidOperationException("ID 已存在: " + id);

            string identity = collection.IdentityField;
            if (identity != "id")
            {
                // 非 id 标识的嵌套行（term/role/key）不允许用字符串 ID 新建；由调用方提供模板值。
                if (template == null || template[identity] == null)
                    throw new InvalidOperationException($"集合 {collection.Key} 需要提供 {identity}");
            }

            JsonObject obj = IdGenerator.CreateDefaultCollectionRow(collection, id);
            ApplyTemplate(obj, template);
            obj[identity] = identity == "id" ? id : template![identity]!.DeepClone();

            JsonNode? node = table.Container.Node[collection.Key];
            JsonArray array;
            if (node is JsonArray existing)
                array = existing;
            else
            {
                array = new JsonArray();
                table.Container.Node[collection.Key] = array;
            }
            string rowKey = MakeRowKey(obj, identity, collection.Key + ":" + array.Count);
            if (table.Find(rowKey) != null)
                throw new InvalidOperationException("嵌套行键已存在: " + rowKey);
            array.Add(obj);
            var row = new RowDocument(table.Schema, obj, rowKey, table.Container.FilePath, table.Container, collection.Key);
            table.Add(row);
            IndexRow(table, row);
            table.Container.MarkDirty();
            row.MarkDirty();
            TrackDoc(table.Container);
            RaiseChanged();
            return row;
        }

        private static void ApplyTemplate(JsonObject obj, JsonObject? template)
        {
            if (template == null)
                return;
            foreach (KeyValuePair<string, JsonNode?> pair in template)
            {
                if (pair.Key.Equals("id", StringComparison.Ordinal) ||
                    pair.Key.Equals("handle", StringComparison.Ordinal))
                    continue;
                obj[pair.Key] = pair.Value?.DeepClone();
            }
        }

        public bool DeleteRow(string tableKey, string rowKey)
        {
            lock (_gate)
            {
                EnsureWritable();
                TableData table = GetTable(tableKey);
                if (!table.Schema.SupportsDelete)
                    throw new InvalidOperationException($"表 {tableKey} 不允许删除行");
                RowDocument row = table.Find(rowKey) ?? throw new KeyNotFoundException("行不存在: " + rowKey);
                if (row.IsContainer)
                    throw new InvalidOperationException("不能删除表根对象");
                if (row.Container == null)
                {
                    if (row.FilePath != null && row.OriginalText.Length > 0)
                    {
                        string relative = Relative(row.FilePath);
                        _deletedFiles.Add(relative);
                        _deletedVersions[relative] = row.Version;
                        TrackDelete(relative);
                    }
                }
                else
                {
                    RemoveFromParent(row);
                    TrackDoc(row.Container);
                }
                table.Remove(row);
                row.Deleted = true;
                _rows.Remove(RowIndexKey(tableKey, rowKey));
                string? id = row.StringId;
                if (!string.IsNullOrEmpty(id))
                    _ids.Remove(IdIndexKey(tableKey, id!));
                if (tableKey == "blocks")
                    RebuildBlockIds();
                RaiseChanged();
                return true;
            }
        }

        private void RemoveFromParent(RowDocument row)
        {
            if (row.Container == null || row.Node == null)
                return;
            JsonArray? array = null;
            if (row.Container.Array != null)
                array = row.Container.Array;
            else if (row.Container.Node != null && row.CollectionKey != null &&
                     row.Container.Node[row.CollectionKey] is JsonArray nested)
                array = nested;
            if (array == null)
                return;
            for (int i = 0; i < array.Count; i++)
            {
                if (ReferenceEquals(array[i], row.Node))
                {
                    array.RemoveAt(i);
                    row.Container.MarkDirty();
                    return;
                }
            }
        }

        public RowDocument UpdateRow(string tableKey, string rowKey, JsonObject newObject)
        {
            lock (_gate)
            {
                EnsureWritable();
                TableData table = GetTable(tableKey);
                RowDocument row = table.Find(rowKey) ?? throw new KeyNotFoundException("行不存在: " + rowKey);
                if (row.Node == null)
                    throw new InvalidOperationException("容器行不能整体替换");
                string identity = IdentityFieldOf(table, row);
                row.Node.TryGetPropertyValue(identity, out JsonNode? oldIdentity);
                newObject.TryGetPropertyValue(identity, out JsonNode? newIdentity);
                if (!JsonNode.DeepEquals(oldIdentity, newIdentity))
                    throw new InvalidOperationException($"不允许修改 {identity}；请新建行后删除旧行");
                if (row.Container == null)
                {
                    if (row.IsContainer && table.Schema.Collections.Count > 0)
                        ApplyContainerFields(table.Schema, row.Node, newObject);
                    else
                        row.Node = newObject;
                }
                else
                {
                    ReplaceInParent(row, newObject);
                    row.Node = newObject;
                    row.Container.MarkDirty();
                }
                row.MarkDirty();
                TrackDoc(row.Container ?? row);
                if (tableKey == "blocks")
                    RebuildBlockIds();
                RaiseChanged();
                return row;
            }
        }

        /// <summary>行身份字段:嵌套行取所属集合的 IdentityField,其余取表的 IdentityField。</summary>
        private static string IdentityFieldOf(TableData table, RowDocument row)
        {
            if (row.Container != null && row.CollectionKey != null)
                foreach (CollectionSchema collection in table.Schema.Collections)
                    if (collection.Key == row.CollectionKey) return collection.IdentityField;
            return table.Schema.IdentityField;
        }

        /// <summary>
        /// 聚合根字段原地更新:保留嵌套集合的数组/对象引用,避免子行的 Node 指针
        /// 仍指向旧 root 后 ReplaceInParent/RemoveFromParent 找不到元素。
        /// 嵌套集合必须通过子行编辑;根级整体替换集合会破坏行绑定,直接拒绝。
        /// </summary>
        private static void ApplyContainerFields(TableSchema schema, JsonObject target, JsonObject incoming)
        {
            var collections = new HashSet<string>(
                schema.Collections.Select(c => c.Key), StringComparer.Ordinal);
            foreach (string key in target.Select(p => p.Key).ToList())
                if (!collections.Contains(key) && !incoming.ContainsKey(key))
                    target.Remove(key);
            foreach (KeyValuePair<string, JsonNode?> pair in incoming)
            {
                if (collections.Contains(pair.Key))
                {
                    target.TryGetPropertyValue(pair.Key, out JsonNode? old);
                    if (!JsonNode.DeepEquals(old, pair.Value))
                        throw new InvalidOperationException("聚合根不允许整体替换嵌套集合;请分别编辑子行");
                    continue;
                }
                target[pair.Key] = pair.Value?.DeepClone();
            }
        }

        private void ReplaceInParent(RowDocument row, JsonObject newObject)
        {
            JsonArray? array = row.Container?.Array;
            if (array == null && row.Container?.Node != null && row.CollectionKey != null &&
                row.Container.Node[row.CollectionKey] is JsonArray nested)
                array = nested;
            if (array == null)
                throw new InvalidOperationException("找不到父数组");
            for (int i = 0; i < array.Count; i++)
            {
                if (ReferenceEquals(array[i], row.Node))
                {
                    array[i] = newObject;
                    return;
                }
            }
            throw new InvalidOperationException("父数组中找不到该行");
        }

        /// <summary>重建某表的行索引（聚合/数组表导入后使用）。</summary>
        public void ReindexTable(TableData table)
        {
            lock (_gate)
            {
                string prefix = table.Schema.Key + "";
                foreach (string key in _rows.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                    _rows.Remove(key);
                foreach (string key in _ids.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                    _ids.Remove(key);
                if (table.Container != null)
                    IndexRow(table, table.Container);
                foreach (RowDocument row in table.Rows)
                    IndexRow(table, row);
                if (table.Schema.Key == "blocks")
                    RebuildBlockIds();
            }
        }

        public void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void RaiseExternalChanged()
        {
            ExternalChanged?.Invoke(this, EventArgs.Empty);
            RaiseChanged();
        }

        private void EnsureWritable()
        {
            if (ReadOnly)
                throw new InvalidOperationException("只读模式：请先打开数据编辑器");
        }

        private string Relative(string fullPath)
        {
            return Path.GetRelativePath(DataRoot, fullPath)
                .Replace(Path.DirectorySeparatorChar, '/');
        }

        private static string RowIndexKey(string table, string row) => table + "\u001f" + row;
        private static string IdIndexKey(string table, string id) => table + "\u001f" + id;

        public string? LocalizedName(RowDocument row)
        {
            string? id = row.StringId;
            if (row.Node != null)
            {
                string? direct = JsonIO.String(row.Node, "name");
                if (!string.IsNullOrWhiteSpace(direct))
                    return direct;
                string? title = JsonIO.String(row.Node, "title");
                if (!string.IsNullOrWhiteSpace(title))
                    return title;
            }
            string? nameKey = row.Node == null ? null : JsonIO.String(row.Node, "name_key");
            if (id == null && nameKey == null)
                return Localization.Resolve(row.RowKey, null);
            return Localization.Resolve(id, nameKey);
        }

        public string? IconPath(RowDocument row) => IconLocator.Resolve(DataRoot, row.Table, row);
    }
}
