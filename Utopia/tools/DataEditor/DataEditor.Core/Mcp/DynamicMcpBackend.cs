using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DataEditor.Core.Data;
using DataEditor.Core.Ipc;

namespace DataEditor.Core.Mcp
{
    /// <summary>每次调用前检查 GUI 会话：同 DataRoot 才连；GUI 后启动/重启可自动切换。</summary>
    public sealed class DynamicMcpBackend : IMcpBackend, IDisposable
    {
        private readonly ContentStoreOptions _options;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private IMcpBackend? _current;
        private IpcClient? _client;
        private LocalMcpBackend? _local;

        public DynamicMcpBackend(ContentStoreOptions options)
        {
            _options = options;
        }

        public bool CanWrite => _current is IpcMcpBackend;

        public async Task<JsonNode?> InvokeAsync(string method, JsonObject? parameters, CancellationToken ct)
        {
            await EnsureBackendAsync(ct).ConfigureAwait(false);
            try
            {
                return await _current!.InvokeAsync(method, parameters, ct).ConfigureAwait(false);
            }
            catch (IpcException ex) when (_current is IpcMcpBackend &&
                                          (ex.Code == "GUI_DISCONNECTED" || ex.Code == "BAD_RESPONSE"))
            {
                Disconnect();
                await EnsureBackendAsync(ct).ConfigureAwait(false);
                return await _current!.InvokeAsync(method, parameters, ct).ConfigureAwait(false);
            }
        }

        private async Task EnsureBackendAsync(CancellationToken ct)
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                SessionInfo? session = SessionFile.Read();
                bool matches = session != null && session.IsGuiAlive() &&
                               DataRootEquals(session.DataRoot, _options.DataRoot);
                if (!matches)
                {
                    if (_current is LocalMcpBackend)
                        return;
                    Disconnect();
                    _local ??= new LocalMcpBackend(ContentStoreOptions.Create(
                        _options.DataRoot, _options.SchemaPath, readOnly: true),
                        session != null && !matches ? "DATA_ROOT_MISMATCH" : "GUI_NOT_RUNNING");
                    _current = _local;
                    return;
                }
                if (_client?.IsConnected == true && _current is IpcMcpBackend)
                    return;
                Disconnect();
                var client = new IpcClient();
                if (await client.ConnectAsync(session!).ConfigureAwait(false))
                {
                    _client = client;
                    _current = new IpcMcpBackend(client);
                }
                else
                {
                    client.Dispose();
                    _local ??= new LocalMcpBackend(ContentStoreOptions.Create(
                        _options.DataRoot, _options.SchemaPath, readOnly: true));
                    _current = _local;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        private void Disconnect()
        {
            if (_current is IpcMcpBackend backend)
                backend.Dispose();
            _client?.Dispose();
            _client = null;
            _current = null;
        }

        public static bool DataRootEquals(string? a, string? b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
                return false;
            string left = Path.GetFullPath(a!).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string right = Path.GetFullPath(b!).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(left, right,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        public void Dispose()
        {
            Disconnect();
            _gate.Dispose();
        }
    }
}
