using System.Text.Json.Nodes;
using DataEditor.Core.Blueprint;
using DataEditor.Core.Data;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class BlueprintTests
    {
        [Fact]
        public void 蓝图_读写城镇建筑与NPC()
        {
            using var data = new TestData();
            ContentStore store = ContentStore.Load(data.Options);
            RowDocument town = store.FindById("towns", "town:village")!;
            BlueprintModel model = BlueprintModel.FromRow(town);
            int buildings = model.Buildings.Count;
            int npcs = model.Npcs.Count;
            model.AddBuilding(5, 12, 12);
            model.AddNpc(2, 3, 3);
            JsonObject updated = model.ToJson(town.Node!);
            store.UpdateRow("towns", town.RowKey, updated);

            SaveResult result = store.Save();
            Assert.True(result.Success, result.Error);

            ContentStore reloaded = ContentStore.Load(data.Options);
            RowDocument again = reloaded.FindById("towns", "town:village")!;
            BlueprintModel round = BlueprintModel.FromRow(again);
            Assert.Equal(buildings + 1, round.Buildings.Count);
            Assert.Equal(npcs + 1, round.Npcs.Count);
        }

        [Fact]
        public void 蓝图_命中测试取最上层建筑()
        {
            var model = new BlueprintModel();
            model.AddBuilding(5, 0, 0, 4, 4);
            model.AddBuilding(7, 1, 1, 1, 1);
            BlueprintBuilding? hit = model.HitBuilding(1, 1);
            Assert.NotNull(hit);
            Assert.Equal(7, hit!.Block);
        }
    }
}
