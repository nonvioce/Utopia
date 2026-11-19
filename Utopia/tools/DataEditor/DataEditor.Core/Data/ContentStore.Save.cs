using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;
using DataEditor.Core.Validation;
using SimCore.Content;

namespace DataEditor.Core.Data
{
    public sealed partial class ContentStore
    {
        private sealed class SavePlan
        {
            public Dictionary<string, string> Writes { get; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<string> Deletes { get; } = new List<string>();
            public List<RowDocument> WrittenDocs { get; } = new List<RowDocument>();
            public Dictionary<string, string> Expected { get; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public ValidationReport ValidateSchema(string? tableKey = null, string? rowKey = null)
        {
            lock (_gate)
            {
                tableKey = Normalize(tableKey);
                rowKey = Normalize(rowKey);
                if (tableKey == null)
                    return SchemaValidator.ValidateAll(this);
                TableData table = GetTable(tableKey);
                if (rowKey == null)
                    return SchemaValidator.ValidateTable(this, table);
                RowDocument row = table.Find(rowKey) ?? throw new KeyNotFoundException("行不存在: " + rowKey);
                var report = new ValidationReport();
                if (row.CollectionKey != null)
                {
                    CollectionSchema? collection = table.Schema.Collection(row.CollectionKey);
                    if (collection != null)
                        SchemaValidator.ValidateCollectionRow(this, table.Schema, collection, row, report);
                    else
                        SchemaValidator.ValidateRow(this, table, row, report);
                }
                else
                {
                    SchemaValidator.ValidateRow(this, table, row, report);
                }
                return report;
            }
        }

        public ValidationReport ValidateWithSim(string? tableKey = null, string? rowKey = null)
        {
            lock (_gate)
            {
                ValidationReport report = ValidateSchema(tableKey, rowKey);
                if (report.HasErrors || Options.SkipSimValidation)
                    return report;
                SavePlan plan = BuildPlan(trackedOnly: false);
                MergeSimErrors(plan, report);
                return report;
            }
        }

        public IReadOnlyList<FileChange> PreviewChanges()
        {
            lock (_gate)
            {
                SavePlan plan = BuildPlan(trackedOnly: false);
                var changes = new List<FileChange>();
                foreach (KeyValuePair<string, string> pair in plan.Writes)
                {
                    string path = Path.Combine(DataRoot, pair.Key);
                    string before = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                    if (!string.Equals(before, pair.Value, StringComparison.Ordinal))
                        changes.Add(new FileChange(pair.Key, before, pair.Value, deleted: false));
                }
                foreach (string deleted in plan.Deletes)
                {
                    string path = Path.Combine(DataRoot, deleted);
                    string before = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                    changes.Add(new FileChange(deleted, before, string.Empty, deleted: true));
                }
                return changes;
            }
        }

        public SaveResult Save()
        {
            lock (_gate)
            {
                EnsureWritable();
                SavePlan plan = BuildPlan(trackedOnly: false);
                return SavePlanInternal(plan, external: false);
            }
        }

        /// <summary>MCP 单次写操作：只保存本次被触达的文件，不带上 GUI 未保存修改。</summary>
        public SaveResult SaveTracked()
        {
            lock (_gate)
            {
                EnsureWritable();
                SavePlan plan = BuildPlan(trackedOnly: true);
                SaveResult result = SavePlanInternal(plan, external: true);
                if (result.Success)
                    ClearTracking();
                return result;
            }
        }

        public void BeginTrack()
        {
            lock (_gate)
            {
                _tracking = true;
                _trackedPaths.Clear();
                _trackedDeletes.Clear();
            }
        }

        public void ClearTracking()
        {
            lock (_gate)
            {
                _tracking = false;
                _trackedPaths.Clear();
                _trackedDeletes.Clear();
            }
        }

        public void TrackPath(string relative)
        {
            lock (_gate)
            {
                if (_tracking) _trackedPaths.Add(relative);
            }
        }

        public void TrackDelete(string relative)
        {
            lock (_gate)
            {
                if (!_tracking) return;
                _trackedPaths.Add(relative);
                _trackedDeletes.Add(relative);
            }
        }

        public void TrackDoc(RowDocument doc)
        {
            lock (_gate)
            {
                if (!_tracking || doc.FilePath == null) return;
                _trackedPaths.Add(Relative(doc.FilePath));
            }
        }

        private bool IsIdentityField(string tableKey, string? field)
        {
            if (string.IsNullOrEmpty(field)) return false;
            TableData? table = TryGetTable(tableKey);
            if (table == null) return false;
            if (table.Schema.IdentityField == field) return true;
            foreach (CollectionSchema collection in table.Schema.Collections)
                if (collection.IdentityField == field) return true;
            return false;
        }

        private SaveResult SavePlanInternal(SavePlan plan, bool external)
        {
            ValidationReport all = SchemaValidator.ValidateAll(this);
            var writtenPaths = new HashSet<string>(plan.Writes.Keys, StringComparer.OrdinalIgnoreCase);
            var writtenKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (RowDocument doc in plan.WrittenDocs)
                writtenKeys.Add(RowIndexKey(doc.TableKey, doc.RowKey));
            var report = new ValidationReport();
            foreach (ValidationIssue issue in all.Issues)
            {
                bool identityField = issue.Field == "handle" || issue.Field == "id"
                                     || IsIdentityField(issue.TableKey, issue.Field);
                bool touchesWritten = issue.RowKey != null
                                      && writtenKeys.Contains(RowIndexKey(issue.TableKey, issue.RowKey));
                if (!touchesWritten && issue.FilePath != null)
                {
                    string rel = Path.IsPathRooted(issue.FilePath)
                        ? Relative(issue.FilePath) : issue.FilePath.Replace('\\', '/');
                    touchesWritten = writtenPaths.Contains(rel);
                }
                if (issue.RowKey == null || identityField || touchesWritten)
                    report.Add(issue);
            }
            foreach (RowDocument doc in plan.WrittenDocs)
            {
                if (doc.LoadFailed)
                    report.Error(doc.TableKey, doc.RowKey, null,
                        "该文件加载失败，请先修复或重新加载，禁止覆盖。");
            }
            if (report.HasErrors)
                return SaveResult.Fail("Schema 校验失败，未写入任何文件。", report);
            if (plan.Writes.Count == 0 && plan.Deletes.Count == 0)
                return SaveResult.Ok(null, Array.Empty<string>(), Array.Empty<string>(), report);

            if (!Options.SkipSimValidation)
            {
                MergeSimErrors(plan, report);
                if (report.HasErrors)
                    return SaveResult.Fail("SimCore content-validate 失败，未写入任何文件。", report);
            }

            CheckExternalChanges(plan, report);
            if (report.HasErrors)
                return SaveResult.Fail("检测到外部文件变化，未写入任何文件。", report);

            if (string.IsNullOrWhiteSpace(Options.BackupRoot))
                return SaveResult.Fail("未配置备份目录，拒绝写入。", report);

            var backups = new BackupService(Options.BackupRoot!);
            string backupDir;
            try
            {
                backupDir = AtomicWriter.Apply(DataRoot, ToFileWrites(plan), plan.Deletes, backups);
            }
            catch (Exception ex)
            {
                report.Error("save", null, null, "原子写入失败: " + ex.Message);
                return SaveResult.Fail("写入失败，已尽力回滚。", report);
            }

            foreach (RowDocument doc in plan.WrittenDocs)
            {
                doc.MarkClean();
                if (doc.FilePath == null)
                    continue;
                foreach (TableData table in _tables.Values)
                {
                    foreach (RowDocument row in table.Rows)
                    {
                        if (row.FilePath == doc.FilePath)
                            row.MarkDirty(false);
                    }
                }
            }
            foreach (string deleted in plan.Deletes)
            {
                _deletedFiles.RemoveAll(p => string.Equals(p, deleted, StringComparison.OrdinalIgnoreCase));
                _deletedVersions.Remove(deleted);
            }
            _recreatedPaths.Clear();
            if (external)
                RaiseExternalChanged();
            else
                RaiseChanged();
            return SaveResult.Ok(backupDir, new List<string>(plan.Writes.Keys),
                new List<string>(plan.Deletes), report);
        }

        private static string? Normalize(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static List<FileWrite> ToFileWrites(SavePlan plan)
        {
            var writes = new List<FileWrite>();
            foreach (KeyValuePair<string, string> pair in plan.Writes)
                writes.Add(new FileWrite(pair.Key, pair.Value));
            return writes;
        }

        private SavePlan BuildPlan(bool trackedOnly)
        {
            var plan = new SavePlan();
            if (trackedOnly)
            {
                foreach (string path in _trackedPaths)
                {
                    RowDocument? doc = FindDocByPath(path);
                    if (doc != null && doc.IsDirty)
                        AddWrite(plan, doc);
                }
                foreach (string path in _trackedDeletes)
                {
                    if (_deletedFiles.Contains(path, StringComparer.OrdinalIgnoreCase))
                        AddDelete(plan, path);
                }
                RemoveWriteDeleteOverlap(plan);
                return plan;
            }
            foreach (TableData table in _tables.Values)
            {
                if (table.Container != null && IsContainerFile(table) && table.Container.IsDirty)
                    AddWrite(plan, table.Container);
                foreach (RowDocument row in table.Rows)
                {
                    if (row.Container == null && row.IsDirty)
                        AddWrite(plan, row);
                }
            }
            foreach (string deleted in _deletedFiles)
                AddDelete(plan, deleted);
            RemoveWriteDeleteOverlap(plan);
            return plan;
        }

        private void AddDelete(SavePlan plan, string relative)
        {
            if (plan.Writes.ContainsKey(relative))
                return;
            if (!plan.Deletes.Contains(relative, StringComparer.OrdinalIgnoreCase))
                plan.Deletes.Add(relative);
            if (_deletedVersions.TryGetValue(relative, out string? version))
                plan.Expected[relative] = version;
            else
            {
                RowDocument? doc = FindDocByPath(relative);
                if (doc != null)
                    plan.Expected[relative] = doc.Version;
            }
        }

        private static void RemoveWriteDeleteOverlap(SavePlan plan)
        {
            for (int i = plan.Deletes.Count - 1; i >= 0; i--)
            {
                if (plan.Writes.ContainsKey(plan.Deletes[i]))
                    plan.Deletes.RemoveAt(i);
            }
        }

        private RowDocument? FindDocByPath(string relative)
        {
            foreach (TableData table in _tables.Values)
            {
                if (table.Container?.FilePath != null && Relative(table.Container.FilePath) == relative)
                    return table.Container;
                foreach (RowDocument row in table.Rows)
                {
                    if (row.Container == null && row.FilePath != null && Relative(row.FilePath) == relative)
                        return row;
                }
            }
            return null;
        }

        private static bool IsContainerFile(TableData table)
        {
            return table.Schema.Kind == TableKind.Aggregate ||
                   table.Schema.Kind == TableKind.ArrayFile ||
                   table.Schema.Kind == TableKind.Singleton ||
                   table.Schema.Kind == TableKind.SingletonVariant ||
                   table.Schema.Kind == TableKind.RootReference;
        }

        private void AddWrite(SavePlan plan, RowDocument doc)
        {
            if (doc.FilePath == null || doc.RootNode == null)
                return;
            string relative = Relative(doc.FilePath);
            plan.Writes[relative] = JsonIO.ToText(doc.RootNode);
            if (!plan.Expected.ContainsKey(relative))
                plan.Expected[relative] = doc.Version;
            if (!plan.WrittenDocs.Contains(doc))
                plan.WrittenDocs.Add(doc);
        }

        private void CheckExternalChanges(SavePlan plan, ValidationReport report)
        {
            foreach (string relative in plan.Writes.Keys.Concat(plan.Deletes))
            {
                string path = Path.Combine(DataRoot, relative);
                string current = File.Exists(path) ? JsonIO.StableHash(File.ReadAllText(path)) : string.Empty;
                string expected = plan.Expected.TryGetValue(relative, out string? value) ? value ?? "" : "";
                if (current == expected)
                    continue;
                if (expected.Length == 0 && current.Length == 0)
                    continue;
                if (plan.Deletes.Contains(relative, StringComparer.OrdinalIgnoreCase) && current.Length == 0)
                    continue;
                if (expected.Length == 0 && _recreatedPaths.Contains(relative))
                    continue;
                report.Error("save", null, null,
                    $"文件已被外部修改，请重新加载: {relative}");
            }
        }

        private void MergeSimErrors(SavePlan plan, ValidationReport report)
        {
            string temp = Path.Combine(Path.GetTempPath(), "UtopiaDataEditor",
                "validate-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyDataToTemp(temp, plan);
                ContentDB db = ContentDB.Load(temp);
                foreach (string error in db.Errors)
                {
                    (string table, string? row) = LocateError(error);
                    report.Error(table, row, null, error);
                }
            }
            catch (Exception ex)
            {
                report.Error("simcore", null, null, "SimCore 校验异常: " + ex.Message);
            }
            finally
            {
                TryDelete(temp);
            }
        }

        private (string Table, string? Row) LocateError(string error)
        {
            foreach (TableData table in _tables.Values)
            {
                foreach (RowDocument row in table.Rows)
                {
                    string? id = row.StringId;
                    if (!string.IsNullOrEmpty(id) && error.Contains(id!, StringComparison.Ordinal))
                        return (table.Schema.Key, row.RowKey);
                }
                if (table.Container?.StringId != null && error.Contains(table.Container.StringId, StringComparison.Ordinal))
                    return (table.Schema.Key, "__root__");
            }
            return ("simcore", null);
        }

        private void CopyDataToTemp(string temp, SavePlan plan)
        {
            Directory.CreateDirectory(temp);
            foreach (string file in Directory.EnumerateFiles(DataRoot, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(DataRoot, file);
                if (relative.StartsWith(".backups" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue;
                string target = Path.Combine(temp, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
            foreach (string deleted in plan.Deletes)
            {
                string target = Path.Combine(temp, deleted);
                if (File.Exists(target))
                    File.Delete(target);
            }
            foreach (KeyValuePair<string, string> pair in plan.Writes)
            {
                string target = Path.Combine(temp, pair.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, pair.Value);
            }
        }

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>导出整表 JSON：行表为数组，聚合表为原结构。</summary>
        public JsonNode ExportTable(string tableKey)
        {
            lock (_gate)
            {
                TableData table = GetTable(tableKey);
                if (table.Schema.Kind == TableKind.Aggregate ||
                    table.Schema.Kind == TableKind.Singleton ||
                    table.Schema.Kind == TableKind.SingletonVariant ||
                    table.Schema.Kind == TableKind.RootReference)
                    return table.Container?.RootNode?.DeepClone() ?? new JsonObject();
                if (table.Schema.Kind == TableKind.ArrayFile)
                {
                    var array = new JsonArray();
                    foreach (RowDocument row in table.Rows)
                    {
                        if (row.Node != null)
                            array.Add(row.Node.DeepClone());
                    }
                    return array;
                }
                var rows = new JsonArray();
                foreach (RowDocument row in table.Rows)
                {
                    if (row.Node != null)
                        rows.Add(row.Node.DeepClone());
                }
                return rows;
            }
        }

        public string? RelativePathOf(RowDocument row)
        {
            return row.FilePath == null ? null : Relative(row.FilePath);
        }
    }
}
