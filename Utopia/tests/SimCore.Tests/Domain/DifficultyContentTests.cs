using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimCore.Content;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>四档难度数据表:默认普通、数值契约、噩梦限制与校验。</summary>
    public class DifficultyContentTests
    {
        private static string DataDir()
        {
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));
        }

        private static string CopyDataToTemp()
        {
            string src = DataDir();
            string dst = Path.Combine(Path.GetTempPath(), "utopia_difficulty_test_" + Guid.NewGuid().ToString("N"));
            CopyDir(src, dst);
            return dst;
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static string DifficultyPath(string dataDir, string id)
        {
            string name = id.Substring("difficulty:".Length) + ".json";
            return Path.Combine(dataDir, "difficulties", name);
        }

        private static void ModifyDifficulty(string dataDir, string id, Action<JsonObject> mutate)
        {
            string path = DifficultyPath(dataDir, id);
            string text = File.ReadAllText(path);
            JsonObject obj = JsonNode.Parse(text)!.AsObject();
            mutate(obj);
            File.WriteAllText(path, obj.ToJsonString());
        }

        [Fact]
        public void 难度_出身强弱标记齐全()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetRace(db.RaceIdOf("race:ratfolk"), out RaceDto rat));
            Assert.Equal(PowerTier.Weak, rat.Tier);
            Assert.True(db.TryGetRace(db.RaceIdOf("race:half_giant"), out RaceDto giant));
            Assert.Equal(PowerTier.Strong, giant.Tier);
            Assert.True(db.TryGetClass(db.ClassIdOf("class:vagrant"), out ClassDto vagrant));
            Assert.Equal(PowerTier.Weak, vagrant.Tier);
            Assert.True(db.TryGetClass(db.ClassIdOf("class:swordsman"), out ClassDto sword));
            Assert.Equal(PowerTier.Strong, sword.Tier);
        }

        [Fact]
        public void 难度_噩梦可用出身至少三种族五职业()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:nightmare"), out DifficultyDto n));
            int races = 0, classes = 0;
            for (ushort h = 1; db.TryGetRace(h, out RaceDto r); h++)
                if (r.PlayerSelectable && n.Allows(r.Tier)) races++;
            for (ushort h = 1; db.TryGetClass(h, out ClassDto c); h++)
                if (c.PlayerSelectable && n.Allows(c.Tier)) classes++;
            Assert.True(races >= 3);
            Assert.True(classes >= 5);
        }

        [Fact]
        public void 难度_玩家可选出身缺少power_tier时报错()
        {
            string data = CopyDataToTemp();
            string racePath = Path.Combine(data, "races", "ratfolk.json");
            string text = File.ReadAllText(racePath);
            JsonObject obj = JsonNode.Parse(text)!.AsObject();
            obj.Remove("power_tier");
            File.WriteAllText(racePath, obj.ToJsonString());
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("ratfolk") && e.Contains("power_tier"));
        }

        [Fact]
        public void 难度_玩家可选职业缺少power_tier时报错()
        {
            string data = CopyDataToTemp();
            string classPath = Path.Combine(data, "classes", "vagrant.json");
            string text = File.ReadAllText(classPath);
            JsonObject obj = JsonNode.Parse(text)!.AsObject();
            obj.Remove("power_tier");
            File.WriteAllText(classPath, obj.ToJsonString());
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("vagrant") && e.Contains("power_tier"));
        }

        [Fact]
        public void 难度表_四档与默认普通()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(4, db.DifficultyCount);
            Assert.Equal("difficulty:normal", db.TryGetDifficulty(db.DefaultDifficultyId, out DifficultyDto normal) ? normal.StringId : "");
            Assert.True(normal.IsDefault);
            Assert.Equal(2, normal.Order);
        }

        [Fact]
        public void 难度表_困难档保持当前数值()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:hard"), out DifficultyDto hard));
            Assert.Equal(Fp32.One.Raw, hard.SurvivalDecayMult.Raw);
            Assert.Equal(Fp32.One.Raw, hard.MonsterStatMult.Raw);
            Assert.Equal(Fp32.One.Raw, hard.PlayerDamageTakenMult.Raw);
            Assert.Equal(Fp32.Zero.Raw, hard.LootBonus.Raw);
            Assert.Equal(Fp32.One.Raw, hard.ExpRateMult.Raw);
            Assert.Equal(5, hard.MonsterMaxCount);
            Assert.Equal(0, hard.MonsterMinDistanceBonus);
            Assert.False(hard.DeathKeepsItems);
            Assert.False(hard.Ironman);
            Assert.Empty(hard.StartingItems);
        }

        [Fact]
        public void 难度表_噩梦只允许劣势出身()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:nightmare"), out DifficultyDto n));
            Assert.True(n.Ironman);
            Assert.Equal(PowerTier.Weak, n.AllowedTiers);
            Assert.Equal(8, n.MonsterMaxCount);
            Assert.Equal(Fp32.FromRatio(150, 100).Raw, n.SurvivalDecayMult.Raw);
        }

        [Fact]
        public void 难度表_校验_order必须从1连续()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o => o["order"] = 5);
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("order 必须从 1 连续"));
        }

        [Fact]
        public void 难度表_校验_order重复()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o => o["order"] = 2);
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("order 2 重复"));
        }

        [Fact]
        public void 难度表_校验_order小于1()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o => o["order"] = 0);
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("order 0 必须 ≥ 1"));
        }

        [Fact]
        public void 难度表_校验_缺少必填数组()
        {
            string[] fields = { "features", "player_passives", "monster_passives", "allowed_power_tiers", "starting_items" };
            foreach (string field in fields)
            {
                string data = CopyDataToTemp();
                ModifyDifficulty(data, "difficulty:easy", o => o.Remove(field));
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains(field));
            }
        }

        [Fact]
        public void 难度表_校验_乘率必须大于0()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o => o["survival_decay_mult"] = "0");
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("survival_decay_mult 必须 > 0"));
        }

        [Fact]
        public void 难度表_校验_未知物品引用()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o =>
                o["starting_items"] = new JsonArray(new JsonObject { ["item"] = "item:does_not_exist", ["count"] = 1 }));
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("item:does_not_exist") && e.Contains("未知物品"));
        }

        [Fact]
        public void 难度表_校验_未知被动引用()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o =>
                o["player_passives"] = new JsonArray("passive:does_not_exist"));
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("passive:does_not_exist") && e.Contains("未知被动"));
        }

        [Fact]
        public void 难度表_校验_未知强度档()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o =>
                o["allowed_power_tiers"] = new JsonArray("weak", "unknown_tier"));
            ContentDB db = ContentDB.Load(data);
            Assert.Contains(db.Errors, e => e.Contains("unknown_tier"));
        }

        [Fact]
        public void 难度表_校验_默认难度数量必须为1()
        {
            string data0 = CopyDataToTemp();
            foreach (string id in new[] { "difficulty:easy", "difficulty:normal", "difficulty:hard", "difficulty:nightmare" })
                ModifyDifficulty(data0, id, o => o["default"] = false);
            ContentDB db0 = ContentDB.Load(data0);
            Assert.Contains(db0.Errors, e => e.Contains("必须恰好有一个 default=true(当前 0)"));

            string data2 = CopyDataToTemp();
            foreach (string id in new[] { "difficulty:easy", "difficulty:normal", "difficulty:hard", "difficulty:nightmare" })
                ModifyDifficulty(data2, id, o => o["default"] = false);
            ModifyDifficulty(data2, "difficulty:easy", o => o["default"] = true);
            ModifyDifficulty(data2, "difficulty:hard", o => o["default"] = true);
            ContentDB db2 = ContentDB.Load(data2);
            Assert.Contains(db2.Errors, e => e.Contains("必须恰好有一个 default=true(当前 2)"));
        }

        [Fact]
        public void 难度表_无默认时回退到最小order()
        {
            string data = CopyDataToTemp();
            foreach (string id in new[] { "difficulty:easy", "difficulty:normal", "difficulty:hard", "difficulty:nightmare" })
                ModifyDifficulty(data, id, o => o["default"] = false);
            ContentDB db = ContentDB.Load(data);
            Assert.NotEmpty(db.Errors);
            Assert.Equal(db.DifficultyIdOf("difficulty:easy"), db.DefaultDifficultyId);
        }

        [Fact]
        public void 难度表_缺省_spawn昼夜默认为true()
        {
            string data = CopyDataToTemp();
            ModifyDifficulty(data, "difficulty:easy", o =>
            {
                o.Remove("spawn_day");
                o.Remove("spawn_night");
            });
            ContentDB db = ContentDB.Load(data);
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:easy"), out DifficultyDto easy));
            Assert.True(easy.SpawnDay);
            Assert.True(easy.SpawnNight);
        }

        [Fact]
        public void 难度表_Dto_Allows按掩码判断()
        {
            DifficultyDto dto = new DifficultyDto(1, "difficulty:test", false, 1, "", "", "",
                Array.Empty<string>(), Fp32.One, Fp32.One, Fp32.One, 5, true, true, 0, 0,
                Fp32.One, Fp32.Zero, Fp32.One, Fp32.One, Fp32.One, false, false,
                Array.Empty<StartingItem>(), Array.Empty<uint>(), Array.Empty<uint>(),
                PowerTier.Weak | PowerTier.Standard);
            Assert.True(dto.Allows(PowerTier.Weak));
            Assert.True(dto.Allows(PowerTier.Standard));
            Assert.False(dto.Allows(PowerTier.Strong));
            Assert.False(dto.Allows(PowerTier.Weak | PowerTier.Strong));
        }

        [Fact]
        public void 难度表_DifficultyRules_From拷贝字段()
        {
            DifficultyDto dto = new DifficultyDto(1, "difficulty:test", false, 2, "", "", "",
                Array.Empty<string>(), Fp32.FromRatio(7, 10), Fp32.One, Fp32.One, 3, false, true, 1, 2,
                Fp32.FromRatio(9, 10), Fp32.Zero, Fp32.One, Fp32.One, Fp32.One, true, false,
                new[] { new StartingItem(1, 2) }, new[] { 3u }, new[] { 4u }, PowerTier.Weak);
            DifficultyRules rules = DifficultyRules.From(in dto);
            Assert.Equal(dto.SurvivalDecayMult.Raw, rules.SurvivalDecayMult.Raw);
            Assert.Equal(dto.MonsterMaxCount, rules.MonsterMaxCount);
            Assert.Equal(dto.SpawnDay, rules.SpawnDay);
            Assert.Equal(dto.SpawnNight, rules.SpawnNight);
            Assert.Equal(dto.DeathKeepsItems, rules.DeathKeepsItems);
            Assert.Equal(dto.Ironman, rules.Ironman);
            Assert.Single(rules.StartingItems);
            Assert.Single(rules.PlayerPassives);
            Assert.Single(rules.MonsterPassives);
        }

        [Fact]
        public void 难度表_DifficultyRules_Hard为当前平衡()
        {
            DifficultyRules h = DifficultyRules.Hard;
            Assert.Equal(Fp32.One.Raw, h.SurvivalDecayMult.Raw);
            Assert.Equal(Fp32.One.Raw, h.MonsterStatMult.Raw);
            Assert.Equal(Fp32.One.Raw, h.PlayerDamageTakenMult.Raw);
            Assert.Equal(Fp32.Zero.Raw, h.LootBonus.Raw);
            Assert.Equal(Fp32.One.Raw, h.ExpRateMult.Raw);
            Assert.Equal(Fp32.One.Raw, h.NodeDensityMult.Raw);
            Assert.Equal(Fp32.One.Raw, h.NodeRespawnMult.Raw);
            Assert.Equal(Fp32.One.Raw, h.MonsterSpawnIntervalMult.Raw);
            Assert.Equal(5, h.MonsterMaxCount);
            Assert.Equal(0, h.MonsterMinDistanceBonus);
            Assert.Equal(0, h.MonsterMaxDistanceBonus);
            Assert.True(h.SpawnDay);
            Assert.True(h.SpawnNight);
            Assert.False(h.DeathKeepsItems);
            Assert.False(h.Ironman);
            Assert.Empty(h.StartingItems);
            Assert.Empty(h.PlayerPassives);
            Assert.Empty(h.MonsterPassives);
        }

        [Fact]
        public void 噩梦_伤害生命治疗金币与生存参数()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:nightmare"), out DifficultyDto dto));
            Assert.Equal(Fp32.FromRatio(3, 2).Raw, dto.SurvivalDecayMult.Raw);
            Assert.Equal(Fp32.FromRatio(3, 2).Raw, dto.MonsterStatMult.Raw);
            Assert.Equal(Fp32.FromInt(2).Raw, dto.PlayerDamageTakenMult.Raw);
            Assert.Equal(Fp32.FromRatio(1, 2).Raw, dto.HealMult.Raw);
            Assert.Equal(30, dto.GoldLossPct);
            Assert.False(dto.SleepAllowed);
            Assert.True(dto.Ironman);
        }
    }
}
