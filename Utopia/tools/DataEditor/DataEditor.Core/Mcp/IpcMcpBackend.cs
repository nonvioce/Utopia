using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DataEditor.Core.Ipc;

namespace DataEditor.Core.Mcp
{
    /// <summary>GUI 运行时，所有工具调用转发给 GUI（GUI 是唯一写者）。</summary>
    public sealed class IpcMcpBackend : IMcpBackend, IDisposable
    {
        private readonly IpcClient _client;

        public IpcMcpBackend(IpcClient client)
        {
            _client = client;
        }

        public bool CanWrite => true;

        public Task<JsonNode?> InvokeAsync(string method, JsonObject? parameters, CancellationToken ct)
        {
            return _client.InvokeAsync(method, parameters, ct);
        }

        public void Dispose() => _client.Dispose();
    }
}
