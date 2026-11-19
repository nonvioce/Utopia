using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Domain.WorldCore;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// M5-A:城镇数据驱动(建筑纯函数叠加 + NPC 布置)与 Boss 遗迹巢穴。
    /// </summary>
    public class M5TownTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261023);
            engine.WorldContentEnabled = true; // 城镇建筑/NPC/Boss
            engine.StartNewGame(new Cell(0, 0), new Cell(8, 0));
            return engine;
        }

        [Fact]
        public void 城镇_建筑叠加到自然基底()
        {
            SimEngine engine = NewEngine();
            // 村中心 (0,42):篝火;屋内一格应是木地板,墙是玩家石砖(7)
            Assert.Equal(BlockIds.Campfire, engine.WorldCore.GetBlock(new Cell(0, 42)));
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(new Cell(1, 42)));
            Assert.Equal((ushort)7, engine.WorldCore.GetBlock(new Cell(-6, 37)));
            // 建筑区不散布采集物(基底不是草/石)
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(new Cell(2, 40)));
        }

        [Fact]
        public void 城镇_数据驱动NPC生成且位于村庄()
        {
            SimEngine engine = NewEngine();
            Assert.Equal(3, engine.Content.TownCount);
            Assert.Equal(8, engine.WorldCore.TownNpcSpawns().Count);
            Assert.Equal(8, engine.EntityCore.NpcCount());

            int merchant = 0;
            int farmers = 0;
            int guards = 0;
            Cell[] centers =
            {
                new Cell(0, 42), new Cell(-64, 32), new Cell(64, 64),
            };
            int n = engine.World.Count<CompPosition, CompNpc>();
            var ids = new EntityId[n];
            engine.World.QueryInto<CompPosition, CompNpc>(ids);
            for (int i = 0; i < n; i++)
            {
                EntityId kv = ids[i];
                ref CompNpc npc = ref engine.World.Get<CompNpc>(kv);
                switch (npc.Role)
                {
                    case NpcRoles.Merchant: merchant++; break;
                    case NpcRoles.Farmer: farmers++; break;
                    case NpcRoles.Guard: guards++; break;
                }
                if (npc.Role == NpcRoles.None) continue;
                ref CompPosition pos = ref engine.World.Get<CompPosition>(kv);
                bool nearTown = false;
                for (int c = 0; c < centers.Length; c++)
                {
                    if (Math.Abs(pos.Cell.X - centers[c].X) <= 12
                        && Math.Abs(pos.Cell.Y - centers[c].Y) <= 12) nearTown = true;
                }
                Assert.True(nearTown, $"NPC 不在任何城镇范围: {pos.Cell}");
            }
            Assert.Equal(3, merchant);
            Assert.Equal(2, farmers);
            Assert.Equal(3, guards);
        }

        [Fact]
        public void 城镇_周边半径20格无水域()
        {
            SimEngine engine = NewEngine();
            for (int dy = -20; dy <= 20; dy++)
            {
                for (int dx = -20; dx <= 20; dx++)
                {
                    ushort block = engine.WorldCore.NaturalBase(new Cell(dx, 42 + dy));
                    Assert.NotEqual(BlockIds.Water, block);
                }
            }
        }

        [Fact]
        public void Boss_出生在遗迹巢穴且石墙成环()
        {
            SimEngine engine = NewEngine();
            Cell lair = engine.BossLairCell;
            Assert.NotEqual(int.MaxValue, lair.X);

            ushort ruins = engine.Content.BiomeIdOf("biome:ruins");
            Assert.Equal(ruins, engine.WorldCore.BiomeAt(lair));
            // 巢穴边缘是石墙,南侧留入口
            Assert.Equal(BlockIds.Stone, engine.WorldCore.GetBlock(new Cell(lair.X + 4, lair.Y)));
            Assert.NotEqual(BlockIds.Stone, engine.WorldCore.GetBlock(new Cell(lair.X, lair.Y + 4)));
        }

        [Fact]
        public void 城镇_读档补生成NPC不重复()
        {
            SimEngine engine = NewEngine();
            engine.SaveGame(1);
            Assert.Equal(8, engine.EntityCore.NpcCount());

            engine.RemoveTownNpcs();
            Assert.Equal(0, engine.EntityCore.NpcCount());
            Assert.True(8 == engine.EnsureTownNpcs(),
                "补生成失败:" + string.Join(" | ", SimCore.Infra.SimLog.Recent(8)));
            Assert.Equal(0, engine.EnsureTownNpcs()); // 已有 NPC = 不重复生成
            Assert.Equal(8, engine.EntityCore.NpcCount());
        }
    }
}
