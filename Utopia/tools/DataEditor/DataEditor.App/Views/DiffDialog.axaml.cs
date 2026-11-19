using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DataEditor.Core.Data;

namespace DataEditor.App.Views
{
    public partial class DiffDialog : Window
    {
        private readonly IReadOnlyList<FileChange> _changes;

        public DiffDialog() : this(new List<FileChange>())
        {
        }

        public DiffDialog(IReadOnlyList<FileChange> changes)
        {
            _changes = changes;
            InitializeComponent();
            SummaryTextCtl.Text = $"共 {changes.Count} 个文件将被修改。保存前会再次运行 Schema + ContentDB 校验，并自动备份。";
            FileListCtl.ItemsSource = changes;
            FileListCtl.SelectedIndex = changes.Count > 0 ? 0 : -1;
            if (changes.Count > 0)
                ShowChange(changes[0]);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private TextBlock SummaryTextCtl => this.FindControl<TextBlock>("SummaryText")!;
        private ListBox FileListCtl => this.FindControl<ListBox>("FileList")!;
        private TextBox BeforeBoxCtl => this.FindControl<TextBox>("BeforeBox")!;
        private TextBox AfterBoxCtl => this.FindControl<TextBox>("AfterBox")!;

        private void OnFileChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (FileListCtl.SelectedItem is FileChange change)
                ShowChange(change);
        }

        private void ShowChange(FileChange change)
        {
            BeforeBoxCtl.Text = change.Before;
            AfterBoxCtl.Text = change.Deleted ? "(删除该文件)" : change.After;
        }

        private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

        private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);
    }
}
