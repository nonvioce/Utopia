using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DataEditor.Core.Data;
using DataEditor.Core.Ipc;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class IpcTests
    {
        [Fact]
        public async Task 管道_握手与读取工具()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            string pipe = "utopia-de-test-" + Guid.NewGuid().ToString("N");
            SessionInfo info = SessionInfo.Create(pipe, data.DataRoot);
            using var server = new IpcServer(new IpcHandler(store).HandleAsync, pipe, info.Token);
            server.Start();
            using var client = new IpcClient();
            Assert.True(await client.ConnectAsync(info));

            JsonNode? pong = await client.InvokeAsync("ping", null);
            Assert.True(pong!["pong"]!.GetValue<bool>());
            JsonNode? tables = await client.InvokeAsync("list_tables", null);
            Assert.True(tables!["ok"]!.GetValue<bool>());
            JsonNode? row = await client.InvokeAsync("get_row", new JsonObject
            {
                ["table"] = "items",
                ["row_key"] = "item:acorn",
            });
            Assert.Equal("item:acorn", row!["row"]!["id"]!.GetValue<string>());
        }

        [Fact]
        public async Task 管道_错误token被拒绝()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            string pipe = "utopia-de-test-" + Guid.NewGuid().ToString("N");
            SessionInfo info = SessionInfo.Create(pipe, data.DataRoot);
            using var server = new IpcServer(new IpcHandler(store).HandleAsync, pipe, info.Token);
            server.Start();
            var bad = new SessionInfo
            {
                PipeName = pipe,
                Token = "wrong",
                Pid = Environment.ProcessId,
                DataRoot = data.DataRoot,
            };
            using var client = new IpcClient();
            Assert.True(await client.ConnectAsync(bad));
            IpcException ex = await Assert.ThrowsAsync<IpcException>(
                () => client.InvokeAsync("ping", null));
            Assert.Equal("UNAUTHORIZED", ex.Code);
        }

        [Fact]
        public async Task 只读后端_写操作被拒绝()
        {
            using var data = new TestData();
            ContentStoreOptions options = ContentStoreOptions.Create(data.DataRoot, TestPaths.SchemaPath, true);
            var backend = new DataEditor.Core.Mcp.LocalMcpBackend(options);
            JsonNode? result = await backend.InvokeAsync("create_row", new JsonObject
            {
                ["table"] = "items",
                ["id_suffix"] = "should_not_exist",
            }, default);
            Assert.False(result!["ok"]!.GetValue<bool>());
            Assert.Equal("GUI_NOT_RUNNING", result["code"]!.GetValue<string>());
        }
    }
}
