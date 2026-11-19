using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.App.ViewModels
{
    public sealed partial class MainWindowViewModel : ObservableObject
    {
        private readonly ContentStoreOptions _options;
        private readonly List<TableItemViewModel> _allTables = new List<TableItemViewModel>();
        private readonly List<RowItemViewModel> _allRows = new List<RowItemViewModel>();
        private ContentStore _store;
        private ContentOperations _operations;
        private TableItemViewModel? _selectedTable;
        private RowItemViewModel? _selectedRow;
        private string _searchText = string.Empty;
        private string _tableSearchText = string.Empty;
        private string _statusText = string.Empty;

        public MainWindowViewModel(ContentStoreOptions options)
        {
            _options = options;
            _store = ContentStore.Load(options);
            _operations = new ContentOperations(_store);
            _store.ExternalChanged += OnExternalChanged;
            BuildTables();
            StatusText = $"已加载 {Tables.Count} 张表，数据目录 {_store.DataRoot}";
            foreach (ValidationIssue issue in _store.LoadIssues.Issues)
                Issues.Add(issue);
            if (Tables.Count > 0)
                SelectedTable = Tables.FirstOrDefault(t => t.Key == "items") ?? Tables[0];
        }

        public ObservableCollection<TableItemViewModel> Tables { get; } = new ObservableCollection<TableItemViewModel>();
        public ObservableCollection<RowItemViewModel> Rows { get; } = new ObservableCollection<RowItemViewModel>();
        public ObservableCollection<FieldEditorViewModel> Fields { get; } = new ObservableCollection<FieldEditorViewModel>();
        public ObservableCollection<ValidationIssue> Issues { get; } = new ObservableCollection<ValidationIssue>();

        public ContentStore Store => _store;
        public ContentOperations Operations => _operations;
        public ContentStoreOptions Options => _options;

        public string DataRoot => _store.DataRoot;

        public TableItemViewModel? SelectedTable
        {
            get => _selectedTable;
            set
            {
                if (!SetProperty(ref _selectedTable, value))
                    return;
                RefreshRows();
                OnPropertyChanged(nameof(SelectedTableTitle));
            }
        }

        public RowItemViewModel? SelectedRow
        {
            get => _selectedRow;
            set
            {
                if (!SetProperty(ref _selectedRow, value))
                    return;
                BuildFields();
                OnPropertyChanged(nameof(SelectedRowHeader));
                OnPropertyChanged(nameof(SelectedRowLocalizedName));
                OnPropertyChanged(nameof(SelectedRowIcon));
                OnPropertyChanged(nameof(SelectedRowHandle));
                OnPropertyChanged(nameof(SelectedRowHandleText));
                OnPropertyChanged(nameof(SelectedRowFile));
                OnPropertyChanged(nameof(CanDeleteSelectedRow));
                OnPropertyChanged(nameof(CanOpenBlueprint));
            }
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                    ApplyRowFilter();
            }
        }

        public string TableSearchText
        {
            get => _tableSearchText;
            set
            {
                if (SetProperty(ref _tableSearchText, value))
                    ApplyTableFilter();
            }
        }

        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        public string SelectedTableTitle =>
            _selectedTable == null ? "" : $"{_selectedTable.DisplayName}（{_allRows.Count} 行）";

        public string SelectedRowHeader => _selectedRow?.Header ?? "未选择行";
        public string SelectedRowLocalizedName => _selectedRow?.LocalizedName ?? "";
        public string? SelectedRowFile => _selectedRow?.File;
        public string? SelectedRowHandle => _selectedRow?.Handle;
        public string SelectedRowHandleText =>
            string.IsNullOrEmpty(_selectedRow?.Handle) ? "" : "句柄：" + _selectedRow!.Handle;
        public Bitmap? SelectedRowIcon => _selectedRow?.Icon;
        public bool CanDeleteSelectedRow =>
            _selectedRow != null && !_selectedRow.Row.IsContainer &&
            _selectedTable?.Table.Schema.SupportsDelete == true;
        public bool CanOpenBlueprint => _selectedRow != null && _selectedTable?.Key == "towns";

        public bool IsDirty => _store.HasDirty;

        public string WindowTitle =>
            (_store == null ? "数据编辑器" : $"Utopia 数据编辑器 - {Path.GetFileName(_store.DataRoot)}") +
            (IsDirty ? " *" : "");

        private void BuildTables()
        {
            _allTables.Clear();
            foreach (TableSchema schema in _store.Schema.Tables)
            {
                TableData? table = _store.TryGetTable(schema.Key);
                if (table != null)
                    _allTables.Add(new TableItemViewModel(table));
            }
            ApplyTableFilter();
        }

        private void ApplyTableFilter()
        {
            string? selectedKey = _selectedTable?.Key;
            Tables.Clear();
            foreach (TableItemViewModel table in _allTables)
            {
                if (string.IsNullOrWhiteSpace(_tableSearchText) ||
                    table.DisplayName.Contains(_tableSearchText, StringComparison.OrdinalIgnoreCase) ||
                    table.Key.Contains(_tableSearchText, StringComparison.OrdinalIgnoreCase))
                    Tables.Add(table);
            }
            if (selectedKey != null)
            {
                TableItemViewModel? restored = Tables.FirstOrDefault(t => t.Key == selectedKey);
                if (restored != null)
                    SelectedTable = restored;
                else if (Tables.Count > 0)
                    SelectedTable = Tables[0];
            }
            else if (_selectedTable == null && Tables.Count > 0)
            {
                SelectedTable = Tables[0];
            }
        }

        private void RefreshRows()
        {
            string? previousKey = _selectedRow?.Row.RowKey;
            foreach (RowItemViewModel old in _allRows) old.Dispose(); // 释放旧图标位图
            _allRows.Clear();
            if (_selectedTable != null)
            {
                TableData table = _selectedTable.Table;
                if (table.Schema.Kind == TableKind.Aggregate && table.Container != null)
                    _allRows.Add(new RowItemViewModel(_store, table.Container));
                foreach (RowDocument row in table.Rows)
                    _allRows.Add(new RowItemViewModel(_store, row));
            }
            ApplyRowFilter();
            if (previousKey != null)
            {
                RowItemViewModel? restored = _allRows.FirstOrDefault(r => r.Row.RowKey == previousKey);
                if (restored != null)
                    SelectedRow = restored;
            }
            OnPropertyChanged(nameof(SelectedTableTitle));
        }

        private void ApplyRowFilter()
        {
            string? selectedKey = _selectedRow?.Row.RowKey;
            Rows.Clear();
            foreach (RowItemViewModel row in _allRows)
            {
                if (Matches(row))
                    Rows.Add(row);
            }
            if (selectedKey != null)
            {
                RowItemViewModel? restored = Rows.FirstOrDefault(r => r.Row.RowKey == selectedKey);
                SelectedRow = restored ?? (Rows.Count > 0 ? Rows[0] : null);
            }
            else if (Rows.Count > 0 && _selectedRow == null)
            {
                SelectedRow = Rows[0];
            }
        }

        private bool Matches(RowItemViewModel row)
        {
            if (string.IsNullOrWhiteSpace(_searchText))
                return true;
            string text = row.Id + " " + row.LocalizedName + " " + row.File;
            if (text.Contains(_searchText, StringComparison.OrdinalIgnoreCase))
                return true;
            return row.Row.Node?.ToJsonString().Contains(_searchText, StringComparison.OrdinalIgnoreCase) == true;
        }

        private void BuildFields()
        {
            Fields.Clear();
            if (_selectedRow == null || _selectedTable == null)
                return;
            RowDocument row = _selectedRow.Row;
            List<FieldSchema> fields = FieldsFor(_selectedTable.Table.Schema, row);
            string identity = IdentityField(_selectedTable.Table.Schema, row);
            foreach (FieldSchema field in fields)
            {
                if (field.Key == "id" || field.Key == "handle" || field.Key == identity)
                    continue;
                List<string> enumOptions = new List<string>(_store.Schema.EnumValues(field.EnumRef));
                List<string> refOptions = RefOptions(field);
                var editor = new FieldEditorViewModel(_store, row, field, enumOptions, refOptions,
                    r => PushUndo(r), OnFieldChanged);
                Fields.Add(editor);
            }
            OnPropertyChanged(nameof(SelectedRowHeader));
        }

        public static string IdentityField(TableSchema table, RowDocument row)
        {
            if (row.CollectionKey != null)
            {
                CollectionSchema? collection = table.Collection(row.CollectionKey);
                if (collection != null)
                    return collection.IdentityField;
            }
            return table.IdentityField;
        }

        public List<FieldSchema> FieldsFor(TableSchema table, RowDocument row)
        {
            var fields = new List<FieldSchema>();
            string identity = IdentityField(table, row);
            if (row.CollectionKey != null)
            {
                CollectionSchema? collection = table.Collection(row.CollectionKey);
                if (collection != null)
                    return collection.Fields
                        .Where(f => f.Key != identity && f.Key != "handle" && f.Key != "id")
                        .ToList();
            }
            fields.AddRange(table.Fields);
            if (table.Variants.Count > 0 && row.Node != null)
            {
                string? id = JsonIO.String(row.Node, "id");
                if (id != null && table.Variants.TryGetValue(id, out List<FieldSchema>? variant))
                {
                    foreach (FieldSchema field in variant)
                    {
                        if (!fields.Any(f => f.Key == field.Key))
                            fields.Add(field);
                    }
                }
            }
            return fields.Where(f => f.Key != identity && f.Key != "handle" && f.Key != "id").ToList();
        }

        public List<string> RefOptions(FieldSchema field)
        {
            var options = new List<string> { "" };
            if (string.IsNullOrEmpty(field.RefTable))
                return options;
            TableData? target = _store.TryGetTable(field.RefTable!);
            if (target == null)
                return options;
            foreach (RowDocument row in target.Rows)
            {
                string? id = row.StringId;
                if (!string.IsNullOrEmpty(id) && !options.Contains(id!))
                    options.Add(id!);
            }
            return options;
        }

        private void OnExternalChanged(object? sender, EventArgs e)
        {
            RefreshAll();
            StatusText = "数据编辑器已被 MCP 更新";
        }

        public void RefreshAll()
        {
            foreach (TableItemViewModel table in _allTables)
                table.Refresh();
            RefreshRows();
            BuildFields();
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(WindowTitle));
        }
    }
}
