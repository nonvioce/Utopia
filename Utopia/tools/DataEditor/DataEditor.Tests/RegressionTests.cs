using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DataEditor.App.ViewModels;
using DataEditor.Core.Blueprint;
using DataEditor.Core.Data;
using DataEditor.Core.Ipc;
using DataEditor.Core.Mcp;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class RegressionTests
    {
        [Fact]
        public void 删除后重建同ID_保存不删除新文件()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            store.CreateRow("items", "phoenix");
            Assert.True(store.Save().Success);
            Assert.True(store.DeleteRow("items", "item:phoenix"));
            Assert.True(store.Save().Success);
            Assert.True(store.HasDirty == false);

            store.CreateRow("items", "phoenix");
            SaveResult result = store.Save();
            Assert.True(result.Success, result.Error);
            string path = Path.Combine(data.DataRoot, "items", "phoenix.json");
            Assert.True(File.Exists(path));
            Assert.Equal("item:phoenix", JsonIO.String(JsonIO.ParseObject(File.ReadAllText(path)), "id"));
            ContentStore reloaded = ContentStore.Load(data.Options);
            Assert.NotNull(reloaded.FindById("items", "item:phoenix"));
        }

        [Fact]
        public void 替换导入_保留物品句柄()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            var items = (JsonArray)ops.ExportTable("items")["content"]!.DeepClone();
            long before = JsonIO.Int64(((JsonObject)items.First(n => n!["id"]!.GetValue<string>() == "item:acorn")!), "handle")!.Value;

            JsonObject imported = ops.ImportTable("items", items.ToJsonString(), "replace", true);
            Assert.True(imported["ok"]!.GetValue<bool>());
            Assert.True(store.Save().Success);
            ContentStore reloaded = ContentStore.Load(data.Options);
            long after = JsonIO.Int64(reloaded.FindById("items", "item:acorn")!.Node!, "handle")!.Value;
            Assert.Equal(before, after);
        }

        [Fact]
        public void 替换导入_保留方块ID()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            var blocks = (JsonArray)ops.ExportTable("blocks")["content"]!.DeepClone();
            var first = (JsonObject)blocks[0]!;
            string blockId = JsonIO.String(first, "id")!;
            long before = JsonIO.Int64(first, "block_id")!.Value;
            JsonObject imported = ops.ImportTable("blocks", blocks.ToJsonString(), "replace", true);
            Assert.True(imported["ok"]!.GetValue<bool>());
            Assert.True(store.Save().Success);
            ContentStore reloaded = ContentStore.Load(data.Options);
            long after = JsonIO.Int64(reloaded.FindById("blocks", blockId)!.Node!, "block_id")!.Value;
            Assert.Equal(before, after);
        }

        [Fact]
        public void Validate_无参与仅表_可用()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            Assert.True(ops.Validate("", "")["ok"]!.GetValue<bool>());
            Assert.True(ops.Validate("items", "")["ok"]!.GetValue<bool>());
        }

        [Fact]
        public void DataRoot比较_同路径为真_不同为假()
        {
            using var data = new TestData();
            Assert.True(DynamicMcpBackend.DataRootEquals(data.DataRoot, Path.GetFullPath(data.DataRoot)));
            Assert.False(DynamicMcpBackend.DataRootEquals(data.DataRoot, Path.Combine(data.Root, "other")));
        }

        [Fact]
        public void 外部修改文件_保存被拒绝()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument row = store.FindById("items", "item:acorn")!;
            JsonObject updated = row.CloneNode();
            updated["price_base"] = "123";
            store.UpdateRow("items", row.RowKey, updated);
            string path = Path.Combine(data.DataRoot, "items", "acorn.json");
            File.AppendAllText(path, "\n// external\n");
            SaveResult result = store.Save();
            Assert.False(result.Success);
            Assert.Contains("外部文件变化", result.Error ?? "");
        }

        [Fact]
        public void 聚合表导入_替换后row_key为term形式()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            var content = new JsonObject
            {
                ["id"] = "market:terms",
                ["terms"] = new JsonArray
                {
                    new JsonObject { ["term"] = 0, ["demand_mult"] = "1.0" },
                    new JsonObject { ["term"] = 1, ["demand_mult"] = "1.1" },
                },
            };
            JsonObject result = ops.ImportTable("market", content.ToJsonString(), "replace", true);
            Assert.True(result["ok"]!.GetValue<bool>());
            Assert.NotNull(store.GetTable("market").Find("term:0"));
            Assert.NotNull(store.GetTable("market").Find("term:1"));
            Assert.True(store.Save().Success);
        }

        [Fact]
        public void 删除最高句柄后_新行不复用且跨重载保持()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            long max = store.GetTable("items").Rows.Max(r => JsonIO.Int64(r.Node!, "handle") ?? 0);
            RowDocument first = store.CreateRow("items", "watermark_a");
            long firstHandle = long.Parse(first.HandleText!);
            Assert.True(firstHandle > max);
            Assert.True(store.Save().Success);
            Assert.True(store.DeleteRow("items", "item:watermark_a"));
            Assert.True(store.Save().Success);

            ContentStore reloaded = ContentStore.Load(data.Options);
            RowDocument second = reloaded.CreateRow("items", "watermark_b");
            Assert.True(long.Parse(second.HandleText!) > firstHandle);
        }

        [Fact]
        public void 批量修改_一次撤销全部回退()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            var rows = vm.Rows.Take(2).ToList();
            var original = rows.Select(r => JsonIO.String(r.Row.Node!, "price_base")).ToList();
            var errors = vm.BatchSet(rows, "price_base", "9");
            Assert.Empty(errors);
            Assert.All(rows, r => Assert.Equal("9", JsonIO.String(r.Row.Node!, "price_base")));
            vm.Undo();
            for (int i = 0; i < rows.Count; i++)
                Assert.Equal(original[i], JsonIO.String(rows[i].Row.Node!, "price_base"));
        }

        [Fact]
        public void 聚合根字段_可读取与更新()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            JsonObject root = ops.GetRow("newspaper", "__root__");
            Assert.True(root["ok"]!.GetValue<bool>());
            JsonObject patch = new JsonObject { ["forecast_noise"] = "0.33" };
            JsonObject updated = ops.UpdateRow("newspaper", "__root__", patch.ToJsonString(), "");
            Assert.True(updated["ok"]!.GetValue<bool>());
            Assert.Equal("0.33", JsonIO.String(store.GetTable("newspaper").Container!.Node!, "forecast_noise"));
        }

        [Fact]
        public void 聚合根字段更新后_嵌套行仍可编辑()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            TableData table = store.GetTable("newspaper");
            RowDocument root = table.Container!;
            RowDocument section = table.Rows.First(r => r.Container == root);

            JsonObject rootPatch = root.CloneNode();
            rootPatch["forecast_noise"] = "0.33";
            store.UpdateRow("newspaper", root.RowKey, rootPatch);

            // 根对象必须原地更新:子行 Node 仍指向新 root 里的同一个数组元素。
            JsonObject sectionPatch = section.CloneNode();
            sectionPatch["title"] = "新行情";
            Exception? ex = Record.Exception(() =>
                store.UpdateRow("newspaper", section.RowKey, sectionPatch));
            Assert.Null(ex);
            Assert.Equal("新行情", JsonIO.String(section.Node!, "title"));
        }

        [Fact]
        public void 聚合根整体替换嵌套集合_明确拒绝()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            TableData table = store.GetTable("newspaper");
            RowDocument root = table.Container!;
            JsonObject bad = root.CloneNode();
            ((JsonArray)bad["sections"]!).Add(new JsonObject { ["key"] = "extra", ["title"] = "额外" });

            Assert.Throws<InvalidOperationException>(() =>
                store.UpdateRow("newspaper", root.RowKey, bad));
        }

        [Fact]
        public void 导入校验失败_回滚整表与序号()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument acorn = store.FindById("items", "item:acorn")!;
            JsonObject before = acorn.CloneNode();

            var rows = new JsonArray
            {
                new JsonObject { ["id"] = "item:rollback_one", ["handle"] = 24 },
                new JsonObject { ["id"] = "item:rollback_two", ["handle"] = 24 },
            };
            ImportResult result = store.ImportTable("items", rows, "replace", true);

            Assert.False(result.Ok);
            RowDocument? restored = store.FindById("items", "item:acorn");
            Assert.NotNull(restored);
            Assert.True(JsonNode.DeepEquals(before, restored!.Node));
        }

        [Fact]
        public void 原子写入失败_回滚已写文件()
        {
            string root = Path.Combine(Path.GetTempPath(), "DataEditorAtomic", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string good = Path.Combine(root, "good.json");
                File.WriteAllText(good, "old");
                File.WriteAllText(Path.Combine(root, "blocker"), "not a directory");
                var backups = new BackupService(Path.Combine(root, "backups"));
                var writes = new[]
                {
                    new FileWrite("good.json", "new"),
                    new FileWrite("blocker/child.json", "x"),
                };
                Assert.ThrowsAny<Exception>(() =>
                    AtomicWriter.Apply(root, writes, Array.Empty<string>(), backups));
                Assert.Equal("old", File.ReadAllText(good));
            }
            finally
            {
                try { Directory.Delete(root, recursive: true); } catch (IOException) { }
            }
        }

        [Fact]
        public void 删除行_计入dirty()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            Assert.True(store.DeleteRow("items", "item:acorn"));
            Assert.True(store.HasDirty);
        }

        [Fact]
        public void 蓝图_保留未知字段()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument town = store.FindById("towns", "town:village")!;
            var buildings = town.Node!["buildings"] as JsonArray;
            var first = (JsonObject)buildings![0]!;
            first["custom_field"] = "keep";
            BlueprintModel model = BlueprintModel.FromRow(town);
            JsonObject json = model.ToJson(town.Node!);
            var output = (JsonObject)((JsonArray)json["buildings"]!)[0]!;
            Assert.Equal("keep", JsonIO.String(output, "custom_field"));
        }

        [Fact]
        public void 共享句柄池_新建被动不与技能撞号()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            long max = store.GetTable("skills").Rows.Concat(store.GetTable("passives").Rows)
                .Max(r => JsonIO.Int64(r.Node!, "handle") ?? 0);
            RowDocument row = store.CreateRow("passives", "pool_test");
            Assert.True(long.Parse(row.HandleText!) > max);
        }

        [Fact]
        public async Task Ipc写入_返回保存后version且可继续更新()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var handler = new IpcHandler(store);
            IpcResponse created = await handler.HandleAsync(new IpcRequest
            {
                Method = "create_row",
                Params = new JsonObject
                {
                    ["table"] = "items",
                    ["id_suffix"] = "version_test",
                    ["row_json"] = "{}",
                },
            });
            Assert.True(created.Ok);
            string rowKey = created.Result!["row_key"]!.GetValue<string>();
            string version = created.Result!["version"]!.GetValue<string>();
            Assert.False(string.IsNullOrEmpty(version));

            IpcResponse updated = await handler.HandleAsync(new IpcRequest
            {
                Method = "update_row",
                Params = new JsonObject
                {
                    ["table"] = "items",
                    ["row_key"] = rowKey,
                    ["patch_json"] = "{\"price_base\":\"11\"}",
                    ["expected_version"] = version,
                },
            });
            Assert.True(updated.Result!["ok"]!.GetValue<bool>());
            Assert.True(updated.Result!["saved"]!.GetValue<bool>());
        }

        [Fact]
        public void 非法导入_不修改内存()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            int before = store.GetTable("items").Rows.Count;
            var ops = new ContentOperations(store);
            JsonObject result = ops.ImportTable("items",
                "[{\"id\":\"item:ok\"},{\"foo\":1}]", "replace", true);
            Assert.False(result["ok"]!.GetValue<bool>());
            Assert.Equal(before, store.GetTable("items").Rows.Count);
        }

        [Fact]
        public void 视图模型_字段表单不显示id与handle()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            Assert.DoesNotContain(vm.Fields, f => f.Field.Key == "id");
            Assert.DoesNotContain(vm.Fields, f => f.Field.Key == "handle");
        }

        [Fact]
        public async Task 只读后端_assign_handle带row_key被拒绝()
        {
            using var data = new TestData();
            ContentStoreOptions options = ContentStoreOptions.Create(data.DataRoot, TestPaths.SchemaPath, true);
            var backend = new LocalMcpBackend(options);
            JsonNode? result = await backend.InvokeAsync("assign_handle", new JsonObject
            {
                ["table"] = "items",
                ["row_key"] = "item:acorn",
            }, default);
            Assert.False(result!["ok"]!.GetValue<bool>());
            Assert.Equal("GUI_NOT_RUNNING", result["code"]!.GetValue<string>());
        }

        [Fact]
        public void 聚合表保存后_不再脏()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument row = store.GetTable("market").Find("term:0")!;
            Assert.Same(store.GetTable("market").Container, row.Container);
            JsonObject updated = row.CloneNode();
            updated["demand_mult"] = "1.01";
            store.UpdateRow("market", row.RowKey, updated);
            Assert.True(store.HasDirty);
            SaveResult saved = store.Save();
            Assert.True(saved.Success);
            var dirty = store.Tables.SelectMany(t => t.AllDocuments()
                .Where(d => d.IsDirty).Select(d => t.Schema.Key + "/" + d.RowKey + "/container=" + d.IsContainer))
                .ToList();
            Assert.True(dirty.Count == 0, string.Join("; ", dirty) +
                " | written=" + string.Join(",", saved.WrittenFiles));
        }

        [Fact]
        public async Task 无关脏行不阻塞MCP写入()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument acorn = store.FindById("items", "item:acorn")!;
            JsonObject bad = acorn.CloneNode();
            bad["main_category"] = "invalid_dirty";
            store.UpdateRow("items", acorn.RowKey, bad);
            var handler = new IpcHandler(store);
            IpcResponse response = await handler.HandleAsync(new IpcRequest
            {
                Method = "create_row",
                Params = new JsonObject
                {
                    ["table"] = "items",
                    ["id_suffix"] = "unrelated_ok",
                    ["row_json"] = "{}",
                },
            });
            Assert.True(response.Result!["ok"]!.GetValue<bool>());
            Assert.True(response.Result!["saved"]!.GetValue<bool>());
        }
    }
}
