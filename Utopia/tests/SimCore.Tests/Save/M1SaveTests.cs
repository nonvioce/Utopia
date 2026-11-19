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
    /// <summary>
    /// M1 存档系统验收:全量实体往返、损坏回退、迁移链、自动存档、故障注入。
    /// </summary>
    public partial class M1SaveTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_m1_" + Guid.NewGuid().ToString("N"));

        private static SimEngine NewEngine(string root, ulong seed = 20261024)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed, root);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        [Fact]
        public void 存档往返_实体位置需求物品驯服与天气()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                EntityId player = a.Player;
                EntityId monster = a.Monster;
                Assert.True(monster.IsValid);

                // 移动 + 状态变化
                a.EnqueueCommand(new SimCommand(CommandIds.MoveTo, player, 2, 0));
                for (int i = 0; i < 60; i++) a.Tick();
                Cell moved = a.World.Get<CompPosition>(player).Cell;

                ref CompNeeds needs = ref a.World.Get<CompNeeds>(player);
                needs.Hunger = Fp32.FromRatio(2, 5);
                needs.Thirst = Fp32.FromRatio(3, 10);
                needs.BodyTemp = Fp32.FromInt(12);

                ref CompStats stats = ref a.World.Get<CompStats>(player);
                Fp32 maxHp = a.Entities.GetMaxHp(player);
                stats.Hp = maxHp * Fp32.FromRatio(1, 2);

                // 物品：装备/可放置/消耗品
                ushort sword = a.Content.ItemIdOf("item:iron_sword");
                a.GrantItem(player, sword, 1);
                a.GrantItem(player, a.Content.ItemIdOf("item:wood_floor"), 5);
                a.GrantItem(player, a.Content.ItemIdOf("item:bandage"), 2);

                // 知识(熟练度途径,免书本)+ 装备 → 永久修正入档
                a.Arena.Reset();
                var knowledge = new DomainItem.KnowledgePayload(
                    a.Content.KnowledgeIdOf("knowledge:smithing"), DomainItem.KnowledgeSources.Proficiency);
                uint kh = a.Arena.Alloc(knowledge);
                a.Bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, player, player, Fp32.Zero, kh));
                a.EnqueueCommand(new SimCommand(CommandIds.Equip, player, sword, 0));
                a.Tick();
                int attackWithSword = a.Entities.GetStat(player, StatKey.Attack).Raw;
                Assert.Equal(sword, a.Items.GetEquipped(player, 1));

                // 驯服怪物（直接挂组件 + 移除野生回收规则，模拟抓捕成功后的持久态）
                if (a.World.Has<CompDespawnRule>(monster)) a.World.Remove<CompDespawnRule>(monster);
                a.World.Add(monster, new CompTaming
                {
                    Tameness = Fp32.FromRatio(3, 4), Tamer = player, EscapeCooldown = 1,
                });

                for (int i = 0; i < 10; i++) a.Tick();
                ulong savedTick = a.TickCount;
                int savedHunger = a.World.Get<CompNeeds>(player).Hunger.Raw;
                WeatherLike weather = new WeatherLike(a.WorldCore.Weather);
                Assert.True(a.SaveGame(1));

                // 新引擎（同种子/存档根）读档
                SimEngine b = NewEngine(root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(savedTick, b.TickCount);
                Assert.Equal(player, b.Player);

                Assert.True(b.World.Exists(player));
                Assert.Equal(moved, b.World.Get<CompPosition>(player).Cell);
                Assert.Equal(savedHunger, b.World.Get<CompNeeds>(player).Hunger.Raw);
                Assert.Equal(stats.Hp.Raw, b.World.Get<CompStats>(player).Hp.Raw);
                Assert.Equal(1, b.Items.Count(player, b.Content.ItemIdOf("item:iron_sword")));
                Assert.Equal(5, b.Items.Count(player, b.Content.ItemIdOf("item:wood_floor")));
                Assert.Equal(2, b.Items.Count(player, b.Content.ItemIdOf("item:bandage")));
                Assert.Equal(sword, b.Items.GetEquipped(player, 1));
                Assert.Equal(attackWithSword, b.Entities.GetStat(player, StatKey.Attack).Raw);

                Assert.True(b.World.Exists(monster));
                Assert.True(b.World.Has<CompTaming>(monster));
                Assert.Equal(player, b.World.Get<CompTaming>(monster).Tamer);
                Assert.False(b.World.Has<CompDespawnRule>(monster));

                WeatherLike restored = new WeatherLike(b.WorldCore.Weather);
                Assert.Equal(weather, restored);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 存档往返_玩家外观选择()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = SimEngine.Create(DataDir(), 20261024, root);
                ushort goblin = a.Content.RaceIdOf("race:goblin");
                ushort farmer = a.Content.ClassIdOf("class:farmer");
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0), goblin, farmer, 7);
                Assert.Equal((ushort)7, a.Entities.SpriteOf(a.Player));
                Assert.True(a.SaveGame(1));

                SimEngine b = SimEngine.Create(DataDir(), 20261024, root);
                Assert.True(b.LoadGame(1));
                Assert.Equal((ushort)7, b.Entities.SpriteOf(b.Player));
                Assert.Equal(goblin, b.Entities.RaceOf(b.Player));
                Assert.Equal(farmer, b.Entities.ClassOf(b.Player));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 损坏存档_自动回退最近备份()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                for (int i = 0; i < 5; i++) a.Tick();
                Assert.True(a.SaveGame(1));
                ulong firstTick = a.TickCount;

                for (int i = 0; i < 100; i++) a.Tick();
                Assert.True(a.SaveGame(1)); // 覆盖前备份第一份

                string meta = Path.Combine(root, "slot1", "meta.json");
                string text = File.ReadAllText(meta);
                int idx = text.IndexOf("\"checksum\":\"", StringComparison.Ordinal);
                Assert.True(idx > 0);
                int valueStart = idx + "\"checksum\":\"".Length;
                char flipped = text[valueStart] == '0' ? '1' : '0';
                text = text.Substring(0, valueStart) + flipped + text.Substring(valueStart + 1);
                File.WriteAllText(meta, text);

                SimEngine b = NewEngine(root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(firstTick, b.TickCount);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 损坏且无备份_读档失败且不破坏当前状态()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                a.Tick();
                Assert.True(a.SaveGame(1));
                string meta = Path.Combine(root, "slot1", "meta.json");
                File.WriteAllText(meta, "{\"version\":2,\"broken\":");

                SimEngine b = NewEngine(root);
                Cell before = b.World.Get<CompPosition>(b.Player).Cell;
                Assert.False(b.LoadGame(1));
                Assert.True(b.World.Exists(b.Player)); // 失败前不重置
                Assert.Equal(before, b.World.Get<CompPosition>(b.Player).Cell);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 转移_目标满时原子回滚不复制物品()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId from = e.Player;
            EntityId to = e.Monster;
            ushort berry = e.Content.ItemIdOf("item:berry");
            ushort pickaxe = e.Content.ItemIdOf("item:stone_pickaxe");
            e.GrantItem(from, berry, 10);
            e.GrantItem(to, pickaxe, 96); // 96 个不可堆叠物品占满槽位
            Assert.Equal(96, e.Items.CopyInventory(to, new DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots]));

            e.Arena.Reset();
            var payload = new DomainItem.TransferPayload(from, to, berry, 10, DomainItem.TransferReasons.Reward);
            uint h = e.Arena.Alloc(payload);
            e.Bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, from, Fp32.Zero, h));
            e.Tick();

            Assert.Equal(10, e.Items.Count(from, berry)); // 回滚:源不丢
            Assert.Equal(0, e.Items.Count(to, berry));    // 目标未部分入账
        }

        [Fact]
        public void 地面掉落_随存档往返()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                ushort berry = a.Content.ItemIdOf("item:berry");
                a.GrantItem(a.Player, berry, 3);
                a.EnqueueCommand(new SimCommand(CommandIds.DropItem, a.Player, berry, 3));
                a.Tick();
                Assert.Equal(0, a.Items.Count(a.Player, berry));
                Assert.Equal(1, a.Items.GroundItemCount);
                Assert.True(a.SaveGame(1));

                SimEngine b = NewEngine(root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(1, b.Items.GroundItemCount);
                Assert.Equal(0, b.Items.Count(b.Player, berry));

                // 保护期结束后同格自动拾取。
                for (int i = 0; i < 40; i++) b.Tick();
                Assert.Equal(3, b.Items.Count(b.Player, berry));
                Assert.Equal(0, b.Items.GroundItemCount);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 死亡态_拒绝手动与自动存档()
        {
            string root = TempRoot();
            try
            {
                SimEngine e = NewEngine(root);
                e.EnableAutoSave(3, 30);
                e.Arena.Reset();
                var dmg = new DamagePayload(SimCore.Mech.DamageType.True, 0);
                uint h = e.Arena.Alloc(dmg);
                e.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, e.Player, default, Fp32.FromInt(9999), h));
                for (int i = 0; i < 5; i++) e.Tick();
                Assert.False(e.Entities.IsAlive(e.Player));

                Assert.False(e.SaveGame(1));
                Assert.False(e.SaveExists(1));
                for (int i = 0; i < 60; i++) e.Tick();
                Assert.False(e.SaveExists(3)); // 自动存档同样跳过
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 应用期故障_回滚到读档前内存状态()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                EntityId p = a.Player;
                ushort gold = a.Content.ItemIdOf("item:gold");
                for (int i = 0; i < 20; i++) a.Tick();
                Assert.True(a.SaveGame(1));
                int beforeGold = a.Items.Count(p, gold);
                Cell beforeCell = a.World.Get<CompPosition>(p).Cell;

                // 构造"校验和有效但应用期抛异常"的存档:world.weather_rng 缺 s0/s1
                string metaPath = Path.Combine(root, "slot1", "meta.json");
                JsonObject doc = JsonNode.Parse(File.ReadAllText(metaPath))!.AsObject();
                doc.Remove("checksum");
                ((JsonObject)doc["world"]!)["weather_rng"] = new JsonObject();
                var backend = new JsonFileBackend(root);
                backend.Write(1, Encoding.UTF8.GetBytes(doc.ToJsonString()), Array.Empty<byte>(), 2);

                Assert.False(a.LoadGame(1));
                Assert.True(a.Entities.IsAlive(p), string.Join(" | ", SimLog.Recent(12)));
                Assert.Equal(beforeCell, a.World.Get<CompPosition>(p).Cell);
                Assert.Equal(beforeGold, a.Items.Count(p, gold));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 存档缺玩家实体_拒绝读档且不破坏当前游戏()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.SaveGame(1));
                string metaPath = Path.Combine(root, "slot1", "meta.json");
                JsonObject doc = JsonNode.Parse(File.ReadAllText(metaPath))!.AsObject();
                doc.Remove("checksum");
                ((JsonArray)((JsonObject)doc["entities"]!)["list"]!).Clear(); // 模拟死亡态坏档
                var backend = new JsonFileBackend(root);
                backend.Write(1, Encoding.UTF8.GetBytes(doc.ToJsonString()), Array.Empty<byte>(), 2);

                SimEngine b = NewEngine(root);
                EntityId player = b.Player;
                Cell before = b.World.Get<CompPosition>(player).Cell;
                Assert.False(b.LoadGame(1));
                Assert.True(b.Entities.IsAlive(player));
                Assert.Equal(before, b.World.Get<CompPosition>(player).Cell);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 死亡态坏档_自动回退最近备份()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                for (int i = 0; i < 5; i++) a.Tick();
                Assert.True(a.SaveGame(1));
                ulong firstTick = a.TickCount;
                for (int i = 0; i < 40; i++) a.Tick();
                Assert.True(a.SaveGame(1)); // 覆盖前备份 tick5

                string metaPath = Path.Combine(root, "slot1", "meta.json");
                JsonObject doc = JsonNode.Parse(File.ReadAllText(metaPath))!.AsObject();
                doc.Remove("checksum");
                ((JsonArray)((JsonObject)doc["entities"]!)["list"]!).Clear();
                var backend = new JsonFileBackend(root);
                backend.Write(1, Encoding.UTF8.GetBytes(doc.ToJsonString()), Array.Empty<byte>(), 2);

                Assert.True(a.LoadGame(1)); // 预检失败 → 回退备份 → 成功
                Assert.Equal(firstTick, a.TickCount);
                Assert.True(a.Entities.IsAlive(a.Player));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 种子不一致_拒绝读档且不破坏当前游戏()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root, 777001);
                a.Tick();
                Assert.True(a.SaveGame(1));
                Assert.True(a.TryGetSaveSeed(1, out ulong savedSeed));
                Assert.Equal(777001UL, savedSeed);

                SimEngine b = NewEngine(root, 777002);
                EntityId player = b.Player;
                Cell before = b.World.Get<CompPosition>(player).Cell;
                Assert.False(b.LoadGame(1));
                Assert.True(b.Entities.IsAlive(player));
                Assert.Equal(before, b.World.Get<CompPosition>(player).Cell);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 旧档v1_拒绝加载()
        {
            string root = TempRoot();
            try
            {
                var backend = new JsonFileBackend(root);
                var v1 = new JsonObject
                {
                    ["version"] = 1,
                    ["entities"] = new JsonObject
                    {
                        ["list"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["id"] = 1u, ["exp"] = 42L, ["level"] = 3,
                                ["proficiencies"] = new JsonObject { ["5"] = 10 },
                                ["mutations"] = new JsonArray(),
                            },
                        },
                    },
                    ["items"] = new JsonObject { ["inventories"] = new JsonObject() },
                };
                byte[] core = Encoding.UTF8.GetBytes(v1.ToJsonString());
                backend.Write(1, core, Array.Empty<byte>(), 1);

                var backups = new DirectoryBackupStore(root);
                var system = new SaveSystem(backend, backups);
                Assert.False(system.TryRead(1, out _));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 自动存档_按间隔写入槽位()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                a.EnableAutoSave(3, 60);
                for (int i = 0; i < 61; i++) a.Tick();
                Assert.True(a.SaveExists(3));
                Assert.True(a.LastAutoSaveTick > 0);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 存档槽_信息查询与删除()
        {
            string root = TempRoot();
            try
            {
                SimEngine engine = NewEngine(root);
                for (int i = 0; i < 30; i++) engine.Tick();
                Assert.True(engine.SaveGame(3));

                SaveSlotInfo info = engine.GetSaveInfo(3);
                Assert.True(info.Exists);
                Assert.True(info.Valid);
                Assert.Equal(20261024UL, info.Seed);
                Assert.True(info.Tick > 0);
                Assert.Equal(SaveSystem.SchemaVersion, info.Version);

                SaveSlotInfo empty = engine.GetSaveInfo(1);
                Assert.False(empty.Exists);
                Assert.False(empty.Valid);

                Assert.True(engine.DeleteSave(3));
                Assert.False(engine.SaveExists(3));
                Assert.False(engine.GetSaveInfo(3).Exists);
                Assert.False(engine.DeleteSave(3)); // 已不存在
                Assert.False(engine.DeleteSave(0)); // 非法槽
                Assert.False(engine.DeleteSave(6));
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 装备_属性生效与卸下精确回滚()
        {
            SimEngine e = NewEngine(TempRoot());
            KillMonster(e);
            EntityId p = e.Player;
            ushort sword = e.Content.ItemIdOf("item:iron_sword");
            ushort book = e.Content.ItemIdOf("item:book_smithing");
            e.GrantItem(p, book, 1);
            e.GrantItem(p, sword, 1);

            // 读书解锁锻造知识（书本来源消耗）
            e.EnqueueCommand(new SimCommand(CommandIds.UseItem, p, book, 0));
            e.Tick();
            Assert.True(e.Items.HasKnowledge(p, e.Content.KnowledgeIdOf("knowledge:smithing")));
            Assert.Equal(0, e.Items.Count(p, book));

            Fp32 baseAttack = e.Entities.GetStat(p, StatKey.Attack);
            e.EnqueueCommand(new SimCommand(CommandIds.Equip, p, sword, 0));
            e.Tick();
            Assert.Equal(sword, e.Items.GetEquipped(p, 1));
            Assert.Equal(baseAttack.Raw + Fp32.FromInt(6).Raw, e.Entities.GetStat(p, StatKey.Attack).Raw);

            e.EnqueueCommand(new SimCommand(CommandIds.Unequip, p, 1, 0));
            e.Tick();
            Assert.Equal(0, e.Items.GetEquipped(p, 1));
            Assert.Equal(baseAttack.Raw, e.Entities.GetStat(p, StatKey.Attack).Raw);
        }

        [Fact]
        public void 建造_消耗携带方块并在拆除时返还()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            ushort floor = e.Content.ItemIdOf("item:wood_floor");
            e.GrantItem(p, floor, 3);

            Cell cell = FindPlaceable(e, p);
            e.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, p, cell.X, cell.Y, 5));
            e.Tick();
            Assert.Equal(5, e.WorldCore.GetBlock(cell));
            Assert.Equal(2, e.Items.Count(p, floor));

            e.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, p, cell.X, cell.Y));
            e.Tick();
            Assert.NotEqual(5, e.WorldCore.GetBlock(cell));
            Assert.Equal(3, e.Items.Count(p, floor));
        }

        [Fact]
        public void 合成_材料消耗与即时产物()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            ushort wood = e.Content.ItemIdOf("item:wood");
            ushort floor = e.Content.ItemIdOf("item:wood_floor");
            e.GrantItem(p, wood, 2);

            ushort recipe = e.Content.RecipeIdOf("recipe:wood_floor");
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipe, 1));
            e.Tick();
            Assert.Equal(1, e.Items.Count(p, wood));
            Assert.Equal(2, e.Items.Count(p, floor));
        }

        [Fact]
        public void 消耗品效果_治疗与状态持续效果()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            e.World.Get<CompStats>(p).Hp = Fp32.FromInt(10);

            ushort bandage = e.Content.ItemIdOf("item:bandage");
            e.GrantItem(p, bandage, 1);
            e.EnqueueCommand(new SimCommand(CommandIds.UseItem, p, bandage, 0));
            e.Tick();
            Assert.Equal(Fp32.FromInt(15).Raw, e.World.Get<CompStats>(p).Hp.Raw);

            // 发热状态 tick_effects 每 tick 0.01 真伤
            e.World.Get<CompStats>(p).Hp = Fp32.FromInt(100);
            e.SurvivalCore.ContractDisease(p, e.Content.StatusIdOf("status:fever"), default, 0);
            bool hasFever = false;
            for (int i = 0; i < 100; i++)
            {
                e.Tick();
                foreach (StatusEntry s in e.Entities.GetStatuses(p))
                    if (s.StatusId == e.Content.StatusIdOf("status:fever")) hasFever = true;
            }
            Assert.True(hasFever);
            Assert.True(e.World.Get<CompStats>(p).Hp.Raw < Fp32.FromInt(100).Raw);
        }

        [Fact]
        public void 疾病_潜伏到期发事件与药物治愈()
        {
            SimEngine e = NewEngine(TempRoot());
            EntityId p = e.Player;
            ushort fever = e.Content.StatusIdOf("status:fever");
            int contracted = 0, cured = 0;
            e.Bus.Subscribe(EventIds.DiseaseContracted, (in SimEvent ev) => contracted++);
            e.Bus.Subscribe(EventIds.DiseaseCured, (in SimEvent ev) => cured++);

            e.SurvivalCore.ContractDisease(p, fever, default, 120);
            for (int i = 0; i < 100; i++) e.Tick();
            Assert.Equal(0, contracted);
            for (int i = 0; i < 30; i++) e.Tick();
            Assert.Equal(1, contracted);
            Assert.True(e.Survival.HasDisease(p, fever));

            ushort salve = e.Content.ItemIdOf("item:herbal_salve");
            e.GrantItem(p, salve, 1);
            e.EnqueueCommand(new SimCommand(CommandIds.UseItem, p, salve, 0));
            e.Tick();
            Assert.Equal(1, cured);
            Assert.False(e.Survival.HasDisease(p, fever));
        }

        [Fact]
        public void 合成_工作站与知识门槛生效()
        {
            SimEngine e = NewEngine(TempRoot());
            KillMonster(e);
            EntityId p = e.Player;
            ushort ironOre = e.Content.ItemIdOf("item:iron_ore");
            ushort stone = e.Content.ItemIdOf("item:stone_ore");
            ushort ingot = e.Content.ItemIdOf("item:iron_ingot");
            ushort kit = e.Content.ItemIdOf("item:forge_kit");
            ushort sword = e.Content.ItemIdOf("item:iron_sword");
            ushort wood = e.Content.ItemIdOf("item:wood");
            e.GrantItem(p, ironOre, 4);
            e.GrantItem(p, stone, 2);
            e.GrantItem(p, wood, 1);

            ushort recipeIngot = e.Content.RecipeIdOf("recipe:iron_ingot");
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipeIngot, 1));
            e.Tick();
            Assert.Equal(0, e.Items.Count(p, ingot)); // 缺锻造工具

            e.GrantItem(p, kit, 1);
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipeIngot, 1));
            for (int i = 0; i < 181; i++) e.Tick();
            Assert.Equal(1, e.Items.Count(p, ingot));

            // 铁剑:知识门槛(先拒后放)
            ushort recipeSword = e.Content.RecipeIdOf("recipe:iron_sword");
            e.GrantItem(p, ingot, 1); // 共 2
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipeSword, 1));
            e.Tick();
            Assert.Equal(0, e.Items.Count(p, sword));

            e.Arena.Reset();
            var knowledge = new DomainItem.KnowledgePayload(
                e.Content.KnowledgeIdOf("knowledge:smithing"), DomainItem.KnowledgeSources.Proficiency);
            uint kh = e.Arena.Alloc(knowledge);
            e.Bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, p, p, Fp32.Zero, kh));
            // M8:铁剑进阶配方需要靠近工作台;先放置工作台方块。
            ushort wbItem = e.Content.ItemIdOf("item:workbench");
            e.GrantItem(p, wbItem, 1);
            Cell wbCell = FindPlaceable(e, p);
            e.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, p, wbCell.X, wbCell.Y, 88));
            e.Tick();
            Assert.Equal(88, e.WorldCore.GetBlock(wbCell));
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipeSword, 1));
            for (int i = 0; i < 301; i++) e.Tick();
            Assert.Equal(1, e.Items.Count(p, sword));
        }

        [Fact]
        public void 建造_未携带方块材料被拒绝()
        {
            SimEngine e = NewEngine(TempRoot());
            Cell cell = FindPlaceable(e, e.Player);
            ushort oldBlock = e.WorldCore.GetBlock(cell);
            e.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, e.Player, cell.X, cell.Y, 5));
            e.Tick();
            Assert.Equal(oldBlock, e.WorldCore.GetBlock(cell));
            Assert.Equal(0, e.WorldCore.GetOverride(cell));
        }

        [Fact]
        public void 工作台_远离拒绝_邻近允许()
        {
            SimEngine e = NewEngine(TempRoot());
            KillMonster(e);
            EntityId p = e.Player;
            ushort sword = e.Content.ItemIdOf("item:iron_sword");
            e.GrantItem(p, e.Content.ItemIdOf("item:iron_ingot"), 2);
            e.GrantItem(p, e.Content.ItemIdOf("item:wood"), 1);
            e.GrantItem(p, e.Content.ItemIdOf("item:forge_kit"), 1);
            var knowledge = new DomainItem.KnowledgePayload(
                e.Content.KnowledgeIdOf("knowledge:smithing"), DomainItem.KnowledgeSources.Proficiency);
            uint kh = e.Arena.Alloc(knowledge);
            e.Bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, p, p, Fp32.Zero, kh));
            ushort recipe = e.Content.RecipeIdOf("recipe:iron_sword");
            Assert.True(e.Content.TryGetRecipe(recipe, out RecipeDto recipeDto));
            Assert.Equal(88, recipeDto.StationBlockId);

            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipe, 1));
            for (int i = 0; i < 301; i++) e.Tick();
            Assert.Equal(0, e.Items.Count(p, sword));

            e.GrantItem(p, e.Content.ItemIdOf("item:workbench"), 1);
            Cell wb = FindPlaceable(e, p);
            e.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, p, wb.X, wb.Y, 88));
            e.Tick();
            Assert.Equal(88, e.WorldCore.GetBlock(wb));
            e.EnqueueCommand(new SimCommand(CommandIds.Craft, p, recipe, 1));
            for (int i = 0; i < 301; i++) e.Tick();
            Assert.Equal(1, e.Items.Count(p, sword));
        }

        [Fact]
        public void 主支线任务_npc_ref与对话一致()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            for (ushort q = 1; db.TryGetQuest(q, out QuestDto quest); q++)
            {
                if (quest.Chain != QuestChain.Main && quest.Chain != QuestChain.Side) continue;
                Assert.False(string.IsNullOrEmpty(quest.NpcRef));
            }
        }

        [Fact]
        public void 庇护_城镇木屋内部为真_屋外为假()
        {
            SimEngine e = NewEngine(TempRoot());
            e.WorldCore.WorldContentEnabled = true;
            Assert.True(e.WorldCore.IsSheltered(new Cell(0, 44)));
            Assert.False(e.WorldCore.IsSheltered(new Cell(0, 47)));
            Assert.Equal(89, e.WorldCore.OverlayBlock(new Cell(-4, 44))); // 村庄任务板已预置
        }

    }
}
