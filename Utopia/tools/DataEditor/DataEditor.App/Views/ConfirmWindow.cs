using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace DataEditor.App.Views
{
    /// <summary>是/否确认窗口；ShowDialog&lt;bool&gt; 返回结果。</summary>
    public sealed class ConfirmWindow : Window
    {
        public ConfirmWindow(string title, string message)
        {
            Title = title;
            Width = 480;
            Height = 200;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var text = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var yes = new Button { Content = "确定", Width = 88, IsDefault = true };
            var no = new Button { Content = "取消", Width = 88, IsCancel = true };
            yes.Click += (_, _) => Close(true);
            no.Click += (_, _) => Close(false);
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { no, yes },
            };
            var panel = new DockPanel { Margin = new Thickness(20) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            panel.Children.Add(buttons);
            panel.Children.Add(text);
            Content = panel;
        }

        public Task<bool> AskAsync(Window owner) => ShowDialog<bool>(owner);
    }
}
