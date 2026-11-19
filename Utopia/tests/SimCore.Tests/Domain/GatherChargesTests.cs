using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>多段收获:节点保留、末次移除、剩余次数存档往返(Task 9)。</summary>
    public class GatherChargesTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_gather_" + Guid.NewGuid().ToString("N"));

        private static SimEngine NewEngine(string? root = null)
        {
            SimEngine e = SimEngine.Create(DataDir(), 20261104, root);
            e.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            e.Tick();
            return e;
        }

        /// <summary>在玩家周围找第一个多段采集物,并把玩家放到相邻格(便于直接下采集命令)。</summary>
        private static bool FindCharged(SimEngine e, out Cell cell)
        {
            cell = default;
            Cell home = e.World.Get<CompPosition>(e.Player).Cell;
            for (int r = 0; r <= 12; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(home.X + dx, home.Y + dy);
                        ushort block = e.WorldCore.GetBlock(c);
                        ushort gid = e.Content.GatherableOfTerrain(block);
                        if (gid == 0 || !e.Content.TryGetGatherable(gid, out GatherableDto dto)) continue;
                        if (dto.HarvestCharges <= 1) continue;
                        cell = c;
                        ref CompPosition pos = ref e.World.Get<CompPosition>(e.Player);
                        pos.Cell = new Cell(c.X + 1, c.Y);
                        return true;
                    }
                }
            }
            return false;
        }

        [Fact]
        public void 采集_多段采集保留节点()
        {
            SimEngine e = NewEngine();
            for (ulong seed = 1; seed <= 200 && !FindCharged(e, out _); seed++)
                e = NewEngine();
            Assert.True(FindCharged(e, out Cell node), "附近找不到多段采集物");
            ushort terrain = e.WorldCore.GetBlock(node);
            int before = e.Gather.RemainingCharges(node);
            Assert.True(before > 1);

            e.EnqueueCommand(new SimCommand(CommandIds.Gather, e.Player, node.X, node.Y, GatherPayload.AutoTool));
            e.Tick();

            Assert.Equal(terrain, e.WorldCore.GetBlock(node));
            Assert.Equal(before - 1, e.Gather.RemainingCharges(node));
        }

        [Fact]
        public void 采集_末次移除并再生()
        {
            SimEngine e = NewEngine();
            for (ulong seed = 1; seed <= 200 && !FindCharged(e, out _); seed++)
                e = NewEngine();
            Assert.True(FindCharged(e, out Cell node), "附近找不到多段采集物");
            int charges = e.Gather.RemainingCharges(node);
            for (int i = 0; i < charges; i++)
                e.EnqueueCommand(new SimCommand(CommandIds.Gather, e.Player, node.X, node.Y, GatherPayload.AutoTool));
            for (int i = 0; i < charges + 2; i++) e.Tick();

            Assert.Equal(0, e.WorldCore.GetBlock(node));
            Assert.False(e.Gather.IsGatherable(node, out _));
            Assert.True(e.Gather.RespawnTick(node) > 0);
        }

        [Fact]
        public void 采集_剩余次数存档往返()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                for (ulong seed = 1; seed <= 200 && !FindCharged(a, out _); seed++)
                    a = NewEngine(root);
                Assert.True(FindCharged(a, out Cell node), "附近找不到多段采集物");
                int before = a.Gather.RemainingCharges(node);

                a.EnqueueCommand(new SimCommand(CommandIds.Gather, a.Player, node.X, node.Y, GatherPayload.AutoTool));
                a.Tick();
                int after = a.Gather.RemainingCharges(node);
                Assert.Equal(before - 1, after);
                Assert.True(a.SaveGame(1));

                SimEngine b = SimEngine.Create(DataDir(), 20261104, root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(after, b.Gather.RemainingCharges(node));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
