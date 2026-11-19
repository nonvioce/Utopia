using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Save
{
    /// <summary>
    /// REV-8 桥接/存档往返 5 条(代码质量守则 §4)。
    ///
    /// <para><b>为什么不在 Bridge.Tests</b>:<c>SimHost</c> 继承 Godot.Node，xUnit 无法在引擎外
    /// 实例化。本文件只用 <see cref="SimEngine"/> + 存档系统，断言桥接层可观察的那部分状态；
    /// Godot 侧由 headless 冒烟覆盖。用例按 <c>SimHost</c> 的调用序列组织
    /// (开档前开 WorldContentEnabled/AchievementsEnabled；读档后只 EnsureTownNpcs,已有 NPC 不动)。</para>
    ///
    /// <para>断言写明确值(不做整体 JSON 比较，字段顺序会漂移)。</para>
    /// </summary>
    public class BridgeRoundTripTests
    {
        private const ushort WoodTycoonAchievement = 47;   // ach:wood_tycoon（collect 50 木材）

        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        /// <summary>每用例一个临时存档根,Dispose 自动清理(替代 try/finally 样板)。</summary>
        private sealed class TempSaveRoot : IDisposable
        {
            public string Dir { get; } = Path.Combine(Path.GetTempPath(),
                "utopia_bridge_" + Guid.NewGuid().ToString("N"));

            public void Dispose()
            {
                try
                {
                    if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
                }
                catch (IOException)
                {
                    // 临时目录清理失败不影响断言结论。
                }
            }
        }

        /// <summary>开新档(复刻 SimHost:开档前打开世界内容/成就开关)。</summary>
        private static SimEngine NewEngine(string root, ulong seed = 20261024,
            bool worldContent = false, bool achievements = false)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed, root);
            engine.WorldContentEnabled = worldContent;
            engine.AchievementsEnabled = achievements;
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        /// <summary>快照里玩家所在格(找不到返回 false)。</summary>
        private static bool TrySnapshotCell(SimEngine engine, EntityId id, out Cell cell)
        {
            SimSnapshot snap = engine.Snapshot;
            int want = (int)id.Value;
            for (int i = 0; i < snap.Count; i++)
            {
                if (snap.Ids[i] != want) continue;
                cell = new Cell(snap.Pos[i * 2], snap.Pos[i * 2 + 1]);
                return true;
            }
            cell = default;
            return false;
        }

        /// <summary>按种族找唯一实体(测试怪物/Boss 用;找不到返回 default)。</summary>
        private static EntityId FindByRace(SimEngine engine, ushort raceRef)
        {
            int n = engine.World.Count<CompPosition, CompStats>();
            var ids = new EntityId[n];
            engine.World.QueryInto<CompPosition, CompStats>(ids);
            for (int i = 0; i < n; i++)
                if (engine.Entities.RaceOf(ids[i]) == raceRef) return ids[i];
            return default;
        }

        /// <summary>按 NPC 角色找唯一实体(城镇 NPC 状态保留断言用)。</summary>
        private static EntityId FindByRole(SimEngine engine, byte role)
        {
            int n = engine.World.Count<CompPosition, CompNpc>();
            var ids = new EntityId[n];
            engine.World.QueryInto<CompPosition, CompNpc>(ids);
            for (int i = 0; i < n; i++)
                if (engine.World.Get<CompNpc>(ids[i]).Role == role) return ids[i];
            return default;
        }

        /// <summary>按种族计数(实体唯一性断言用;查重不能只看 FindByRace 的第一个)。</summary>
        private static int CountByRace(SimEngine engine, ushort raceRef)
        {
            int n = engine.World.Count<CompPosition, CompStats>();
            var ids = new EntityId[n];
            engine.World.QueryInto<CompPosition, CompStats>(ids);
            int count = 0;
            for (int i = 0; i < n; i++)
                if (engine.Entities.RaceOf(ids[i]) == raceRef) count++;
            return count;
        }

        /// <summary>统计 NPC 角色数量(explicit 期望值见各用例)。</summary>
        private static void CountNpcRoles(SimEngine engine, out int merchants, out int farmers, out int guards)
        {
            merchants = farmers = guards = 0;
            int n = engine.World.Count<CompPosition, CompNpc>();
            var ids = new EntityId[n];
            engine.World.QueryInto<CompPosition, CompNpc>(ids);
            for (int i = 0; i < n; i++)
            {
                byte role = engine.World.Get<CompNpc>(ids[i]).Role;
                if (role == NpcRoles.Merchant) merchants++;
                else if (role == NpcRoles.Farmer) farmers++;
                else if (role == NpcRoles.Guard) guards++;
            }
        }

        /// <summary>开档 → 读档 slot 1(读档失败直接断言失败并带上错误原因)。</summary>
        private static SimEngine LoadNew(string root, bool worldContent = false, bool achievements = false)
        {
            SimEngine engine = NewEngine(root, worldContent: worldContent, achievements: achievements);
            Assert.True(engine.LoadGame(1), engine.LastLoadError);
            return engine;
        }

        /// <summary>城镇 NPC 布局断言:村/城/边镇共 8 = 商人 3 + 农民 2 + 守卫 3。</summary>
        private static void AssertTownNpcLayout(SimEngine engine)
        {
            Assert.Equal(8, engine.NpcCount);
            CountNpcRoles(engine, out int merchants, out int farmers, out int guards);
            Assert.Equal(3, merchants);
            Assert.Equal(2, farmers);
            Assert.Equal(3, guards);
        }

        // ==================== 1. 开局 → 600 tick → 快照一致 ====================

        [Fact]
        public void 开局_走600tick_实体数与玩家位置一致()
        {
            using var temp = new TempSaveRoot();
            SimEngine engine = NewEngine(temp.Dir, worldContent: true);
            EntityId player = engine.Player;

            // 有意不开自然刷怪(SimHost 会开):否则野生怪数量随机漂移,固定期望值失去意义。
            engine.EnqueueCommand(new SimCommand(CommandIds.MoveTo, player, 3, 0));
            for (int i = 0; i < 600; i++) engine.Tick();

            // tick 循环可观察:不走这 600 步,下面两条立刻红。
            Assert.Equal(600UL, engine.TickCount);
            Assert.True(engine.World.Get<CompNeeds>(player).Hunger.Raw < Fp32.One.Raw,
                "600 tick 后饥饿未衰减,主循环没跑");

            // 世界内容开档:玩家 + 测试哥布林 + 8 城镇 NPC + 1 主线 Boss = 11。
            int entityCount = engine.World.Count<CompPosition, CompStats>();
            Assert.Equal(11, entityCount);
            Assert.Equal(11, engine.Snapshot.Count);

            // 玩家已从出生点走到绝对目标格:快照必须跟着走,而不是停在 tick 0。
            Assert.Equal(new Cell(3, 0), engine.World.Get<CompPosition>(player).Cell);
            Assert.True(TrySnapshotCell(engine, player, out Cell snapCell),
                "快照缺玩家实体");
            Assert.Equal(new Cell(3, 0), snapCell);

            // 快照行序 = archetype 存储序,不是 id 序:必须按 id 找玩家行,且只有一行。
            int rows = 0;
            for (int i = 0; i < engine.Snapshot.Count; i++)
                if (engine.Snapshot.Ids[i] == (int)player.Value) rows++;
            Assert.Equal(1, rows);
        }

        // ==================== 2. 存档 → 读档 → 背包与地面掉落 ====================

        [Fact]
        public void 存档读档_背包与地面掉落往返一致()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir);
            EntityId player = a.Player;
            ushort berry = a.Content.ItemIdOf("item:berry");
            ushort floor = a.Content.ItemIdOf("item:wood_floor");
            ushort bandage = a.Content.ItemIdOf("item:bandage");

            a.GrantItem(player, berry, 5);
            a.GrantItem(player, floor, 4);
            a.GrantItem(player, bandage, 2);
            a.Tick();
            Assert.Equal(5, a.Items.Count(player, berry));

            // 丢 3 个浆果到地面 → 背包 2 + 地面 1 堆。
            a.EnqueueCommand(new SimCommand(CommandIds.DropItem, player, berry, 3));
            a.Tick();
            Assert.Equal(2, a.Items.Count(player, berry));
            Assert.Equal(1, a.Items.GroundItemCount);
            Assert.True(a.SaveGame(1));

            SimEngine b = LoadNew(temp.Dir);
            Assert.Equal(2, b.Items.Count(b.Player, berry));
            Assert.Equal(4, b.Items.Count(b.Player, floor));
            Assert.Equal(2, b.Items.Count(b.Player, bandage));
            Assert.Equal(1, b.Items.GroundItemCount);

            // 地面那堆仍是 3 个:给足保护期后同格自动拾取回背包 5。
            for (int i = 0; i < 40; i++) b.Tick();
            Assert.Equal(5, b.Items.Count(b.Player, berry));
            Assert.Equal(0, b.Items.GroundItemCount);
        }

        // ==================== 3. 城镇 NPC:读档不重复生成 ====================

        [Fact]
        public void 城镇NPC生成_存档读档_不重复生成()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir, worldContent: true);
            AssertTownNpcLayout(a);
            Assert.True(a.SaveGame(1));

            // 读档后 NPC 从存档恢复(不是靠开档重刷):数量与角色分布不变。
            SimEngine b = LoadNew(temp.Dir, worldContent: true);
            AssertTownNpcLayout(b);

            // 复刻 SimHost.load_slot:不再移除已有 NPC;EnsureTownNpcs 看到已有即不动。
            Assert.Equal(0, b.EnsureTownNpcs());
            Assert.Equal(8, b.NpcCount);          // 8,不是 16
            AssertTownNpcLayout(b);
        }

        [Fact]
        public void 读档_保留城镇NPC状态_只清理旧木桩()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir, worldContent: true);
            EntityId merchant = FindByRole(a, NpcRoles.Merchant);
            Assert.True(merchant.IsValid);
            Cell merchantCell = a.World.Get<CompPosition>(merchant).Cell;
            ushort gold = a.Content.ItemIdOf("item:gold");
            int goldBefore = a.Items.Count(merchant, gold);
            Assert.True(a.SaveGame(1));

            SimEngine b = LoadNew(temp.Dir, worldContent: true);
            b.EnsureTownNpcs();
            Assert.True(b.World.Exists(merchant), "读档不应重建/重置城镇 NPC");
            Assert.Equal(merchantCell, b.World.Get<CompPosition>(merchant).Cell);
            Assert.Equal(goldBefore, b.Items.Count(merchant, gold));
        }

        // ==================== 4. Boss:读档仍在且位置一致 ====================

        [Fact]
        public void Boss生成_存档读档_仍在且位置一致()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir, worldContent: true);
            ushort ogreKing = a.Content.RaceIdOf("race:ogre_king");
            Assert.NotEqual((ushort)0, ogreKing);

            EntityId boss = FindByRace(a, ogreKing);
            Assert.True(boss.IsValid, "开档未生成 Boss");
            Assert.Equal(1, CountByRace(a, ogreKing)); // 开档恰好 1 只
            Cell bossCell = a.World.Get<CompPosition>(boss).Cell;
            Assert.NotEqual(int.MaxValue, a.BossLairCell.X);
            Assert.True(a.SaveGame(1));

            SimEngine b = LoadNew(temp.Dir, worldContent: true);
            EntityId bossAfter = FindByRace(b, ogreKing);
            Assert.True(bossAfter.IsValid, "读档后 Boss 丢失");
            Assert.True(b.World.Exists(bossAfter));
            Assert.Equal(1, CountByRace(b, ogreKing)); // 读档不复制 Boss
            Assert.Equal(bossCell, b.World.Get<CompPosition>(bossAfter).Cell);
            // 不断言 a/b 的 BossLairCell 相等:巢穴是内容+种子的纯函数,
            // 读档前后必然相同,该断言不可能失败。位置一致已由上面的 Cell 比较覆盖。
        }

        [Fact]
        public void 重建引擎读档_重建巢穴石墙()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir, worldContent: true);
            Assert.NotEqual(int.MaxValue, a.BossLairCell.X);
            Assert.True(a.SaveGame(1));

            // 复刻 SimHost.load_slot 的跨种子路径:新引擎没有跑 StartNewGame,
            // FinishLoad 必须重新定位巢穴,否则 OverlayBlock 的石墙消失。
            SimEngine b = SimEngine.Create(DataDir(), 20261024, temp.Dir);
            b.WorldContentEnabled = true;
            Assert.True(b.LoadGame(1), b.LastLoadError);
            Assert.Equal(a.BossLairCell, b.BossLairCell);
            Cell wall = new Cell(a.BossLairCell.X + 4, a.BossLairCell.Y);
            Assert.Equal(BlockIds.Stone, b.WorldCore.OverlayBlock(wall));
        }

        // ==================== 5. 成就:读档仍解锁且计数不重置 ====================

        [Fact]
        public void 成就达成_存档读档_仍解锁且计数不重置()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = NewEngine(temp.Dir, achievements: true);
            // 内容表稳定句柄:47 = ach:wood_tycoon（累计获得 50 木材）。
            Assert.True(a.Content.TryGetAchievement(WoodTycoonAchievement, out AchievementDto dto));
            Assert.Equal("木业巨贾", dto.Name);

            ushort wood = a.Content.ItemIdOf("item:wood");
            a.GrantItem(a.Player, wood, 50);
            a.Tick();

            const ushort ReachTemperateAchievement = 51; // ach:reach_temperate（出生群系）
            Assert.True(a.Achievements.IsUnlocked(WoodTycoonAchievement));
            Assert.True(a.Achievements.IsUnlocked(ReachTemperateAchievement));
            Assert.Equal(2, a.Achievements.UnlockedCount);
            Assert.Equal(50, a.Achievements.ProgressOf(WoodTycoonAchievement, 0));
            Assert.True(a.SaveGame(1));

            SimEngine b = LoadNew(temp.Dir, achievements: true);
            Assert.True(b.Achievements.IsUnlocked(WoodTycoonAchievement));
            Assert.True(b.Achievements.IsUnlocked(ReachTemperateAchievement));
            Assert.Equal(2, b.Achievements.UnlockedCount);
            Assert.Equal(50, b.Achievements.ProgressOf(WoodTycoonAchievement, 0)); // 计数未重置

            // 解锁后继续获得同类物品:计数封顶、不重复解锁。
            b.GrantItem(b.Player, b.Content.ItemIdOf("item:wood"), 10);
            b.Tick();
            Assert.True(b.Achievements.IsUnlocked(WoodTycoonAchievement));
            Assert.Equal(2, b.Achievements.UnlockedCount);
            Assert.Equal(50, b.Achievements.ProgressOf(WoodTycoonAchievement, 0));
        }
    }
}
