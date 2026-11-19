using System;
using System.Collections.Generic;
using System.Linq;
using DataEditor.App.Services;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;
using DataEditor.Core.Validation;

namespace DataEditor.App.ViewModels
{
    public sealed partial class MainWindowViewModel
    {
        private sealed class UndoEntry
        {
            public UndoEntry(string table, string row, System.Text.Json.Nodes.JsonObject node,
                string? group = null)
            {
                Table = table;
                Row = row;
                Node = node;
                Group = group;
            }

            public string Table { get; }
            public string Row { get; }
            public System.Text.Json.Nodes.JsonObject Node { get; }
            public string? Group { get; }
        }

        private readonly Stack<UndoEntry> _undo = new Stack<UndoEntry>();
        private readonly Stack<UndoEntry> _redo = new Stack<UndoEntry>();
        private bool _suppressUndo;

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        private void PushUndo(RowDocument row, string? group = null)
        {
            if (_suppressUndo || row.Node == null)
                return;
            _undo.Push(new UndoEntry(row.TableKey, row.RowKey, row.CloneNode(), group));
            if (_undo.Count > 100)
            {
                UndoEntry[] entries = _undo.ToArray();
                _undo.Clear();
                for (int i = 99; i >= 0; i--)
                    _undo.Push(entries[i]);
            }
            _redo.Clear();
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        }

        private void OnFieldChanged()
        {
            _store.RaiseChanged();
            if (_selectedRow != null)
                _selectedRow.Refresh();
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(WindowTitle));
            StatusText = "已修改，未保存";
        }

        public void Undo() => RestoreGroup(_undo, _redo, "已撤销");

        public void Redo() => RestoreGroup(_redo, _undo, "已重做");

        private void RestoreGroup(Stack<UndoEntry> from, Stack<UndoEntry> to, string status)
        {
            if (from.Count == 0)
                return;
            int toCount = to.Count;
            var popped = new List<UndoEntry>();
            try
            {
                UndoEntry first = from.Pop();
                popped.Add(first);
                string? group = first.Group;
                ApplyUndo(first, to);
                if (group != null)
                {
                    while (from.Count > 0 && from.Peek().Group == group)
                    {
                        UndoEntry entry = from.Pop();
                        popped.Add(entry);
                        ApplyUndo(entry, to);
                    }
                }
            }
            catch
            {
                // 底层 UpdateRow 失败:恢复两侧栈,避免撤销/重做历史被半提交破坏。
                while (to.Count > toCount) to.Pop();
                for (int i = popped.Count - 1; i >= 0; i--) from.Push(popped[i]);
                throw;
            }
            RefreshAll();
            StatusText = status;
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        }

        private void ApplyUndo(UndoEntry entry, Stack<UndoEntry> to)
        {
            RowDocument? row = _store.FindRow(entry.Table, entry.Row);
            if (row?.Node == null)
                return;
            System.Text.Json.Nodes.JsonObject current = row.CloneNode();
            _suppressUndo = true;
            try
            {
                _store.UpdateRow(entry.Table, entry.Row, entry.Node);
            }
            finally
            {
                _suppressUndo = false;
            }
            // 只有底层更新成功后才提交反向记录
            to.Push(new UndoEntry(entry.Table, entry.Row, current, entry.Group));
        }

        private void ClearUndoHistory()
        {
            _undo.Clear();
            _redo.Clear();
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        }

        public RowDocument CreateRow(string idSuffix, string? collection, System.Text.Json.Nodes.JsonObject? template)
        {
            if (_selectedTable == null)
                throw new InvalidOperationException("请先选择一张表");
            RowDocument row = _store.CreateRow(_selectedTable.Key, idSuffix, collection, template);
            ClearUndoHistory();
            RefreshAll();
            RowItemViewModel? item = _allRows.FirstOrDefault(r => r.Row.RowKey == row.RowKey);
            if (item != null)
                SelectedRow = item;
            StatusText = "已新建 " + row.RowKey + "，保存后写入磁盘";
            return row;
        }

        public bool DeleteSelected()
        {
            if (_selectedRow == null || _selectedTable == null)
                return false;
            string rowKey = _selectedRow.Row.RowKey;
            _store.DeleteRow(_selectedTable.Key, rowKey);
            ClearUndoHistory();
            RefreshAll();
            StatusText = "已删除 " + rowKey + "，保存后写入磁盘";
            return true;
        }

        public IReadOnlyList<string> BatchSet(IEnumerable<RowItemViewModel> rows, string fieldKey, string text)
        {
            var errors = new List<string>();
            string group = Guid.NewGuid().ToString("N");
            foreach (RowItemViewModel item in rows)
            {
                RowDocument row = item.Row;
                if (row.Node == null)
                    continue;
                FieldSchema? field = FieldsFor(row.Table, row).FirstOrDefault(f => f.Key == fieldKey);
                if (field == null)
                {
                    errors.Add($"{row.RowKey}: 该行没有字段 {fieldKey}");
                    continue;
                }
                try
                {
                    System.Text.Json.Nodes.JsonObject updated = row.CloneNode();
                    FieldValueCodec.SetText(updated, field, text); // 解析失败时不能先污染 undo 栈
                    PushUndo(row, group);
                    try
                    {
                        _store.UpdateRow(row.TableKey, row.RowKey, updated);
                    }
                    catch
                    {
                        _undo.Pop(); // 回滚刚压入的快照
                        throw;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{row.RowKey}: {ex.Message}");
                }
            }
            RefreshAll();
            StatusText = errors.Count == 0 ? "批量修改完成" : "批量修改有 " + errors.Count + " 个错误";
            return errors;
        }

        public ValidationReport Validate()
        {
            ValidationReport report = _store.ValidateWithSim();
            Issues.Clear();
            foreach (ValidationIssue issue in report.Issues)
                Issues.Add(issue);
            StatusText = report.HasErrors
                ? $"校验失败：{report.Issues.Count(i => i.IsError)} 个错误"
                : "校验通过";
            return report;
        }

        public SaveResult Save()
        {
            SaveResult result = _store.Save();
            if (result.Report != null)
            {
                Issues.Clear();
                foreach (ValidationIssue issue in result.Report.Issues)
                    Issues.Add(issue);
            }
            if (!result.Success)
            {
                StatusText = "保存失败：" + result.Error;
                return result;
            }
            RefreshAll();
            StatusText = result.WrittenFiles.Count == 0 && result.DeletedFiles.Count == 0
                ? "没有需要保存的修改"
                : $"已保存 {result.WrittenFiles.Count} 个文件" +
                  (result.DeletedFiles.Count > 0 ? $"，删除 {result.DeletedFiles.Count} 个" : "");
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(WindowTitle));
            return result;
        }

        public void Reload()
        {
            string? tableKey = _selectedTable?.Key;
            _store.ExternalChanged -= OnExternalChanged;
            _store = ContentStore.Load(_options);
            _operations = new ContentOperations(_store);
            _store.ExternalChanged += OnExternalChanged;
            _undo.Clear();
            _redo.Clear();
            Issues.Clear();
            foreach (ValidationIssue issue in _store.LoadIssues.Issues)
                Issues.Add(issue);
            BuildTables();
            SelectedTable = Tables.FirstOrDefault(t => t.Key == tableKey) ?? Tables.FirstOrDefault();
            RefreshAll();
            StatusText = "已从磁盘重新加载";
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(WindowTitle));
        }
    }
}
