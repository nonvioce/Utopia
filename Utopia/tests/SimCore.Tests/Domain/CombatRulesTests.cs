using System;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>战斗与技能调参表:数值、缺表回退、多行/除数/可选字段校验。</summary>
    public class CombatRulesTests
    {
        private static string DataDir()
        {
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));
        }

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_combat_rules_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static void WriteRulesFile(string dataDir, string json)
        {
            string rulesDir = Path.Combine(dataDir, "rules");
            Directory.CreateDirectory(rulesDir);
            File.WriteAllText(Path.Combine(rulesDir, "combat.json"), json);
        }

        [Fact]
        public void 规则表_战斗调参与旧公式一致()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(50, db.CombatRules.HpBase);
            Assert.Equal(5, db.CombatRules.HpPerConstitution);
            Assert.Equal(20, db.CombatRules.MpBase);
            Assert.Equal(5, db.CombatRules.MpPerIntellect);
            Assert.Equal(5, db.CombatRules.AttackBase);
            Assert.Equal(1, db.CombatRules.AttackPerStrength);
            Assert.Equal(4, db.CombatRules.ArmorDivisor);
            Assert.Equal(4, db.CombatRules.ResistDivisor);
            Assert.Equal(100, db.CombatRules.MovePerAgilityDivisor);
            Assert.Equal(30, db.CombatRules.BasicAttackIntervalTicks);
            Assert.Equal(Fp32.FromRatio(1, 5).Raw, db.CombatRules.MoveBase.Raw);
            Assert.Equal(Fp32.FromRatio(1, 20).Raw, db.CombatRules.CritBase.Raw);
            Assert.Equal(Fp32.FromRatio(3, 2).Raw, db.CombatRules.CritMult.Raw);
            Assert.Equal(Fp32.FromRatio(1, 10).Raw, db.CombatRules.CooldownMultMin.Raw);
            Assert.Equal(Fp32.FromInt(3).Raw, db.CombatRules.CooldownMultMax.Raw);
            Assert.Equal(Fp32.FromRatio(1, 10).Raw, db.CombatRules.CostMultMin.Raw);
            Assert.Equal(Fp32.FromInt(3).Raw, db.CombatRules.CostMultMax.Raw);
        }

        [Fact]
        public void 规则表_缺表回退与旧常量一致()
        {
            CombatRulesDto d = CombatRulesDto.Default;
            Assert.Equal(50, d.HpBase);
            Assert.Equal(5, d.HpPerConstitution);
            Assert.Equal(20, d.MpBase);
            Assert.Equal(5, d.MpPerIntellect);
            Assert.Equal(5, d.AttackBase);
            Assert.Equal(1, d.AttackPerStrength);
            Assert.Equal(4, d.ArmorDivisor);
            Assert.Equal(4, d.ResistDivisor);
            Assert.Equal(100, d.MovePerAgilityDivisor);
            Assert.Equal(30, d.BasicAttackIntervalTicks);
            Assert.Equal(Fp32.FromRatio(1, 5).Raw, d.MoveBase.Raw);
            Assert.Equal(Fp32.FromRatio(1, 20).Raw, d.CritBase.Raw);
            Assert.Equal(Fp32.FromRatio(3, 2).Raw, d.CritMult.Raw);
            Assert.Equal(Fp32.FromRatio(1, 10).Raw, d.CostMultMin.Raw);
            Assert.Equal(Fp32.FromInt(3).Raw, d.CostMultMax.Raw);
        }

        [Fact]
        public void 规则表_缺失时ContentDB使用默认值()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                Directory.Delete(Path.Combine(data, "rules"), recursive: true);

                ContentDB db = ContentDB.Load(data);
                Assert.Empty(db.Errors);
                Assert.Equal(CombatRulesDto.Default.HpBase, db.CombatRules.HpBase);
                Assert.Equal(CombatRulesDto.Default.MoveBase.Raw, db.CombatRules.MoveBase.Raw);
                Assert.Equal(CombatRulesDto.Default.CritBase.Raw, db.CombatRules.CritBase.Raw);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void 规则表_多行报错()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string rulesDir = Path.Combine(data, "rules");
                Directory.CreateDirectory(rulesDir);
                File.WriteAllText(Path.Combine(rulesDir, "a.json"),
                    "{\"id\":\"rules:a\",\"hp_base\":50,\"hp_per_constitution\":5," +
                    "\"mp_base\":20,\"mp_per_intellect\":5,\"attack_base\":5,\"attack_per_strength\":1," +
                    "\"armor_divisor\":4,\"resist_divisor\":4,\"move_per_agility_divisor\":100," +
                    "\"basic_attack_interval_ticks\":30}");
                File.WriteAllText(Path.Combine(rulesDir, "b.json"),
                    "{\"id\":\"rules:b\",\"hp_base\":50,\"hp_per_constitution\":5," +
                    "\"mp_base\":20,\"mp_per_intellect\":5,\"attack_base\":5,\"attack_per_strength\":1," +
                    "\"armor_divisor\":4,\"resist_divisor\":4,\"move_per_agility_divisor\":100," +
                    "\"basic_attack_interval_ticks\":30}");

                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("只允许一行"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData("armor_divisor", 0)]
        [InlineData("armor_divisor", -1)]
        [InlineData("resist_divisor", 0)]
        [InlineData("resist_divisor", -1)]
        [InlineData("move_per_agility_divisor", 0)]
        [InlineData("move_per_agility_divisor", -1)]
        public void 规则表_除数必须为正(string field, int badValue)
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                int oldValue = field == "move_per_agility_divisor" ? 100 : 4;
                string json = "{\"id\":\"rules:bad\",\"hp_base\":50,\"hp_per_constitution\":5," +
                    "\"mp_base\":20,\"mp_per_intellect\":5,\"attack_base\":5,\"attack_per_strength\":1," +
                    "\"armor_divisor\":4,\"resist_divisor\":4,\"move_per_agility_divisor\":100," +
                    "\"basic_attack_interval_ticks\":30}";
                json = json.Replace("\"" + field + "\":" + oldValue, "\"" + field + "\":" + badValue);
                WriteRulesFile(data, json);

                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains(field) && e.Contains("> 0"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void 规则表_可选字段缺失时使用默认值()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string json = "{\"id\":\"rules:minimal\",\"hp_base\":50,\"hp_per_constitution\":5," +
                    "\"mp_base\":20,\"mp_per_intellect\":5,\"attack_base\":5,\"attack_per_strength\":1," +
                    "\"armor_divisor\":4,\"resist_divisor\":4,\"move_per_agility_divisor\":100," +
                    "\"basic_attack_interval_ticks\":30}";
                WriteRulesFile(data, json);

                ContentDB db = ContentDB.Load(data);
                Assert.Empty(db.Errors);
                Assert.Equal(CombatRulesDto.Default.MoveBase.Raw, db.CombatRules.MoveBase.Raw);
                Assert.Equal(CombatRulesDto.Default.CritBase.Raw, db.CombatRules.CritBase.Raw);
                Assert.Equal(CombatRulesDto.Default.CritMult.Raw, db.CombatRules.CritMult.Raw);
                Assert.Equal(CombatRulesDto.Default.CooldownMultMin.Raw, db.CombatRules.CooldownMultMin.Raw);
                Assert.Equal(CombatRulesDto.Default.CooldownMultMax.Raw, db.CombatRules.CooldownMultMax.Raw);
                Assert.Equal(CombatRulesDto.Default.CostMultMin.Raw, db.CombatRules.CostMultMin.Raw);
                Assert.Equal(CombatRulesDto.Default.CostMultMax.Raw, db.CombatRules.CostMultMax.Raw);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
