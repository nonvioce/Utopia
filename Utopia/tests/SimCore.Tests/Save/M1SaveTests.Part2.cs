using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.SurvivalCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using Xunit;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.Tests.Save
{
    public partial class M1SaveTests
    {
        [Fact]
        public void 驯服宠物_跟随主人且不攻击()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            EntityId pet = e.Monster;
            e.World.Add(pet, new CompTaming { Tameness = Fp32.One, Tamer = p, EscapeCooldown = 0 });
            if (e.World.Has<CompDespawnRule>(pet)) e.World.Remove<CompDespawnRule>(pet);

            // 选一条无石头的直线方向放置宠物(移动为 Bresenham 直线,遇石即停;M2 才有寻路)
            Cell playerCell = e.World.Get<CompPosition>(p).Cell;
            var dirs = new (int dx, int dy)[]
            {
                (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1),
            };
            Cell start = default;
            bool placed = false;
            for (int d = 0; d < dirs.Length && !placed; d++)
            {
                bool clear = true;
                for (int step = 1; step <= 4; step++)
                {
                    var c = new Cell(playerCell.X + dirs[d].dx * step, playerCell.Y + dirs[d].dy * step);
                    if (!e.WorldCore.IsCellLoaded(c) || WorldCore.IsBlocked(e.WorldCore.GetBlock(c))) { clear = false; break; }
                }
                if (!clear) continue;
                start = new Cell(playerCell.X + dirs[d].dx * 4, playerCell.Y + dirs[d].dy * 4);
                placed = true;
            }
            Assert.True(placed, "玩家周围 4 格内没有无阻挡直线方向");
            e.World.Get<CompPosition>(pet).Cell = start;
            e.WorldCore.EnsureLoaded(start);
            Assert.True(e.World.Has<CompAI>(pet));
            Assert.True(e.World.Has<CompTaming>(pet));
            Assert.True(e.World.Has<CompMovement>(pet));
            int hpBefore = e.World.Get<CompStats>(p).Hp.Raw;

            for (int i = 0; i < 60; i++) e.Tick();
            Cell petCell = e.World.Get<CompPosition>(pet).Cell;
            playerCell = e.World.Get<CompPosition>(p).Cell;
            Assert.True(SimCore.Mech.GridMath.Chebyshev(petCell, playerCell) <= 2,
                $"宠物未跟随:pet={petCell} player={playerCell} speed={e.World.Get<CompMovement>(pet).Speed.Raw}");
            Assert.Equal(hpBefore, e.World.Get<CompStats>(p).Hp.Raw);
        }

        [Fact]
        public void 备份轮转_自动5_手动3_升级1()
        {
            string root = TempRoot();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "slot1"));
                File.WriteAllText(Path.Combine(root, "slot1", "meta.json"), "{}");
                var store = new DirectoryBackupStore(root);
                for (int i = 0; i < 8; i++) store.Create(1, SaveKind.Auto, 2);
                Assert.Equal(5, store.Count(1, SaveKind.Auto));
                for (int i = 0; i < 5; i++) store.Create(1, SaveKind.Manual, 2);
                Assert.Equal(3, store.Count(1, SaveKind.Manual));
                store.Create(1, SaveKind.Upgrade, 2);
                store.Create(1, SaveKind.Upgrade, 2);
                Assert.Equal(1, store.Count(1, SaveKind.Upgrade));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 采集再生_空覆盖允许地形恢复且不可挖回()
        {
            string root = TempRoot();
            try
            {
                SimEngine e = null!;
                Cell cell = default;
                ushort terrain = 0;
                int respawn = 0;
                for (ulong seed = 1; seed <= 200 && terrain == 0; seed++)
                {
                    e = NewEngine(root, seed);
                    Cell p = e.World.Get<CompPosition>(e.Player).Cell;
                    for (int dy = -2; dy <= 2 && terrain == 0; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            var c = new Cell(p.X + dx, p.Y + dy);
                            ushort gid = e.Content.GatherableOfTerrain(e.WorldCore.GetBlock(c));
                            if (gid == 0 || !e.Content.TryGetGatherable(gid, out GatherableDto g)) continue;
                            if (g.Category != GatherableCategory.Renewable || g.ToolTier > 1) continue;
                            // 一次采集即可清空(多段收获一次 Gather 不会置空);再生时长按数据实际值跑
                            if (g.HarvestCharges > 1 || g.RespawnTicks <= 0) continue;
                            cell = c;
                            terrain = g.TerrainId;
                            respawn = g.RespawnTicks;
                            break;
                        }
                    }
                }
                Assert.True(terrain != 0, "200 个种子内未找到可再生采集物");
                if (e.Content.GatherableOfTerrain(e.WorldCore.GetBlock(cell)) != 0
                    && e.Content.TryGetGatherable(e.Content.GatherableOfTerrain(e.WorldCore.GetBlock(cell)), out GatherableDto need)
                    && need.ToolTier > 0)
                    e.GrantItem(e.Player, e.Content.ItemIdOf("item:stone_pickaxe"), 1);

                int respawned = 0;
                e.Bus.Subscribe(EventIds.GatherableRespawned, (in SimEvent ev) => respawned++);
                e.EnqueueCommand(new SimCommand(CommandIds.Gather, e.Player, cell.X, cell.Y, GatherPayload.AutoTool));
                e.Tick();
                Assert.Equal(BlockIds.Air, e.WorldCore.GetBlock(cell)); // 采集后空覆盖
                Assert.True(e.Gather.RespawnTick(cell) > 0);

                // 空覆盖不可被"挖回"自然地形
                e.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, e.Player, cell.X, cell.Y));
                e.Tick();
                Assert.Equal(BlockIds.Air, e.WorldCore.GetBlock(cell));

                for (int t = 0; t < respawn + 20; t++) e.Tick();
                Assert.True(respawned > 0, "再生到期应发 0x1C9");
                Assert.Equal(terrain, e.WorldCore.GetBlock(cell));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 长跑_2小时等效_自动存档可读档()
        {
            string root = TempRoot();
            try
            {
                SimEngine e = NewEngine(root);
                KillMonster(e);
                e.EnableAutoSave(3, 18000); // 半游戏日 = 10 现实分钟
                EntityId p = e.Player;
                Fp32 maxHp = e.Entities.GetMaxHp(p);

                // 2 现实小时 = 216000 tick;测试中周期性补满需求/生命,专注验证长跑与存档稳定
                for (int t = 0; t < 216000; t++)
                {
                    if (t % 300 == 0)
                    {
                        ref CompNeeds n = ref e.World.Get<CompNeeds>(p);
                        n.Hunger = Fp32.One;
                        n.Thirst = Fp32.One;
                        n.BodyTemp = Fp32.FromInt(20);
                        e.World.Get<CompStats>(p).Hp = maxHp;
                    }
                    e.Tick();
                }

                Assert.True(e.SaveExists(3));
                Assert.True(e.LastAutoSaveTick > 0);
                ulong before = e.TickCount;
                Assert.True(e.LoadGame(3));
                Assert.True(e.TickCount >= 18000 && e.TickCount <= before);
                Assert.True(e.World.Exists(e.Player));
                Assert.True(e.Entities.IsAlive(e.Player));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 抓捕_成功驯服并移除野生回收规则()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            EntityId monster = e.Monster;
            Assert.True(monster.IsValid);

            // 打残提高成功率；抓捕网 20 张遍历尝试（确定性随机流）
            e.World.Get<CompStats>(monster).Hp = Fp32.One;
            ushort net = e.Content.ItemIdOf("item:capture_net");
            e.GrantItem(p, net, 20);

            bool tamed = false;
            for (int i = 0; i < 20 && !tamed; i++)
            {
                e.EnqueueCommand(new SimCommand(CommandIds.TameAttempt, p, (int)monster.Value, net));
                e.Tick();
                tamed = e.World.Has<CompTaming>(monster);
            }
            Assert.True(tamed, "20 次抓捕应至少成功一次");
            Assert.Equal(p, e.World.Get<CompTaming>(monster).Tamer);
            Assert.False(e.World.Has<CompDespawnRule>(monster));
        }

        private readonly struct WeatherLike : IEquatable<WeatherLike>
        {
            private readonly byte _kind;
            private readonly int _temp;
            private readonly int _humidity;

            public WeatherLike(in WeatherSample sample)
            {
                _kind = sample.Weather;
                _temp = sample.Temperature.Raw;
                _humidity = sample.Humidity.Raw;
            }

            public bool Equals(WeatherLike other)
                => _kind == other._kind && _temp == other._temp && _humidity == other._humidity;

            public override bool Equals(object? obj) => obj is WeatherLike other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(_kind, _temp, _humidity);
        }

        private static void KillMonster(SimEngine e)
        {
            if (!e.Monster.IsValid) return;
            e.Arena.Reset();
            var dmg = new DamagePayload(SimCore.Mech.DamageType.True, 0);
            uint h = e.Arena.Alloc(dmg);
            e.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, e.Monster, default, Fp32.FromInt(9999), h));
            e.Tick();
        }

        private static Cell FindPlaceable(SimEngine e, EntityId player)
        {
            Cell p = e.World.Get<CompPosition>(player).Cell;
            for (int r = 1; r <= 3; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(p.X + dx, p.Y + dy);
                        if (!e.WorldCore.IsCellLoaded(c)) continue;
                        // 可放置 = 非阻挡地形(草或采集物;M1.5 采集物取代部分草地)
                        if (WorldCore.IsBlocked(e.WorldCore.GetBlock(c))) continue;
                        if (e.WorldCore.GetOverride(c) != 0) continue;
                        return c;
                    }
                }
            }
            return new Cell(p.X + 1, p.Y);
        }

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // 测试清理失败不影响断言
            }
        }

    }
}
