using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DataEditor.Core.Blueprint;
using DataEditor.Core.Data;

namespace DataEditor.App.Views
{
    public sealed class BlockChoice
    {
        public BlockChoice(int blockId, string display)
        {
            BlockId = blockId;
            Display = display;
        }

        public int BlockId { get; }
        public string Display { get; }
    }

    public partial class BlueprintWindow : Window
    {
        private readonly ContentStore _store;
        private readonly RowDocument _row;
        private readonly Stack<JsonObject> _undo = new Stack<JsonObject>();
        private BlueprintModel _model = new BlueprintModel();
        private JsonObject? _savedJson;
        private bool _forceClose;

        public BlueprintWindow() : this(null!, null!)
        {
        }

        public BlueprintWindow(ContentStore store, RowDocument row)
        {
            _store = store;
            _row = row;
            InitializeComponent();
            if (store == null || row == null)
                return;
            _model = BlueprintModel.FromRow(row);
            _savedJson = row.CloneNode();
            Closing += OnWindowClosing;
            TownTitleCtl.Text = "城镇 " + _model.TownId + $"  @({_model.TownX},{_model.TownY})";
            CanvasCtl.Model = _model;
            CanvasCtl.BeforeMutation += (_, _) => PushUndo();
            CanvasCtl.SelectionChanged += (_, _) => UpdateSelectionText();
            FillBlocks();
            RefreshAll();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private ComboBox BlockBoxCtl => this.FindControl<ComboBox>("BlockBox")!;
        private TextBox RoleBoxCtl => this.FindControl<TextBox>("RoleBox")!;
        private TextBox DxBoxCtl => this.FindControl<TextBox>("DxBox")!;
        private TextBox DyBoxCtl => this.FindControl<TextBox>("DyBox")!;
        private DataEditor.App.Controls.BlueprintCanvas CanvasCtl =>
            this.FindControl<DataEditor.App.Controls.BlueprintCanvas>("Canvas")!;
        private TextBlock TownTitleCtl => this.FindControl<TextBlock>("TownTitle")!;
        private TextBlock SelectionTextCtl => this.FindControl<TextBlock>("SelectionText")!;
        private ListBox StockListCtl => this.FindControl<ListBox>("StockList")!;
        private TextBox StockItemBoxCtl => this.FindControl<TextBox>("StockItemBox")!;
        private TextBox StockCountBoxCtl => this.FindControl<TextBox>("StockCountBox")!;
        private TextBox ProduceBoxCtl => this.FindControl<TextBox>("ProduceBox")!;
        private TextBox SeedsBoxCtl => this.FindControl<TextBox>("SeedsBox")!;
        private TextBox SuppliesBoxCtl => this.FindControl<TextBox>("SuppliesBox")!;
        private TextBlock StatusTextCtl => this.FindControl<TextBlock>("StatusText")!;

        private void FillBlocks()
        {
            var choices = new List<BlockChoice>();
            foreach (RowDocument block in _store.GetTable("blocks").Rows)
            {
                if (block.Node == null)
                    continue;
                long? id = JsonIO.Int64(block.Node, "block_id");
                string? name = JsonIO.String(block.Node, "id");
                if (id.HasValue)
                    choices.Add(new BlockChoice((int)id.Value, $"#{id.Value} {name}"));
            }
            BlockBoxCtl.ItemsSource = choices;
            BlockBoxCtl.SelectedIndex = choices.Count > 0 ? 0 : -1;
        }

        private void PushUndo()
        {
            if (_row.Node != null)
                _undo.Push(_model.ToJson(_row.Node));
        }

        private void RefreshAll()
        {
            CanvasCtl.Model = _model;
            CanvasCtl.InvalidateVisual();
            StockListCtl.ItemsSource = null;
            StockListCtl.ItemsSource = _model.Stock;
            ProduceBoxCtl.Text = string.Join(", ", _model.Produce);
            SeedsBoxCtl.Text = string.Join(", ", _model.Seeds);
            SuppliesBoxCtl.Text = string.Join(", ", _model.Supplies);
            UpdateSelectionText();
        }

        private void UpdateSelectionText()
        {
            if (CanvasCtl.SelectedBuilding != null)
            {
                BlueprintBuilding b = CanvasCtl.SelectedBuilding;
                SelectionTextCtl.Text = $"选中建筑：block {b.Block} @({b.X},{b.Y}) {b.W}×{b.H}";
            }
            else if (CanvasCtl.SelectedNpc != null)
            {
                BlueprintNpc n = CanvasCtl.SelectedNpc;
                SelectionTextCtl.Text = $"选中 NPC：role {n.Role} @({n.Dx},{n.Dy}) name {n.Name}";
            }
            else
            {
                SelectionTextCtl.Text = "未选中对象；拖动建筑移动，拖右下角缩放。";
            }
        }

        private void OnAddBuilding(object? sender, RoutedEventArgs e)
        {
            if (BlockBoxCtl.SelectedItem is not BlockChoice choice)
            {
                StatusTextCtl.Text = "没有可用方块。";
                return;
            }
            CanvasCtl.SelectedBlockId = choice.BlockId;
            CanvasCtl.AddBuilding(choice.BlockId, 0, 0);
            RefreshAll();
        }

        private void OnAddNpc(object? sender, RoutedEventArgs e)
        {
            if (!TryInt(RoleBoxCtl.Text, out int role) || !TryInt(DxBoxCtl.Text, out int dx) ||
                !TryInt(DyBoxCtl.Text, out int dy))
            {
                StatusTextCtl.Text = "NPC role/dx/dy 必须是整数。";
                return;
            }
            CanvasCtl.AddNpc(role, dx, dy, 0);
            RefreshAll();
        }

        private static bool TryInt(string? text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private void OnDelete(object? sender, RoutedEventArgs e)
        {
            CanvasCtl.DeleteSelected();
            RefreshAll();
        }

        private void OnUndo(object? sender, RoutedEventArgs e)
        {
            if (_undo.Count == 0)
                return;
            JsonObject node = _undo.Pop();
            _store.UpdateRow(_row.TableKey, _row.RowKey, node);
            _model = BlueprintModel.FromRow(_row);
            RefreshAll();
            StatusTextCtl.Text = "已撤销一步";
        }

        private void OnAddStock(object? sender, RoutedEventArgs e)
        {
            string item = (StockItemBoxCtl.Text ?? "").Trim();
            if (item.Length == 0 || !TryInt(StockCountBoxCtl.Text, out int count))
            {
                StatusTextCtl.Text = "库存需要物品 ID 和整数数量。";
                return;
            }
            PushUndo();
            _model.Stock.Add(new BlueprintStock { Item = item, Count = count });
            RefreshAll();
        }

        private void OnRemoveStock(object? sender, RoutedEventArgs e)
        {
            if (StockListCtl.SelectedItem is not BlueprintStock stock)
                return;
            PushUndo();
            _model.Stock.Remove(stock);
            RefreshAll();
        }

        private async void OnSave(object? sender, RoutedEventArgs e)
        {
            if (_row.Node == null)
                return;
            // 先应用三个文本框,再做校验/差异/关闭守卫,避免编辑被静默丢弃或绕过校验。
            ApplyItemList(ProduceBoxCtl.Text, _model.Produce);
            ApplyItemList(SeedsBoxCtl.Text, _model.Seeds);
            ApplyItemList(SuppliesBoxCtl.Text, _model.Supplies);
            List<string> validation = _model.Validate();
            if (validation.Count > 0)
            {
                StatusTextCtl.Text = string.Join("；", validation);
                return;
            }
            PushUndo();
            JsonObject before = _row.CloneNode();
            JsonObject updated = _model.ToJson(_row.Node);
            _store.UpdateRow(_row.TableKey, _row.RowKey, updated);
            IReadOnlyList<FileChange> changes = _store.PreviewChanges();
            if (changes.Count > 0)
            {
                var diff = new DiffDialog(changes);
                bool confirm = await diff.ShowDialog<bool>(this);
                if (!confirm)
                {
                    _store.UpdateRow(_row.TableKey, _row.RowKey, before);
                    _model = BlueprintModel.FromRow(_row); // 丢弃已应用到 _model 的未确认修改
                    RefreshAll();
                    StatusTextCtl.Text = "已取消保存。";
                    return;
                }
            }
            SaveResult result = _store.Save();
            if (!result.Success)
            {
                _store.UpdateRow(_row.TableKey, _row.RowKey, before);
                _model = BlueprintModel.FromRow(_row);
                RefreshAll();
                StatusTextCtl.Text = "保存失败：" + result.Error;
                return;
            }
            _savedJson = _row.CloneNode();
            _undo.Clear();
            _model = BlueprintModel.FromRow(_row);
            RefreshAll();
            StatusTextCtl.Text = "已保存并校验通过。";
        }

        private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_forceClose || _row.Node == null || _savedJson == null)
                return;
            ApplyItemList(ProduceBoxCtl.Text, _model.Produce);
            ApplyItemList(SeedsBoxCtl.Text, _model.Seeds);
            ApplyItemList(SuppliesBoxCtl.Text, _model.Supplies);
            JsonObject current = _model.ToJson(_row.Node);
            if (string.Equals(current.ToJsonString(JsonIO.Options),
                    _savedJson.ToJsonString(JsonIO.Options), StringComparison.Ordinal))
                return;
            e.Cancel = true;
            bool close = await new ConfirmWindow("未保存蓝图", "蓝图有未保存修改，确定关闭并丢弃？")
                .ShowDialog<bool>(this);
            if (close)
            {
                _forceClose = true;
                Close();
            }
        }

        private static void ApplyItemList(string? text, List<string> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(text))
                return;
            foreach (string part in text.Split(new[] { ',', '，', ' ', '\n', '\r' },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                if (!target.Contains(part))
                    target.Add(part);
            }
        }

        private void OnClose(object? sender, RoutedEventArgs e) => Close();
    }
}
