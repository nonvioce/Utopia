using System;
using Avalonia;
using DataEditor.App.Services;
using DataEditor.Core.Data;
using DataEditor.Core.Mcp;

namespace DataEditor.App
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            CommandLine cli = CommandLine.Parse(args);
            string dataRoot = AppPaths.FindDataRoot(cli.Data);
            string schemaPath = AppPaths.FindSchemaPath(cli.Schema, dataRoot);
            ContentStoreOptions options = ContentStoreOptions.Create(dataRoot, schemaPath, readOnly: cli.Mcp);

            if (cli.Mcp)
            {
                McpServerHost.RunAsync(options).GetAwaiter().GetResult();
                return 0;
            }
            if (cli.SelfTest)
                return SelfTest.Run(ContentStoreOptions.Create(dataRoot, schemaPath, readOnly: true));

            App.StoreOptions = ContentStoreOptions.Create(dataRoot, schemaPath, readOnly: false);
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
        }
    }
}
