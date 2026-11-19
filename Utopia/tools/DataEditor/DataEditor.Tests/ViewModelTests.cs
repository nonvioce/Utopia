using System.Linq;
using DataEditor.App.ViewModels;
using DataEditor.Core.Data;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class ViewModelTests
    {
        [Fact]
        public void 视图模型_默认选中物品表并可搜索()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            Assert.Equal("items", vm.SelectedTable!.Key);
            Assert.True(vm.Rows.Count >= 100);
            vm.SearchText = "acorn";
            Assert.Contains(vm.Rows, r => r.Row.StringId == "item:acorn");
        }

        [Fact]
        public void 视图模型_编辑字段后可撤销()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            vm.SearchText = "acorn";
            vm.SelectedRow = vm.Rows.First(r => r.Row.StringId == "item:acorn");
            FieldEditorViewModel? price = vm.Fields.FirstOrDefault(f => f.Field.Key == "price_base");
            Assert.NotNull(price);
            price!.ValueText = "3";
            Assert.Equal("3", JsonIO.String(vm.SelectedRow!.Row.Node!, "price_base"));
            vm.Undo();
            Assert.Equal("2", JsonIO.String(vm.SelectedRow!.Row.Node!, "price_base"));
        }

        [Fact]
        public void 视图模型_新建保存删除()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            vm.CreateRow("vm_item", null, null);
            Assert.Contains(vm.Rows, r => r.Row.StringId == "item:vm_item");
            SaveResult saved = vm.Save();
            Assert.True(saved.Success, saved.Error);
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(data.DataRoot, "items", "vm_item.json")));
            Assert.True(vm.DeleteSelected());
            Assert.True(vm.Save().Success);
        }

        [Fact]
        public void 视图模型_批量修改()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            var rows = vm.Rows.Take(2).ToList();
            var errors = vm.BatchSet(rows, "price_base", "9");
            Assert.Empty(errors);
            Assert.All(rows, r => Assert.Equal("9", JsonIO.String(r.Row.Node!, "price_base")));
        }

        [Fact]
        public void 视图模型_优先使用直接中文name字段()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            vm.SelectedTable = vm.Tables.First(t => t.Key == "achievements");
            Assert.NotEmpty(vm.Rows);
            vm.SelectedRow = vm.Rows[0];
            Assert.False(string.IsNullOrWhiteSpace(vm.SelectedRowLocalizedName));
            Assert.NotEqual(vm.SelectedRow!.Id, vm.SelectedRowLocalizedName);
        }

        [Fact]
        public void 视图模型_嵌套行与根行也能显示中文名()
        {
            using var data = new TestData();
            var vm = new MainWindowViewModel(data.Options);
            vm.SelectedTable = vm.Tables.First(t => t.Key == "market");
            Assert.Contains(vm.Rows, r => r.LocalizedName == "立春");
            vm.SelectedTable = vm.Tables.First(t => t.Key == "newspaper");
            Assert.Contains(vm.Rows, r => r.LocalizedName == "行情");
            vm.SelectedTable = vm.Tables.First(t => t.Key == "npc_info");
            Assert.Contains(vm.Rows, r => r.LocalizedName == "农民");
        }
    }
}
