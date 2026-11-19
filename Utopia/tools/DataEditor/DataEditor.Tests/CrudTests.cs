using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DataEditor.Core.Data;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class CrudTests
    {
        private static string Detail(SaveResult result)
        {
            var lines = new System.Collections.Generic.List<string>();
            lines.Add(result.Error ?? "");
            if (result.Report != null)
            {
                foreach (ValidationIssue issue in result.Report.Issues)
                    lines.Add(issue.Display);
            }
            return string.Join(Environment.NewLine, lines);
        }

        [Fact]
        public void 新建物品_句柄在末尾且保存后文件存在()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            long maxHandle = store.GetTable("items").Rows
                .Select(r => JsonIO.Int64(r.Node!, "handle") ?? 0).Max();
            RowDocument row = store.CreateRow("items", "test_sword");
            Assert.Equal("item:test_sword", row.StringId);
            Assert.Equal((maxHandle + 1).ToString(), row.HandleText);
            SaveResult result = store.Save();
            Assert.True(result.Success, Detail(result));
            Assert.True(File.Exists(Path.Combine(data.DataRoot, "items", "test_sword.json")));
            ContentStore reloaded = ContentStore.Load(data.Options);
            Assert.NotNull(reloaded.FindById("items", "item:test_sword"));
        }

        [Fact]
        public void 删除新建物品_文件消失且备份保留()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            store.CreateRow("items", "to_delete");
            Assert.True(store.Save().Success);
            string path = Path.Combine(data.DataRoot, "items", "to_delete.json");
            Assert.True(File.Exists(path));
            Assert.True(store.DeleteRow("items", "item:to_delete"));
            SaveResult result = store.Save();
            Assert.True(result.Success, Detail(result));
            Assert.False(File.Exists(path));
            Assert.NotNull(result.BackupDir);
            Assert.True(File.Exists(Path.Combine(result.BackupDir!, "items", "to_delete.json")));
        }

        [Fact]
        public void 非法枚举_保存被拒绝且原文件不变()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument row = store.CreateRow("items", "bad_enum");
            Assert.True(store.Save().Success);
            string path = Path.Combine(data.DataRoot, "items", "bad_enum.json");
            string before = File.ReadAllText(path);

            JsonObject updated = row.CloneNode();
            updated["main_category"] = "not_a_category";
            store.UpdateRow("items", "item:bad_enum", updated);
            SaveResult result = store.Save();
            Assert.False(result.Success);
            Assert.Equal(before, File.ReadAllText(path));
        }

        [Fact]
        public void 更新字段_保存后可被重新加载()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument row = store.CreateRow("items", "updatable");
            Assert.True(store.Save().Success);
            JsonObject updated = row.CloneNode();
            updated["price_base"] = "12.5";
            store.UpdateRow("items", "item:updatable", updated);
            Assert.True(store.Save().Success);

            ContentStore reloaded = ContentStore.Load(data.Options);
            RowDocument? again = reloaded.FindById("items", "item:updatable");
            Assert.NotNull(again);
            Assert.Equal("12.5", JsonIO.String(again!.Node!, "price_base"));
        }

        [Fact]
        public void 预览差异_列出待写文件()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            store.CreateRow("items", "diff_preview");
            var changes = store.PreviewChanges();
            Assert.Single(changes);
            Assert.Contains("items/diff_preview.json", changes[0].RelativePath, StringComparison.Ordinal);
            Assert.Equal(string.Empty, changes[0].Before);
        }
    }
}
