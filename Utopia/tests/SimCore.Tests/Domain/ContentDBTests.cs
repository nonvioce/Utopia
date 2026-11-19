using System;
using System.IO;
using System.Text.Json;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>ContentDB 测试(02 §2.6 / 05 §5.3:数据表加载、校验、句柄解析)。</summary>
    public class ContentDBTests
    {
        private static string DataDir()
        {
            // 测试进程工作目录 = bin/Debug/net8.0 → 上溯 5 级到仓库根
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));
        }

        [Fact]
        public void 加载数据表_零错误()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
        }

        [Fact]
        public void 玩家可选种族与职业_数据标记()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            Assert.True(db.TryGetRace(db.RaceIdOf("race:human"), out RaceDto human));
            Assert.False(human.PlayerSelectable); // NPC 基底:不可作为玩家开局
            Assert.Equal("race:human", human.StringId);
            Assert.Equal("race.human", human.NameKey);
            Assert.NotEmpty(human.Description);

            Assert.True(db.TryGetRace(db.RaceIdOf("race:goblin"), out RaceDto goblin));
            Assert.False(goblin.PlayerSelectable); // 野怪基底:不可作为玩家开局
            Assert.True(goblin.MaxChaseDistance > 0);
            Assert.True(db.TryGetRace(db.RaceIdOf("race:ogre_king"), out RaceDto ogre));
            Assert.False(ogre.PlayerSelectable); // Boss 种族不可作为玩家开局
            Assert.True(ogre.MaxChaseDistance > 0);

            // 10 个可选种族:四维总点 ≥50(强)/46-49(中)/<46(弱),各带 1-3 个被动
            string[] raceIds =
            {
                "race:dragonkin", "race:dwarf", "race:elf", "race:gnome", "race:half_giant",
                "race:halfling", "race:myconid", "race:orc", "race:ratfolk", "race:undead",
            };
            int strong = 0, mid = 0, weak = 0;
            foreach (string id in raceIds)
            {
                Assert.True(db.TryGetRace(db.RaceIdOf(id), out RaceDto race), id);
                Assert.True(race.PlayerSelectable, id);
                Assert.NotEmpty(race.Description);
                Assert.InRange(race.Passives.Length, 1, 3);
                int total = race.Str + race.Agi + race.Int + race.Vit;
                if (total >= 50) strong++;
                else if (total >= 46) mid++;
                else weak++;
            }
            Assert.Equal(5, strong);
            Assert.Equal(2, mid);
            Assert.Equal(3, weak);

            // 10 个可选职业:各 1 个被动 + 2 个占位技能槽
            string[] classIds =
            {
                "class:arcanist", "class:farmer", "class:guardian", "class:herder", "class:merchant",
                "class:miner", "class:ranger", "class:swordsman", "class:tinker", "class:vagrant",
            };
            foreach (string id in classIds)
            {
                Assert.True(db.TryGetClass(db.ClassIdOf(id), out ClassDto cls), id);
                Assert.True(cls.PlayerSelectable, id);
                Assert.NotEmpty(cls.Description);
                Assert.Single(cls.Passives);
                Assert.Equal(2, cls.SkillSlots.Length);
            }

            // 可选集合恰好这 10 个(开档界面不多不少)
            int selectableRaces = 0, selectableClasses = 0;
            for (ushort h = 1; db.TryGetRace(h, out RaceDto r); h++)
                if (r.PlayerSelectable) selectableRaces++;
            for (ushort h = 1; db.TryGetClass(h, out ClassDto c); h++)
                if (c.PlayerSelectable) selectableClasses++;
            Assert.Equal(10, selectableRaces);
            Assert.Equal(10, selectableClasses);
        }

        [Fact]
        public void 物品材料与耐久字段()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetItem(db.ItemIdOf("item:iron_sword"), out ItemDto sword));
            Assert.Equal("iron", sword.Material);
            Assert.Equal(250, sword.Durability);
            Assert.True(db.TryGetItem(db.ItemIdOf("item:stone_pickaxe"), out ItemDto pick));
            Assert.Equal("stone", pick.Material);
            Assert.Equal(120, pick.Durability);
        }

        [Fact]
        public void 对话表_按NPC角色加载()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetDialogueByRole(2, out DialogueDto merchant)); // 商人
            Assert.NotEmpty(merchant.Nodes);
            Assert.True(db.TryGetDialogueByRole(1, out DialogueDto farmer)); // 农民
            Assert.NotEmpty(farmer.Nodes);
            Assert.True(db.TryGetDialogueByRole(3, out DialogueDto guard)); // 守卫
            Assert.NotEmpty(guard.Nodes);
        }

        [Fact]
        public void 伤害类型乘数表_按防御标签生效()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            ushort cold = db.DamageTagIdOf("damage_tag:cold");
            Assert.NotEqual((ushort)0, cold);
            Assert.True(db.TryGetStatus(db.StatusIdOf("status:cold"), out StatusDto status));
            Assert.Equal(cold, status.DamageTag);

            Assert.Equal(Fp32.Parse("0.90").Raw, db.GetTypeMultiplier(DamageType.Physical, cold).Raw);
            Assert.Equal(Fp32.Parse("1.15").Raw, db.GetTypeMultiplier(DamageType.Magic, cold).Raw);
            Assert.Equal(Fp32.One.Raw, db.GetTypeMultiplier(DamageType.Magic, 0).Raw);
        }

        [Fact]
        public void 群系表_气候与散布()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(7, db.BiomeCount);

            ushort temperate = db.BiomeIdOf("biome:temperate");
            ushort desert = db.BiomeIdOf("biome:desert");
            ushort ruins = db.BiomeIdOf("biome:ruins");
            Assert.True(temperate > 0 && desert > 0 && ruins > 0);

            Assert.True(db.TryGetBiome(temperate, out BiomeDto t));
            Assert.Equal(BiomeCategory.Temperate, t.Category);
            Assert.Equal(1, t.TempBand);
            Assert.Equal(1, t.HumBand);
            Assert.True(t.HasScatter); // 温带已改为显式散布表
            Assert.NotEmpty(t.Scatter);
            Assert.Equal("temperate", t.Ground);

            Assert.True(db.TryGetBiome(desert, out BiomeDto d));
            Assert.Equal(BiomeCategory.Extreme, d.Category);
            Assert.Equal(2, d.TempBand);
            Assert.Equal(0, d.HumBand);
            Assert.Equal("desert", d.Ground);
            Assert.True(d.HasScatter);
            Assert.NotEmpty(d.Scatter);

            ushort oak = db.GatherableIdOf("gatherable:oak_small");
            Assert.DoesNotContain(d.Scatter, e => e.Gatherable == oak); // 沙漠不散布橡树

            Assert.True(db.TryGetBiome(ruins, out BiomeDto r));
            Assert.True(r.HasScatter);
            Assert.Empty(r.Scatter); // 遗迹不散布采集物
        }

        [Fact]
        public void 采集物_多段采集字段()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            ushort oakSmall = db.GatherableIdOf("gatherable:oak_small");
            ushort redFlower = db.GatherableIdOf("gatherable:red_flower");
            Assert.True(db.TryGetGatherable(oakSmall, out GatherableDto oak));
            Assert.True(db.TryGetGatherable(redFlower, out GatherableDto flower));
            Assert.True(oak.HarvestCharges >= 2);
            Assert.Equal((byte)1, flower.HarvestCharges);
        }

        [Fact]
        public void 句柄解析与引用完整()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            // 种族/职业
            ushort human = db.RaceIdOf("race:human");
            ushort farmer = db.ClassIdOf("class:farmer");
            Assert.NotEqual((ushort)0, human);
            Assert.NotEqual((ushort)0, farmer);
            Assert.True(db.TryGetRace(human, out RaceDto race));
            Assert.Equal(12, race.Str);
            Assert.Equal(2, race.Passives.Length); // tenacity + last_stand
            Assert.True(db.TryGetClass(farmer, out ClassDto cls));
            Assert.Single(cls.Passives);

            // 被动:human_tenacity = stat_mod 静态被动,效果 stat_add hp_max 30
            uint tenacity = db.PassiveIdOf("passive:human_tenacity");
            Assert.NotEqual(0u, tenacity);
            Assert.True(db.TryGetPassive(tenacity, out PassiveDto passive));
            Assert.Equal(TriggerPoint.StatMod, passive.Trigger);
            Assert.Single(passive.Effects);
            Assert.Equal(EffectPrimitive.StatAdd, passive.Effects[0].Primitive);
            Assert.Equal((ushort)Components.StatKey.MaxHp, passive.Effects[0].StatKey);
            Assert.Equal(Fp32.FromInt(30).Raw, passive.Effects[0].Value.Raw);

            // 统一技能表:fei_shi = 指向性投射物(新内容,替代已删除的旧 9 主动)
            ushort feiShi = db.SkillIdOf("skill:fei_shi");
            Assert.True(db.TryGetSkill(feiShi, out SkillDto skill));
            Assert.Equal(SkillKind.Active, skill.Kind);
            Assert.Equal(3, skill.BaseMaxLevel);
            Assert.True(skill.ProjectileSpeed.Raw > 0);
            Assert.Single(skill.Effects);
            Assert.Equal(EffectPrimitive.Damage, skill.Effects[0].Primitive);
            Assert.Equal(Fp32.FromInt(6).Raw, skill.Effects[0].Value.Raw);

            // 被动与主动共用一张表:human_tenacity 也能按技能句柄查询
            Assert.True(db.TryGetSkill((ushort)tenacity, out SkillDto passiveSkill));
            Assert.Equal(SkillKind.Passive, passiveSkill.Kind);
            Assert.Equal(SkillTier.Special, passiveSkill.Tier);

            // 掉落表:goblin 首条目 item:gold(权重 100);M1 追加锻造书稀有掉落
            uint loot = db.LootTableIdOf("loot:goblin");
            Assert.True(db.TryGetLootTable(loot, out LootTableDto table));
            Assert.Equal(2, table.Entries.Length);
            Assert.Equal(100, table.Entries[0].Weight);
            Assert.Equal(db.ItemIdOf("item:gold"), table.Entries[0].ItemId);
            Assert.True(table.Entries[1].Rare);
        }

        [Fact]
        public void 采集内容扩展_基底工具门槛与句柄稳定()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            // 旧内容句柄冻结(旧存档中的物品/配方/掉落表/采集物句柄继续有效)
            Assert.Equal((ushort)2, db.ItemIdOf("item:berry"));
            Assert.Equal((ushort)21, db.ItemIdOf("item:stone_pickaxe"));
            Assert.Equal((ushort)1, db.GatherableIdOf("gatherable:berry_bush"));
            Assert.Equal((ushort)13, db.RecipeIdOf("recipe:wood_floor"));
            Assert.Equal(2u, db.LootTableIdOf("loot:goblin"));

            // 石基底矿脉 + 工具/熟练度门槛
            ushort rock = db.GatherableIdOf("gatherable:rock_boulder");
            Assert.True(db.TryGetGatherable(rock, out GatherableDto rockDto));
            Assert.Equal(GatherableScatterBase.Stone, rockDto.ScatterBase);
            Assert.Equal(1, rockDto.ToolTier);

            ushort gold = db.GatherableIdOf("gatherable:gold_vein");
            Assert.True(db.TryGetGatherable(gold, out GatherableDto goldDto));
            Assert.Equal(2, goldDto.ToolTier);
            Assert.True(goldDto.ProficiencyReq >= 30);

            // 野生作物:草基底,掉落对应作物 + 种子
            ushort wildWheat = db.GatherableIdOf("gatherable:wild_wheat");
            Assert.True(db.TryGetGatherable(wildWheat, out GatherableDto wheatDto));
            Assert.Equal(GatherableScatterBase.Grass, wheatDto.ScatterBase);
            Assert.Equal((ushort)40, wheatDto.TerrainId);
            Assert.True(db.TryGetLootTable(wheatDto.LootTableId, out LootTableDto wheatLoot));
            Assert.Contains(wheatLoot.Entries, e => e.ItemId == db.ItemIdOf("item:wheat"));

            // 铁镐为 T2 工具
            Assert.True(db.TryGetItem(db.ItemIdOf("item:iron_pickaxe"), out ItemDto pickaxe));
            Assert.Equal(2, pickaxe.ToolTier);
        }

        [Fact]
        public void 句柄连续_无空洞()
        {
            // 句柄数组按 handle-1 落位;内容构建/CI 循环依赖 1..N 连续。
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            int itemFiles = Directory.GetFiles(Path.Combine(DataDir(), "items"), "*.json").Length;
            int itemHandles = 0;
            for (ushort h = 1; db.TryGetItem(h, out _); h++) itemHandles++;
            Assert.Equal(itemFiles, itemHandles);

            int gatherableFiles = Directory.GetFiles(Path.Combine(DataDir(), "gatherables"), "*.json").Length;
            int gatherableHandles = 0;
            for (ushort h = 1; db.TryGetGatherable(h, out _); h++) gatherableHandles++;
            Assert.Equal(gatherableFiles, gatherableHandles);

            int lootFiles = Directory.GetFiles(Path.Combine(DataDir(), "loot_tables"), "*.json").Length;
            int lootHandles = 0;
            for (uint h = 1; db.TryGetLootTable(h, out _); h++) lootHandles++;
            Assert.Equal(lootFiles, lootHandles);

            int recipeFiles = Directory.GetFiles(Path.Combine(DataDir(), "recipes"), "*.json").Length;
            int recipeHandles = 0;
            for (ushort h = 1; db.TryGetRecipe(h, out _); h++) recipeHandles++;
            Assert.Equal(recipeFiles, recipeHandles);

            // 被动句柄 uint 且数组下标 = 句柄-1:中间有空号会静默错位(TryGet 拿到别人的被动)
            int passiveFiles = Directory.GetFiles(Path.Combine(DataDir(), "passives"), "*.json").Length;
            int passiveHandles = 0;
            for (uint h = 1; db.TryGetPassive(h, out _); h++) passiveHandles++;
            Assert.Equal(passiveFiles, passiveHandles);
        }

        [Fact]
        public void 被动句柄显式且跨运行一致()
        {
            // 手写被动 1-4 显式冻结;生成被动由 gen_passive_content.py 写显式 handle。
            ContentDB a = ContentDB.Load(DataDir());
            ContentDB b = ContentDB.Load(DataDir());
            uint p1 = a.PassiveIdOf("passive:goblin_ferocity");
            uint p2 = a.PassiveIdOf("passive:human_tenacity");
            Assert.True(p1 < p2);
            Assert.Equal(p1, b.PassiveIdOf("passive:goblin_ferocity"));
        }

        [Fact]
        public void 存档引用表_句柄必须显式冻结()
        {
            // 存到存档的 race/class/passive/status/mutation 句柄必须写死在数据里,
            // 否则未来新增 ID 会按字典序重排句柄,旧存档静默指向别的内容。
            foreach (string table in new[] { "races", "classes", "skills", "items", "achievements", "passives", "statuses", "mutations" })
            {
                string dir = Path.Combine(DataDir(), table);
                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                    Assert.True(doc.RootElement.TryGetProperty("handle", out JsonElement handle),
                        $"{Path.GetFileName(file)} 缺显式 handle");
                    Assert.True(handle.GetInt32() >= 1, $"{Path.GetFileName(file)} handle 必须 ≥1");
                }
            }
        }

        [Fact]
        public void 种田v2_句柄冻结与肥料表()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(1, db.CropOfSeed(db.ItemIdOf("item:wheat_seed")));
            Assert.Equal(2, db.CropOfSeed(db.ItemIdOf("item:apple_seed")));
            Assert.Equal(28, db.CropOfSeed(db.ItemIdOf("item:yellow_bell_pepper_seed")));
            Assert.Equal(1, db.FertilizerOfItem(db.ItemIdOf("item:fertilizer")));
            Assert.True(db.TryGetFertilizer(2, out FertilizerDto quality));
            Assert.Equal(1, quality.QualityBoost);
            Assert.True(db.TryGetFertilizer(3, out FertilizerDto speed));
            Assert.True(speed.SpeedPct.Raw > 0);
        }

        [Fact]
        public void 缺失目录_报错不崩()
        {
            ContentDB db = ContentDB.Load(Path.Combine(DataDir(), "不存在"));
            Assert.NotEmpty(db.Errors);
        }
    }
}
