using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace DataEditor.Core.Ipc
{
    /// <summary>MCP 侧命名管道客户端；一次一个请求。</summary>
    public sealed class IpcClient : IDisposable
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private NamedPipeClientStream? _pipe;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private string _token = string.Empty;

        public bool IsConnected => _pipe != null && _pipe.IsConnected;

        public async Task<bool> ConnectAsync(SessionInfo info, int timeoutMs = 1500)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                Dispose(); // 关闭旧连接,避免泄漏管道/读写器
                var pipe = new NamedPipeClientStream(".", info.PipeName, PipeDirection.InOut,
                    PipeOptions.Asynchronous);
                await pipe.ConnectAsync(timeoutMs).ConfigureAwait(false);
                _pipe = pipe;
                _token = info.Token;
                _reader = new StreamReader(pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
                _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                return true;
            }
            catch (Exception)
            {
                Dispose();
                return false;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<JsonNode?> InvokeAsync(string method, JsonObject? parameters,
            CancellationToken ct = default)
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_pipe == null || _reader == null || _writer == null)
                    throw new IpcException("未连接数据编辑器", "GUI_NOT_RUNNING");
                var request = new IpcRequest
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Method = method,
                    Params = parameters,
                    Token = _token,
                };
                await _writer.WriteLineAsync(IpcProtocol.Serialize(request).AsMemory(), ct).ConfigureAwait(false);
                string? line = await _reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line == null)
                    throw new IpcException("编辑器连接已断开", "GUI_DISCONNECTED");
                IpcResponse response = IpcProtocol.ParseResponse(line)
                    ?? throw new IpcException("无法解析编辑器响应", "BAD_RESPONSE");
                if (!string.Equals(response.Id, request.Id, StringComparison.Ordinal))
                {
                    Dispose();
                    throw new IpcException("响应 id 与请求不匹配", "BAD_RESPONSE");
                }
                if (!response.Ok)
                    throw new IpcException(response.Error ?? "未知错误", response.ErrorCode ?? "IPC_ERROR");
                return response.Result;
            }
            catch (OperationCanceledException)
            {
                Dispose();
                throw;
            }
            catch (IOException)
            {
                Dispose();
                throw;
            }
            finally
            {
                _gate.Release();
            }
        }

        public void Dispose()
        {
            try { _writer?.Dispose(); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            try { _reader?.Dispose(); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            try { _pipe?.Dispose(); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            _reader = null;
            _writer = null;
            _pipe = null;
        }
    }
}
