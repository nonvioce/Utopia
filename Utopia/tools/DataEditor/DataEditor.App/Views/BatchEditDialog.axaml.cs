using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DataEditor.Core.Schema;

namespace DataEditor.App.Views
{
    public sealed class BatchFieldChoice
    {
        public BatchFieldChoice(FieldSchema field)
        {
            Field = field;
        }

        public FieldSchema Field { get; }
        public string Display => Field.Label + "  (" + Field.Key + ")";
    }

    public sealed class BatchEditResult
    {
        public string FieldKey { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
    }

    public partial class BatchEditDialog : Window
    {
        public BatchEditDialog() : this(new List<FieldSchema>(), 0)
        {
        }

        public BatchEditDialog(IReadOnlyList<FieldSchema> fields, int rowCount)
        {
            InitializeComponent();
            CountTextCtl.Text = $"将修改 {rowCount} 行；只修改这一字段，其余字段保持不变。";
            var choices = new List<BatchFieldChoice>();
            foreach (FieldSchema field in fields)
                choices.Add(new BatchFieldChoice(field));
            FieldBoxCtl.ItemsSource = choices;
            if (choices.Count > 0)
                FieldBoxCtl.SelectedIndex = 0;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private TextBlock CountTextCtl => this.FindControl<TextBlock>("CountText")!;
        private ComboBox FieldBoxCtl => this.FindControl<ComboBox>("FieldBox")!;
        private TextBox ValueBoxCtl => this.FindControl<TextBox>("ValueBox")!;
        private TextBlock ErrorTextCtl => this.FindControl<TextBlock>("ErrorText")!;

        private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

        private void OnApply(object? sender, RoutedEventArgs e)
        {
            if (FieldBoxCtl.SelectedItem is not BatchFieldChoice choice)
            {
                ErrorTextCtl.Text = "请选择字段";
                return;
            }
            Close(new BatchEditResult
            {
                FieldKey = choice.Field.Key,
                Text = ValueBoxCtl.Text ?? string.Empty,
            });
        }
    }
}
