using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DataEditor.Core.Ipc
{
    /// <summary>GUI 侧命名管道服务端；逐连接处理，token 固定时间比较。</summary>
    public sealed class IpcServer : IDisposable
    {
        private readonly Func<IpcRequest, Task<IpcResponse>> _handler;
        private readonly string _pipeName;
        private readonly string _token;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private Task? _loop;
        private int _disposed;

        public IpcServer(Func<IpcRequest, Task<IpcResponse>> handler, string pipeName, string token)
        {
            _handler = handler;
            _pipeName = pipeName;
            _token = token;
        }

        public void Start()
        {
            _loop ??= Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                NamedPipeServerStream? pipe = null;
                try
                {
                    PipeOptions options = PipeOptions.Asynchronous;
                    if (OperatingSystem.IsWindows())
                        options |= PipeOptions.CurrentUserOnly;
                    pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 4,
                        PipeTransmissionMode.Byte, options);
                    await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    await HandleAsync(pipe, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (IOException) when (!ct.IsCancellationRequested)
                {
                    await Task.Delay(100, ct).ConfigureAwait(false);
                }
                finally
                {
                    if (pipe != null)
                        await pipe.DisposeAsync().ConfigureAwait(false);
                }
            }
        }

        private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken ct)
        {
            var reader = new StreamReader(pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
            var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                await HandleRequestAsync(reader, writer, ct).ConfigureAwait(false);
            }
            finally
            {
                try { writer.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
                try { reader.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
            }
        }

        private async Task HandleRequestAsync(StreamReader reader, StreamWriter writer, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line == null)
                    return;
                IpcRequest? request = IpcProtocol.ParseRequest(line);
                if (request == null)
                {
                    await writer.WriteLineAsync(IpcProtocol.Serialize(
                        IpcResponse.Fail(string.Empty, "无法解析请求", "BAD_REQUEST"))).ConfigureAwait(false);
                    continue;
                }
                if (!TokenEquals(request.Token, _token))
                {
                    await writer.WriteLineAsync(IpcProtocol.Serialize(
                        IpcResponse.Fail(request.Id, "token 无效", "UNAUTHORIZED"))).ConfigureAwait(false);
                    continue;
                }
                IpcResponse response;
                try
                {
                    response = await _handler(request).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    response = IpcResponse.Fail(request.Id, ex.Message, "HANDLER_ERROR");
                }
                await writer.WriteLineAsync(IpcProtocol.Serialize(response)).ConfigureAwait(false);
            }
        }

        private static bool TokenEquals(string? provided, string expected)
        {
            if (string.IsNullOrEmpty(provided))
                return false;
            byte[] a = Encoding.UTF8.GetBytes(provided!);
            byte[] b = Encoding.UTF8.GetBytes(expected);
            return CryptographicOperations.FixedTimeEquals(a, b);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _cts.Cancel();
            bool completed;
            try { completed = _loop == null || _loop.Wait(TimeSpan.FromSeconds(2)); }
            catch (AggregateException) { completed = true; }
            // 循环未结束时不能释放 CTS:后台仍在用的 token 会抛 ObjectDisposedException。
            if (completed) _cts.Dispose();
        }
    }
}
