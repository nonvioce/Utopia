using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DataEditor.App.Views;
using DataEditor.Core.Data;
using DataEditor.Core.Ipc;

namespace DataEditor.App
{
    public partial class App : Application
    {
        public static ContentStoreOptions StoreOptions { get; set; } = new ContentStoreOptions();
        private SingleInstanceLock? _lock;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                _lock = SingleInstanceLock.TryAcquire();
                if (_lock == null)
                {
                    desktop.MainWindow = MessageWindow.Create("已有一个数据编辑器实例在运行。\r\n请先关闭它，或通过 MCP 连接现有实例。");
                }
                else
                {
                    desktop.MainWindow = new MainWindow(StoreOptions);
                }
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    /// <summary>无 XAML 的简单提示窗口。</summary>
    internal sealed class MessageWindow : Window
    {
        public static MessageWindow Create(string text)
        {
            return new MessageWindow
            {
                Title = "数据编辑器",
                Width = 520,
                Height = 180,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new TextBlock
                {
                    Text = text,
                    Margin = new Thickness(24),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 16,
                },
            };
        }
    }
}
