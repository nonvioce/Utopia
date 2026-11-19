using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.App.Views
{
    public sealed class NewRowResult
    {
        public string Suffix { get; init; } = string.Empty;
        public string? Collection { get; init; }
        public JsonObject? Template { get; init; }
    }

    public partial class NewRowDialog : Window
    {
        private readonly TableSchema _table;
        private readonly ContentStore? _store;
        private readonly List<CollectionSchema> _collections;

        public NewRowDialog() : this(new TableSchema(), null)
        {
        }

        public NewRowDialog(TableSchema table, ContentStore? store = null)
        {
            _table = table;
            _store = store;
            _collections = new List<CollectionSchema>(table.Collections);
            InitializeComponent();
            Title = "新建 " + table.DisplayName;
            DataContext = new
            {
                TableTitle = table.DisplayName + " · " + table.Key,
                HasCollections = _collections.Count > 1,
                NeedsIdentity = false,
                IdentityLabel = "标识值",
            };
            CollectionBoxCtl.ItemsSource = _collections;
            if (_collections.Count > 0)
                CollectionBoxCtl.SelectedIndex = 0;
            UpdatePreview();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private ComboBox CollectionBoxCtl => this.FindControl<ComboBox>("CollectionBox")!;
        private TextBox SuffixBoxCtl => this.FindControl<TextBox>("SuffixBox")!;
        private TextBox IdentityBoxCtl => this.FindControl<TextBox>("IdentityBox")!;
        private Grid IdentityRowCtl => this.FindControl<Grid>("IdentityRow")!;
        private TextBlock PreviewTextCtl => this.FindControl<TextBlock>("PreviewText")!;
        private TextBlock ErrorTextCtl => this.FindControl<TextBlock>("ErrorText")!;

        private void OnCollectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void OnSuffixChanged(object? sender, TextChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            CollectionSchema? collection = CollectionBoxCtl.SelectedItem as CollectionSchema;
            string prefix = collection?.IdPrefix ?? _table.IdPrefix ?? "";
            string suffix = SuffixBoxCtl.Text?.Trim().ToLowerInvariant() ?? "";
            string id = prefix + suffix;
            string identity = collection?.IdentityField ?? _table.IdentityField;
            bool needsIdentity = identity != "id";
            IdentityRowCtl.IsVisible = needsIdentity;
            string handle = _table.Handle == HandleKind.None ? "" : "，句柄自动分配在表末尾";
            PreviewTextCtl.Text = suffix.Length == 0
                ? "输入 ID 后缀后显示预览。"
                : $"ID：{id}\n文件：{FileNameFor(collection, id)}{handle}" +
                  (needsIdentity ? $"\n嵌套标识：{identity}" : "");
        }

        private string FileNameFor(CollectionSchema? collection, string id)
        {
            if (collection != null || _table.Kind == TableKind.ArrayFile)
                return "(嵌套在 " + _table.FilePath + ")";
            string suffix = id;
            if (!string.IsNullOrEmpty(_table.IdPrefix) && id.StartsWith(_table.IdPrefix, StringComparison.Ordinal))
                suffix = id.Substring(_table.IdPrefix!.Length);
            return _table.FileName.Replace("{idSuffix}", suffix, StringComparison.Ordinal)
                .Replace("{id}", id, StringComparison.Ordinal);
        }

        private void OnCancel(object? sender, RoutedEventArgs e)
        {
            Close(null);
        }

        private void OnCreate(object? sender, RoutedEventArgs e)
        {
            CollectionSchema? collection = CollectionBoxCtl.SelectedItem as CollectionSchema;
            string suffix = SuffixBoxCtl.Text?.Trim().ToLowerInvariant() ?? "";
            string identity = collection?.IdentityField ?? _table.IdentityField;
            if (!IdGenerator.TryNormalizeSuffix(suffix, out suffix, out string suffixError))
            {
                ErrorTextCtl.Text = suffixError;
                return;
            }
            string id = (collection?.IdPrefix ?? _table.IdPrefix ?? "") + suffix;
            if (_store != null && _store.IdExists(_table.Key, id))
            {
                ErrorTextCtl.Text = "ID 已存在: " + id;
                return;
            }
            if (_store != null && collection == null && _table.Kind != TableKind.ArrayFile)
            {
                string fileName = IdGenerator.MakeFileName(_table, id);
                string path = System.IO.Path.Combine(_store.DataRoot, _table.Dir ?? _table.Key, fileName);
                if (System.IO.File.Exists(path))
                {
                    ErrorTextCtl.Text = "目标文件已存在: " + fileName;
                    return;
                }
            }
            JsonObject? template = null;
            if (identity != "id")
            {
                string value = IdentityBoxCtl.Text?.Trim() ?? "";
                if (value.Length == 0)
                {
                    ErrorTextCtl.Text = "请填写 " + identity + " 的值";
                    return;
                }
                template = new JsonObject();
                if (long.TryParse(value, out long number) && IsNumericIdentity(collection, identity))
                    template[identity] = number;
                else
                    template[identity] = value;
            }
            Close(new NewRowResult
            {
                Suffix = suffix,
                Collection = collection?.Key,
                Template = template,
            });
        }

        private static bool IsNumericIdentity(CollectionSchema? collection, string identity)
        {
            if (collection == null)
                return false;
            foreach (FieldSchema field in collection.Fields)
            {
                if (field.Key == identity)
                    return field.Type == FieldType.Int;
            }
            return false;
        }
    }
}
