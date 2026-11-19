using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using DomainItem = SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// M0 集成测试(04 各域 M0 子集 + 08 §8.6 交付标准):
    /// 战斗闭环、被动级联、投射物技能、确定性回归。
    /// </summary>
    public class IntegrationTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 12345)
        {
            var engine = SimEngine.Create(DataDir(), seed);
            // 固定困难档:这些用例测战斗/掉落/刷怪的既有平衡,不依赖 P0.5 的默认难度。
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0), 0, 0, 0,
                engine.Content.DifficultyIdOf("difficulty:hard"));
            return engine;
        }

        [Fact]
        public void 开档_玩家与怪物就位()
        {
            SimEngine engine = NewEngine();
            Assert.True(engine.Player.IsValid);
            Assert.True(engine.Monster.IsValid);
            Assert.Equal(2, engine.World.AliveCount);
            engine.Tick();
            Assert.Equal(2, engine.World.AliveCount);

            // 玩家满血 = 50 + 12×5 + 30(tenacity)= 140
            Assert.Equal(Fp32.FromInt(140).Raw, engine.World.Get<CompStats>(engine.Player).Hp.Raw);
            // 怪物 = 50 + 8×5 = 90
            Assert.Equal(Fp32.FromInt(90).Raw, engine.World.Get<CompStats>(engine.Monster).Hp.Raw);
        }

        [Fact]
        public void 极端坐标MoveTo_不崩溃且位置不变()
        {
            SimEngine engine = NewEngine(seed: 9877);
            Cell before = engine.World.Get<CompPosition>(engine.Player).Cell;
            // C1 契约:极端坐标必须被丢弃,不能溢出 Chebyshev / 超大 stackalloc。
            engine.EnqueueCommand(new SimCommand(CommandIds.MoveTo, engine.Player, int.MinValue, int.MinValue));
            engine.Tick();
            Assert.True(engine.Entities.IsAlive(engine.Player));
            Assert.Equal(before, engine.World.Get<CompPosition>(engine.Player).Cell);
        }

        [Fact]
        public void 开档_按选择生成种族与职业()
        {
            // 默认开档 = human(非可选基准)+ farmer(被动不改属性)。
            SimEngine engine = NewEngine();
            Assert.Equal(engine.Content.RaceIdOf("race:human"), engine.Entities.RaceOf(engine.Player));
            Assert.Equal(engine.Content.ClassIdOf("class:farmer"), engine.Entities.ClassOf(engine.Player));

            // 显式选择:精灵 + 剑士。
            SimEngine picked = SimEngine.Create(DataDir(), 987654);
            ushort elf = picked.Content.RaceIdOf("race:elf");
            ushort swordsman = picked.Content.ClassIdOf("class:swordsman");
            picked.StartNewGame(new Cell(0, 0), new Cell(1, 0), elf, swordsman, 5);
            Assert.Equal(elf, picked.Entities.RaceOf(picked.Player));
            Assert.Equal(swordsman, picked.Entities.ClassOf(picked.Player));
            Assert.Equal((ushort)5, picked.Entities.SpriteOf(picked.Player));
            // 精灵体质 12 - gather_light_step 5 → 满血 = 50 + 12×5 - 5 = 105。
            Assert.Equal(Fp32.FromInt(105).Raw, picked.World.Get<CompStats>(picked.Player).Hp.Raw);
        }

        [Fact]
        public void M0战斗闭环_平A击杀掉落回收()
        {
            SimEngine engine = NewEngine(seed: 4242);
            int killCount = 0, lootCount = 0, hitCount = 0;
            engine.Bus.Subscribe(EventIds.Kill, (in SimEvent ev) => killCount++);
            engine.Bus.Subscribe(EventIds.LootDropped, (in SimEvent ev) => lootCount++);
            engine.Bus.Subscribe(EventIds.Hit, (in SimEvent ev) => hitCount++);

            ushort goldId = engine.Content.ItemIdOf("item:gold");
            int goldBefore = engine.Items.Count(engine.Player, goldId);
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));

            for (int i = 0; i < 600 && engine.World.Exists(engine.Monster); i++)
                engine.Tick();

            Assert.Equal(1, killCount);                       // 击杀归因一次
            Assert.Equal(1, lootCount);                       // 掉落一次(单条目表)
            Assert.True(hitCount >= 6);                       // 90 血 / 15 攻 = 6 击
            Assert.False(engine.World.Exists(engine.Monster)); // 死亡实体 tick 末回收
            Assert.True(engine.World.Exists(engine.Player));
            // M4:掉落生成地面物品(死者格),不再直接入背包;拾取见下方用例。
            Assert.True(engine.Items.GroundItemCount > 0, "击杀掉落应生成地面物品");
            Assert.Equal(goldBefore, engine.Items.Count(engine.Player, goldId));
        }

        [Fact]
        public void M5_松开左键_停止自动平A()
        {
            SimEngine engine = NewEngine(seed: 4243);
            int playerHits = 0;
            engine.Bus.Subscribe(EventIds.Hit, (in SimEvent ev) =>
            {
                if (ev.Source == engine.Player) playerHits++;
            });

            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));
            engine.EnqueueCommand(new SimCommand(CommandIds.StopAttack, engine.Player, 0, 0));
            for (int i = 0; i < 300; i++) engine.Tick();

            Assert.Equal(0, playerHits);
            Assert.True(engine.World.Exists(engine.Monster));
        }

        [Fact]
        public void M5_拆除玩家方块_扣工具耐久()
        {
            SimEngine engine = NewEngine(seed: 4244);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            ushort floor = engine.Content.ItemIdOf("item:wood_floor");
            engine.GrantItem(engine.Player, pick, 1);
            engine.GrantItem(engine.Player, floor, 1);

            Cell pc = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell target = pc;
            for (int r = 1; r <= 4 && target == pc; r++)
                for (int dy = -r; dy <= r && target == pc; dy++)
                    for (int dx = -r; dx <= r && target == pc; dx++)
                    {
                        var c = new Cell(pc.X + dx, pc.Y + dy);
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        if (!engine.WorldCore.IsCellLoaded(c)) continue;
                        if (SimCore.Domain.WorldCore.WorldCore.IsBlocked(engine.WorldCore.GetBlock(c))) continue;
                        if (engine.WorldCore.GetOverride(c) != 0) continue;
                        target = c;
                    }
            Assert.NotEqual(pc, target);

            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, engine.Player,
                target.X, target.Y, 5));
            engine.Tick();
            Assert.Equal((ushort)5, engine.WorldCore.GetOverride(target));

            int before = DurabilityOf(engine, pick);
            Assert.True(before > 0);
            engine.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, engine.Player,
                target.X, target.Y, pick));
            engine.Tick();
            Assert.Equal((ushort)0, engine.WorldCore.GetOverride(target));
            Assert.Equal(before - 1, DurabilityOf(engine, pick));
        }

        private static int DurabilityOf(SimEngine engine, ushort item)
        {
            Span<DomainItem.ItemStackView> buf = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, buf);
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == item) return buf[i].Durability;
            return 0;
        }

        [Fact]
        public void M4_翻滚_位移与无敌帧()
        {
            SimEngine engine = NewEngine();
            Cell start = engine.World.Get<CompPosition>(engine.Player).Cell;
            int[][] dirs =
            {
                new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 },
                new[] { 1, 1 }, new[] { -1, -1 }, new[] { 1, -1 }, new[] { -1, 1 },
            };
            int dx = 0, dy = 0;
            bool found = false;
            foreach (int[] d in dirs)
            {
                bool ok = true;
                for (int i = 1; i <= 2; i++)
                {
                    var c = new Cell(start.X + d[0] * i, start.Y + d[1] * i);
                    if (!engine.WorldCore.IsCellLoaded(c)) { ok = false; break; }
                    ushort block = engine.WorldCore.GetBlock(c);
                    if (block == 0 || block == 2 || block == 7) { ok = false; break; } // Air/石/石砖
                }
                if (!ok) continue;
                dx = d[0];
                dy = d[1];
                found = true;
                break;
            }
            Assert.True(found, "出生点附近无可用翻滚方向");

            Fp32 hp0 = engine.World.Get<CompStats>(engine.Player).Hp;
            engine.EnqueueCommand(new SimCommand(CommandIds.DodgeRoll, engine.Player, dx, dy));
            engine.Tick();
            Cell moved = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.NotEqual(start, moved);
            Assert.True(engine.Entities.IsAlive(engine.Player));

            // 无敌帧内伤害被拒绝。
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint dh = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default,
                Fp32.FromInt(50), dh));
            engine.Tick();
            Assert.Equal(hp0.Raw, engine.World.Get<CompStats>(engine.Player).Hp.Raw);

            // 冷却中再次翻滚无效。
            for (int i = 0; i < 10; i++) engine.Tick();
            Cell after = engine.World.Get<CompPosition>(engine.Player).Cell;
            engine.EnqueueCommand(new SimCommand(CommandIds.DodgeRoll, engine.Player, -dx, -dy));
            engine.Tick();
            Assert.Equal(after, engine.World.Get<CompPosition>(engine.Player).Cell);
        }

        [Fact]
        public void 野怪_超出最大追击距离后不再攻击并返回()
        {
            SimEngine engine = NewEngine(seed: 13579);
            EntityId monster = engine.Monster;
            ushort goblin = engine.Content.RaceIdOf("race:goblin");
            Assert.True(engine.Content.TryGetRace(goblin, out RaceDto race));
            Assert.True(race.MaxChaseDistance > 0);

            ref CompAI ai = ref engine.World.Get<CompAI>(monster);
            var home = new Cell(ai.HomeX, ai.HomeY);
            Cell far = new Cell(home.X + race.MaxChaseDistance + 1, home.Y);
            engine.World.Get<CompPosition>(monster).Cell = far;
            // 玩家站到怪物相邻格:若没有追击距离限制,怪物会立即攻击。
            engine.World.Get<CompPosition>(engine.Player).Cell = new Cell(far.X - 1, far.Y);
            int hpBefore = engine.World.Get<CompStats>(engine.Player).Hp.Raw;

            for (int i = 0; i < 10; i++) engine.Tick();

            Assert.Equal(hpBefore, engine.World.Get<CompStats>(engine.Player).Hp.Raw);
            Cell now = engine.World.Get<CompPosition>(monster).Cell;
            int dist = Math.Max(Math.Abs(now.X - home.X), Math.Abs(now.Y - home.Y));
            Assert.True(dist <= race.MaxChaseDistance + 1, "超出追击距离后应停止远离巢穴");
        }

        [Fact]
        public void 移除城镇NPC_玩家与怪物保留()
        {
            SimEngine engine = NewEngine();
            EntityId player = engine.Player;
            EntityId monster = engine.Monster;
            Assert.Equal(4, engine.SpawnTownNpcs(new Cell(0, 0)));
            Assert.Equal(4, engine.NpcCount);
            Assert.Equal(4, engine.RemoveTownNpcs());
            Assert.Equal(0, engine.NpcCount);
            Assert.True(engine.Entities.IsAlive(player));
            Assert.True(engine.Entities.IsAlive(monster));
        }

        [Fact]
        public void M4_自然刷怪_按配额生成野生怪物()
        {
            SimEngine engine = NewEngine();
            engine.SetNaturalSpawnsEnabled(true);
            // 出生区块是安全区,自然刷怪不会在该区块内生成。
            Assert.True(engine.WorldCore.IsSpawnSafeChunk(new Cell(0, 0)));
            Assert.False(engine.WorldCore.IsSpawnSafeChunk(new Cell(32, 0)));
            // 先清掉开档怪物(避免它干扰计数/击杀玩家)。
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint dh = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Monster, default,
                Fp32.FromInt(9999), dh));
            engine.Tick();
            engine.Tick();
            Assert.Equal(0, engine.WildMonsterCount);

            // 跑过 2 个刷怪间隔(120 tick),期间治疗玩家避免被新怪打死。
            for (int i = 0; i < 130; i++)
            {
                engine.Tick();
                if (i % 20 != 0) continue;
                engine.Arena.Reset();
                var heal = new DamagePayload(DamageType.True, 0);
                uint hh = engine.Arena.Alloc(heal);
                engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default,
                    Fp32.FromInt(-200), hh));
            }
            Assert.True(engine.WildMonsterCount >= 1, "应自然生成野生怪物");
            Assert.True(engine.WildMonsterCount <= 5, "野生怪物不应超过配额");
        }

        [Fact]
        public void M4_耐久_攻击消耗与破损卸下()
        {
            SimEngine engine = NewEngine();
            ushort book = engine.Content.ItemIdOf("item:book_smithing");
            engine.GrantItem(engine.Player, book, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.UseItem, engine.Player, book, 0));
            engine.Tick();
            ushort sword = engine.Content.ItemIdOf("item:iron_sword");
            engine.GrantItem(engine.Player, sword, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Equip, engine.Player, sword, 0));
            engine.Tick();
            Assert.Equal(sword, engine.Items.GetEquipped(engine.Player, 1));

            int DurabilityOf()
            {
                Span<DomainItem.ItemStackView> buf = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
                int n = engine.Items.CopyInventory(engine.Player, buf);
                for (int i = 0; i < n; i++)
                    if (buf[i].ItemId == sword) return buf[i].Durability;
                return -1;
            }
            Assert.Equal(250, DurabilityOf());

            // 平 A 消耗 1 点耐久(首次 tick 只设攻击计时)。
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));
            for (int i = 0; i < 40 && DurabilityOf() == 250; i++) engine.Tick();
            Assert.True(DurabilityOf() < 250, "平 A 应消耗武器耐久");

            // 磨损归零 → 物品移除 + 自动卸下。
            engine.Arena.Reset();
            var wear = new DurabilityWearPayload(sword, 9999);
            uint wh = engine.Arena.Alloc(wear);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, engine.Player, engine.Player,
                Fp32.Zero, wh));
            engine.Tick();
            Assert.Equal((ushort)0, engine.Items.GetEquipped(engine.Player, 1));
            Span<DomainItem.ItemStackView> buf = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int count = engine.Items.CopyInventory(engine.Player, buf);
            for (int i = 0; i < count; i++)
                Assert.NotEqual(sword, buf[i].ItemId);
        }

        [Fact]
        public void M4_武器技能轨_装备追加卸下移除()
        {
            SimEngine engine = NewEngine();
            ushort book = engine.Content.ItemIdOf("item:book_smithing");
            engine.GrantItem(engine.Player, book, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.UseItem, engine.Player, book, 0));
            engine.Tick();

            ref CompSkills skills = ref engine.World.Get<CompSkills>(engine.Player);
            byte classCount = skills.ClassCount;
            Assert.Equal(2, classCount); // 10 个职业统一 2 个占位技能槽
            Assert.Equal(classCount, skills.Count);

            ushort sword = engine.Content.ItemIdOf("item:iron_sword");
            Assert.NotEqual((ushort)0, sword);
            engine.GrantItem(engine.Player, sword, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Equip, engine.Player, sword, 0));
            engine.Tick();
            skills = ref engine.World.Get<CompSkills>(engine.Player);
            Assert.Equal(classCount + 1, skills.Count);
            Assert.Equal(engine.Content.SkillIdOf("skill:hui_zhan"), skills.Slots[classCount].SkillRef);

            engine.EnqueueCommand(new SimCommand(CommandIds.Unequip, engine.Player, 1, 0));
            engine.Tick();
            skills = ref engine.World.Get<CompSkills>(engine.Player);
            Assert.Equal(classCount, skills.Count);
        }

        [Fact]
        public void M5_单击立即攻击_首击不等冷却()
        {
            SimEngine engine = NewEngine();
            int hp0 = engine.World.Get<CompStats>(engine.Monster).Hp.Raw;
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttackNow, engine.Player,
                (int)engine.Monster.Value, 0));
            engine.Tick();
            int hp1 = engine.World.Get<CompStats>(engine.Monster).Hp.Raw;
            Assert.True(hp1 < hp0);
            // 冷却内连点不额外结算(防连点绕过攻速)。
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttackNow, engine.Player,
                (int)engine.Monster.Value, 0));
            engine.Tick();
            Assert.Equal(hp1, engine.World.Get<CompStats>(engine.Monster).Hp.Raw);
        }

        [Fact]
        public void M4_施法时间_读条完成后才结算()
        {
            SimEngine engine = NewEngine();
            // 眩晕怪物,避免其反击打断读条。
            ushort stun = engine.Content.StatusIdOf("status:stun");
            Assert.NotEqual((ushort)0, stun);
            engine.Arena.Reset();
            var apply = new StatusApplyPayload(stun, 600, 1, StatusModes.Apply, engine.Player);
            uint sh = engine.Arena.Alloc(apply);
            engine.Bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, engine.Monster, engine.Player,
                Fp32.Zero, sh));
            engine.Tick();

            // 锁定目标 → 施放槽位 0(蓄力斩,cast_time=20)。
            Assert.True(engine.GrantSkill(engine.Content.SkillIdOf("skill:xu_li")));
            Assert.True(engine.SetActiveSkill(0, engine.Content.SkillIdOf("skill:xu_li")));
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));
            engine.Tick();
            engine.EnqueueCommand(new SimCommand(CommandIds.CastSkill, engine.Player, 0, 0));
            engine.Tick();
            Assert.True(engine.Combat.IsCasting(engine.Player));

            Fp32 hp0 = engine.World.Get<CompStats>(engine.Monster).Hp;
            for (int i = 0; i < 10; i++) engine.Tick();
            Assert.True(engine.Combat.IsCasting(engine.Player));
            Assert.Equal(hp0.Raw, engine.World.Get<CompStats>(engine.Monster).Hp.Raw);

            for (int i = 0; i < 15; i++) engine.Tick();
            Assert.False(engine.Combat.IsCasting(engine.Player));
            Assert.True(engine.World.Get<CompStats>(engine.Monster).Hp.Raw < hp0.Raw);
        }

        [Fact]
        public void M4_丢弃_地面掉落与自动拾取()
        {
            SimEngine engine = NewEngine();
            ushort gold = engine.Content.ItemIdOf("item:gold");
            engine.GrantItem(engine.Player, gold, 5);
            int before = engine.Items.Count(engine.Player, gold);
            Assert.True(before >= 5);

            engine.EnqueueCommand(new SimCommand(CommandIds.DropItem, engine.Player, gold, 2));
            engine.Tick();
            Assert.Equal(before - 2, engine.Items.Count(engine.Player, gold));
            Assert.Equal(1, engine.Items.GroundItemCount);

            // 保护期 30 tick 内不拾取;之后同格自动拾取。
            for (int i = 0; i < 20; i++) engine.Tick();
            Assert.Equal(1, engine.Items.GroundItemCount);
            for (int i = 0; i < 20; i++) engine.Tick();
            Assert.Equal(before, engine.Items.Count(engine.Player, gold));
            Assert.Equal(0, engine.Items.GroundItemCount);
        }

        [Fact]
        public void 致死伤害_不被on_damaged回血复活()
        {
            SimEngine engine = NewEngine(seed: 7);
            int died = 0;
            engine.Bus.Subscribe(EventIds.EntityDied, (in SimEvent ev) => died++);

            // 9999 致死:last_stand 的 on_damaged 治疗必须被死亡锁拒之门外
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint h = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default, Fp32.FromInt(9999), h));

            Assert.False(engine.Entities.IsAlive(engine.Player));
            Assert.Equal(0, engine.World.Get<CompStats>(engine.Player).Hp.Raw);
            Assert.Equal(1, died);
        }

        [Fact]
        public void 玩家死亡_背包掉落原地_复活点满血复活()
        {
            SimEngine engine = NewEngine(seed: 4246);
            // 把测试怪物挪远,避免复活后立刻被打。
            engine.World.Get<CompPosition>(engine.Monster).Cell = new Cell(20, 20);

            ushort gold = engine.Content.ItemIdOf("item:gold");
            ushort sword = engine.Content.ItemIdOf("item:iron_sword");
            engine.GrantItem(engine.Player, gold, 7);
            engine.GrantItem(engine.Player, sword, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Equip, engine.Player, sword, 0));
            engine.Tick();

            // 死在远处,复活点仍是出生点。
            Cell deathCell = new Cell(3, 0);
            engine.World.Get<CompPosition>(engine.Player).Cell = deathCell;
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint h = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default, Fp32.FromInt(9999), h));
            engine.Tick();

            Assert.False(engine.Entities.IsAlive(engine.Player));
            Assert.Equal(0, engine.Items.Count(engine.Player, gold));
            Assert.True(engine.Items.GroundItemCount >= 1, "死亡背包应落到地面");

            Assert.True(engine.RespawnPlayer());
            Assert.True(engine.Entities.IsAlive(engine.Player));
            Assert.Equal(new Cell(0, 0), engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.Equal(engine.Entities.GetMaxHp(engine.Player).Raw,
                engine.World.Get<CompStats>(engine.Player).Hp.Raw);
            Assert.Equal(Fp32.One.Raw, engine.World.Get<CompNeeds>(engine.Player).Hunger.Raw);
        }

        [Fact]
        public void 被动级联_on_damaged绝境回血()
        {
            SimEngine engine = NewEngine(seed: 7);
            int damagedCount = 0;
            engine.Bus.Subscribe(EventIds.EntityDamaged, (in SimEvent ev) => damagedCount++);

            // 一次 110 伤害:140 → 30(<30%)→ last_stand 治愈 +8 → 38
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.Physical, 0);
            uint h = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default, Fp32.FromInt(110), h));

            Assert.Equal(1, damagedCount);
            Assert.Equal(Fp32.FromInt(38).Raw, engine.World.Get<CompStats>(engine.Player).Hp.Raw);
        }

        [Fact]
        public void 投射物技能_fei_shi命中伤害()
        {
            SimEngine engine = NewEngine(seed: 99);
            // 固定玩家/怪物位置:玩家 (0,0),怪物 7 格外(超出 AI 追击半径 6,在技能射程 8 内)。
            engine.World.Get<CompPosition>(engine.Player).Cell = new Cell(0, 0);
            engine.World.Get<CompPosition>(engine.Monster).Cell = new Cell(7, 0);
            engine.World.Remove<CompAI>(engine.Monster); // 固定靶:关闭 AI 移动,验证投射物命中

            Assert.True(engine.GrantSkill(engine.Content.SkillIdOf("skill:fei_shi")));
            Assert.True(engine.SetActiveSkill(0, engine.Content.SkillIdOf("skill:fei_shi")));
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));
            engine.EnqueueCommand(new SimCommand(CommandIds.CastSkill, engine.Player, 0, 0));

            Fp32 monsterHpBefore = engine.World.Get<CompStats>(engine.Monster).Hp;

            // 投射物速度 0.4 格/tick × 距离 ~7 → ~18 tick 到达;跑到 100 tick
            for (int i = 0; i < 100; i++)
                engine.Tick();

            Assert.True(engine.World.Get<CompStats>(engine.Monster).Hp.Raw < monsterHpBefore.Raw,
                "fei_shi 命中后怪物血量应下降");
            // 蓝耗 2:80 → 78
            Assert.Equal(Fp32.FromInt(78).Raw, engine.World.Get<CompStats>(engine.Player).Mp.Raw);
        }

        [Fact]
        public void 确定性回归_同种子同命令同状态()
        {
            // QA-TEST-001 精神:同种子 + 同命令序列 → 状态逐位一致
            SimEngine a = NewEngine(seed: 20261022);
            SimEngine b = NewEngine(seed: 20261022);

            for (int i = 0; i < 120; i++)
            {
                if (i == 0)
                {
                    a.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, a.Player, (int)a.Monster.Value, 0));
                    b.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, b.Player, (int)b.Monster.Value, 0));
                }
                a.Tick();
                b.Tick();
            }

            Assert.Equal(a.TickCount, b.TickCount);
            Assert.Equal(a.World.Get<CompStats>(a.Player).Hp.Raw, b.World.Get<CompStats>(b.Player).Hp.Raw);
            Assert.Equal(a.World.Get<CompStats>(a.Monster).Hp.Raw, b.World.Get<CompStats>(b.Monster).Hp.Raw);
            Assert.Equal(a.World.Get<CompPosition>(a.Monster).Cell, b.World.Get<CompPosition>(b.Monster).Cell);
            Assert.Equal(a.World.Get<CompStats>(a.Player).StatHash, b.World.Get<CompStats>(b.Player).StatHash);
            Assert.Equal(a.Snapshot.Count, b.Snapshot.Count);
        }

        [Fact]
        public void 状态链_护盾吸收与consume()
        {
            SimEngine engine = NewEngine(seed: 5);

            // 给怪物施加 3 层护盾(每层 8 → 池 24)
            engine.Arena.Reset();
            ushort shield = engine.Content.StatusIdOf("status:shield");
            var apply = new StatusApplyPayload(shield, -1, 3, StatusModes.Apply, default);
            uint h = engine.Arena.Alloc(apply);
            engine.Bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, engine.Monster, default, Fp32.FromInt(shield), h));
            Assert.Equal(3, StatusEffectStack_TotalStacks(engine, engine.Monster, shield));

            // 玩家平 A(属性上调后单次 > 2 层池):第 1 击仍全吸收 → 不掉血,护盾耗尽
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));
            for (int i = 0; i < 35; i++) engine.Tick(); // 平 A 间隔 30 tick,第 1 击在 tick 30
            Assert.Equal(Fp32.FromInt(90).Raw, engine.World.Get<CompStats>(engine.Monster).Hp.Raw);
            Assert.Equal(0, StatusEffectStack_TotalStacks(engine, engine.Monster, shield));

            // 第 2 击(tick 60):护盾已耗尽 → 掉血
            for (int i = 0; i < 30; i++) engine.Tick();
            Assert.True(engine.World.Get<CompStats>(engine.Monster).Hp.Raw < Fp32.FromInt(90).Raw);
            Assert.Equal(0, StatusEffectStack_TotalStacks(engine, engine.Monster, shield));
        }

        private static int StatusEffectStack_TotalStacks(SimEngine engine, EntityId id, ushort statusId)
        {
            ref CompStatuses statuses = ref engine.World.Get<CompStatuses>(id);
            int total = 0;
            for (int i = 0; i < statuses.Count; i++)
                if (statuses.Entries[i].StatusId == statusId) total += statuses.Entries[i].Stacks;
            return total;
        }
    }
}
