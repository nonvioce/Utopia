using System.Text.Json.Nodes;
using DataEditor.Core.Data;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class ImportExportTests
    {
        [Fact]
        public void 导出物品_返回全部行()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            JsonObject result = ops.ExportTable("items");
            Assert.True(result["ok"]!.GetValue<bool>());
            var content = result["content"] as JsonArray;
            Assert.NotNull(content);
            Assert.True(content!.Count >= 100);
        }

        [Fact]
        public void 导出聚合表_返回原结构()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            JsonObject result = ops.ExportTable("calendar");
            var content = result["content"] as JsonObject;
            Assert.NotNull(content);
            Assert.Equal(24, (content!["terms"] as JsonArray)!.Count);
        }

        [Fact]
        public void 合并导入_更新已有物品()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            var array = new JsonArray
            {
                new JsonObject
                {
                    ["id"] = "item:acorn",
                    ["handle"] = 24,
                    ["price_base"] = "99",
                },
            };
            JsonObject result = ops.ImportTable("items", array.ToJsonString(), "merge", false);
            Assert.True(result["ok"]!.GetValue<bool>());
            SaveResult saved = store.Save();
            Assert.True(saved.Success, saved.Error);
            ContentStore reloaded = ContentStore.Load(data.Options);
            Assert.Equal("99", JsonIO.String(reloaded.FindById("items", "item:acorn")!.Node!, "price_base"));
        }

        [Fact]
        public void 替换导入_需要确认()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            var ops = new ContentOperations(store);
            JsonObject result = ops.ImportTable("items", "[]", "replace", false);
            Assert.False(result["ok"]!.GetValue<bool>());
            Assert.Equal("CONFIRM_REQUIRED", result["code"]!.GetValue<string>());
        }
    }
}
