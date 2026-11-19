using System;
using System.Threading.Tasks;
using DataEditor.Core.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DataEditor.Core.Mcp
{
    /// <summary>`--mcp` 入口：stdio → 命名管道 → GUI；GUI 未启动/不同 data 根时只读。</summary>
    public static class McpServerHost
    {
        public static async Task RunAsync(ContentStoreOptions options)
        {
            var backend = new DynamicMcpBackend(options);
            var builder = Host.CreateApplicationBuilder(Array.Empty<string>());
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(console =>
                console.LogToStandardErrorThreshold = LogLevel.Trace);

            builder.Services.AddSingleton<IMcpBackend>(backend);
            builder.Services.AddSingleton<McpToolService>();
            builder.Services.AddMcpServer()
                .WithStdioServerTransport()
                .WithToolsFromAssembly(typeof(McpToolService).Assembly);
            await builder.Build().RunAsync().ConfigureAwait(false);
        }
    }
}
