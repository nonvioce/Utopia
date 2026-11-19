using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DataEditor.App;
using DataEditor.App.ViewModels;
using DataEditor.Core.Data;
using DataEditor.Core.Ipc;
using DataEditor.Core.Schema;

namespace DataEditor.App.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainWindowViewModel _vm;
        private IpcServer? _ipc;
        private SessionInfo? _session;
        private bool _forceClose;

        public MainWindow() : this(App.StoreOptions)
        {
        }

        public MainWindow(ContentStoreOptions options)
        {
            InitializeComponent();
            _vm = new MainWindowViewModel(options);
            DataContext = _vm;
            Opened += (_, _) => StartIpc();
            Closing += OnClosing;
            Closed += (_, _) => StopIpc();
            KeyDown += OnKeyDown;
            IssueListControl!.DoubleTapped += OnIssueDoubleTapped;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private ListBox? IssueListControl => this.FindControl<ListBox>("IssueList");
        private Expander? IssueExpanderControl => this.FindControl<Expander>("IssueExpander");
        private DataGrid? RowGridControl => this.FindControl<DataGrid>("RowGrid");

        private void StartIpc()
        {
            StopIpc();
            string pipeName = "utopia-data-editor-" + SafeName(Environment.UserName);
            SessionInfo info = SessionInfo.Create(pipeName, _vm.DataRoot);
            var handler = new IpcHandler(_vm.Store);
            _ipc = new IpcServer(request => InvokeOnUiAsync(handler, request), pipeName, info.Token);
            _session = info;
            try
            {
                _ipc.Start();
                SessionFile.Write(info);
            }
            catch
            {
                StopIpc(); // 释放服务器并删除可能残留的 session 文件
                throw;
            }
        }

        private static Task<IpcResponse> InvokeOnUiAsync(IpcHandler handler, IpcRequest request)
        {
            if (Dispatcher.UIThread.CheckAccess())
                return handler.HandleAsync(request);
            var completion = new TaskCompletionSource<IpcResponse>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    try { completion.TrySetResult(await handler.HandleAsync(request)); }
                    catch (Exception ex) { completion.TrySetException(ex); }
                });
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
            // 窗口关闭/调度器停止时 Post 可能永不被执行,不能让管道客户端无限等待。
            return completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        private void StopIpc()
        {
            _ipc?.Dispose();
            _ipc = null;
            if (_session != null)
            {
                SessionFile.Delete();
                _session = null;
            }
        }

        private static string SafeName(string name)
        {
            var builder = new StringBuilder();
            foreach (char ch in name)
                builder.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '-');
            return builder.ToString();
        }

        private async void OnClosing(object? sender, WindowClosingEventArgs e)
        {
            CommitFocusedEdit();
            if (_forceClose || !_vm.IsDirty)
                return;
            e.Cancel = true;
            bool close = await new ConfirmWindow("未保存修改", "当前有未保存的修改，确定关闭并丢弃？")
                .ShowDialog<bool>(this);
            if (close)
            {
                _forceClose = true;
                Close();
            }
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if ((e.KeyModifiers & KeyModifiers.Control) == 0)
                return;
            switch (e.Key)
            {
                case Key.Z:
                    _vm.Undo();
                    e.Handled = true;
                    break;
                case Key.Y:
                    _vm.Redo();
                    e.Handled = true;
                    break;
                case Key.S:
                    CommitFocusedEdit();
                    _ = SaveWithPreviewAsync();
                    e.Handled = true;
                    break;
            }
        }

        private async void OnNewRow(object? sender, RoutedEventArgs e)
        {
            if (_vm.SelectedTable == null)
                return;
            TableSchema schema = _vm.SelectedTable.Table.Schema;
            if (!schema.SupportsCreate)
            {
                await ShowMessage("该表不支持新建行。");
                return;
            }
            var dialog = new NewRowDialog(schema, _vm.Store);
            NewRowResult? result = await dialog.ShowDialog<NewRowResult?>(this);
            if (result == null)
                return;
            try
            {
                _vm.CreateRow(result.Suffix, result.Collection, result.Template);
            }
            catch (Exception ex)
            {
                await ShowMessage("新建失败：" + ex.Message);
            }
        }

        private async void OnDeleteRow(object? sender, RoutedEventArgs e)
        {
            if (!_vm.CanDeleteSelectedRow || _vm.SelectedRow == null)
                return;
            bool confirm = await new ConfirmWindow("删除行",
                $"删除 {_vm.SelectedRow.Row.RowKey}？删除后会随下一次保存写入磁盘，句柄不会回收。")
                .ShowDialog<bool>(this);
            if (!confirm)
                return;
            try
            {
                _vm.DeleteSelected();
            }
            catch (Exception ex)
            {
                await ShowMessage("删除失败：" + ex.Message);
            }
        }

        private async void OnBatchEdit(object? sender, RoutedEventArgs e)
        {
            if (_vm.SelectedRow == null || _vm.SelectedTable == null)
                return;
            var selected = RowGridControl?.SelectedItems?.OfType<RowItemViewModel>().ToList()
                           ?? new List<RowItemViewModel>();
            if (selected.Count == 0 && _vm.SelectedRow != null)
                selected.Add(_vm.SelectedRow);
            if (selected.Count == 0)
                return;
            List<FieldSchema> fields = _vm.FieldsFor(_vm.SelectedTable.Table.Schema, selected[0].Row)
                .Where(f => f.Key != "id" && f.Key != "handle").ToList();
            var dialog = new BatchEditDialog(fields, selected.Count);
            BatchEditResult? result = await dialog.ShowDialog<BatchEditResult?>(this);
            if (result == null)
                return;
            IReadOnlyList<string> errors = _vm.BatchSet(selected, result.FieldKey, result.Text);
            if (errors.Count > 0)
                await ShowMessage(string.Join(Environment.NewLine, errors));
        }

        private void OnUndo(object? sender, RoutedEventArgs e) => _vm.Undo();

        private void OnRedo(object? sender, RoutedEventArgs e) => _vm.Redo();

        private async void OnValidate(object? sender, RoutedEventArgs e)
        {
            CommitFocusedEdit();
            _vm.Validate();
            IssueExpanderControl!.IsExpanded = true;
            if (_vm.Issues.Count == 0)
                await ShowMessage("校验通过。");
        }

        private async void OnSave(object? sender, RoutedEventArgs e)
        {
            CommitFocusedEdit();
            await SaveWithPreviewAsync();
        }

        private void CommitFocusedEdit()
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }

        private async Task SaveWithPreviewAsync()
        {
            IReadOnlyList<FileChange> changes = _vm.Store.PreviewChanges();
            if (changes.Count > 0)
            {
                var diff = new DiffDialog(changes);
                bool confirm = await diff.ShowDialog<bool>(this);
                if (!confirm)
                    return;
            }
            SaveResult result = _vm.Save();
            if (!result.Success)
            {
                IssueExpanderControl!.IsExpanded = true;
                await ShowMessage("保存失败：\n" + result.Error);
            }
        }

        private async void OnReload(object? sender, RoutedEventArgs e)
        {
            if (_vm.IsDirty)
            {
                bool confirm = await new ConfirmWindow("重新加载",
                    "重新从磁盘加载会丢弃当前未保存的修改，确定继续？").ShowDialog<bool>(this);
                if (!confirm)
                    return;
            }
            StopIpc();
            try
            {
                _vm.Reload();
            }
            catch (Exception ex)
            {
                await ShowMessage("重新加载失败：" + ex.Message);
            }
            finally
            {
                StartIpc(); // Reload 失败也必须把 IPC 恢复
            }
        }

        private async void OnBlueprint(object? sender, RoutedEventArgs e)
        {
            if (!_vm.CanOpenBlueprint || _vm.SelectedRow == null)
            {
                await ShowMessage("请先在 towns 表选择一行城镇。");
                return;
            }
            var window = new BlueprintWindow(_vm.Store, _vm.SelectedRow.Row);
            await window.ShowDialog(this);
            _vm.RefreshAll();
        }

        private async void OnOpenDataFolder(object? sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _vm.DataRoot,
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                await ShowMessage("打开目录失败：" + ex.Message);
            }
        }

        private void OnIssueDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (IssueListControl?.SelectedItem is not ValidationIssue issue)
                return;
            TableItemViewModel? table = _vm.Tables.FirstOrDefault(t => t.Key == issue.TableKey);
            if (table == null)
                return;
            _vm.SelectedTable = table;
            if (issue.RowKey == null)
                return;
            RowItemViewModel? row = _vm.Rows.FirstOrDefault(r => r.Row.RowKey == issue.RowKey);
            if (row != null)
                _vm.SelectedRow = row;
        }

        private Task ShowMessage(string text)
        {
            var window = MessageWindow.Create(text);
            return window.ShowDialog(this);
        }
    }
}
