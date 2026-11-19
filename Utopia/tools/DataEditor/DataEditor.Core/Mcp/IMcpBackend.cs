using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace DataEditor.Core.Mcp
{
    /// <summary>MCP 工具的后端：GUI 在运行时走 IPC，否则走只读本地库。</summary>
    public interface IMcpBackend
    {
        bool CanWrite { get; }
        Task<JsonNode?> InvokeAsync(string method, JsonObject? parameters, CancellationToken ct);
    }
}
