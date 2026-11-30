using System;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B2b-1c S3c:data/npc_info 加载容错(评审 #2/#4/#5)。
    /// ai_schedule.json 根节点非对象不得打崩启动;目录内无关 json 不得当角色表解析;
    /// roles 元素非对象不得抛 InvalidOperationException;临时目录必须随用例清理。
    /// </summary>
    public class NpcInfoContentTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        /// <summary>临时数据目录路径(只算路径;目录创建/拷贝在用例的 try 内完成)。</summary>
        private static string NewTempDataDir()
            => Path.Combine(Path.GetTempPath(), "utopia_npcinfo_test_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        [Fact]
        public void 调度表_解析生效且根节点非对象时回落默认值()
        {
            string data = NewTempDataDir();
            try
            {
                CopyDir(DataDir(), data);
                string schedule = Path.Combine(data, "npc_info", "ai_schedule.json");

                // 先写非默认但合法的值:证明加载器真的解析了这张表。
                // (仓库 data 里的 5/8/600/5/5 与 Default 完全一致,整表被跳过也会「绿」。)
                File.WriteAllText(schedule,
                    "{\"explicitYieldPeriod\":7,\"maxExplicitAttempts\":3,"
                    + "\"explicitTaskBudgetTicks\":120,\"starvationThreshold\":2,"
                    + "\"safePointBlockLimit\":4}");
                ContentDB parsed = ContentDB.Load(data);
                Assert.Equal(7, parsed.AiSchedule.ExplicitYieldPeriod);
                Assert.Equal(3, parsed.AiSchedule.MaxExplicitAttempts);
                Assert.Equal(120, parsed.AiSchedule.ExplicitTaskBudgetTicks);
                Assert.Equal(2, parsed.AiSchedule.StarvationThreshold);
                Assert.Equal(4, parsed.AiSchedule.SafePointBlockLimit);

                // 数组根:TryGetProperty 会抛 InvalidOperationException(不是 JsonException)。
                File.WriteAllText(schedule, "[]");
                ContentDB fallback = ContentDB.Load(data); // 旧实现会直接抛出,测试红
                Assert.Equal(AiScheduleDto.DefaultExplicitYieldPeriod, fallback.AiSchedule.ExplicitYieldPeriod);
                Assert.Equal(AiScheduleDto.DefaultMaxExplicitAttempts, fallback.AiSchedule.MaxExplicitAttempts);
                Assert.Equal(AiScheduleDto.DefaultExplicitTaskBudgetTicks, fallback.AiSchedule.ExplicitTaskBudgetTicks);
                Assert.Equal(AiScheduleDto.DefaultStarvationThreshold, fallback.AiSchedule.StarvationThreshold);
                Assert.Equal(AiScheduleDto.DefaultSafePointBlockLimit, fallback.AiSchedule.SafePointBlockLimit);
            }
            finally
            {
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }

        [Fact]
        public void 角色表_目录内无关json不影响启动()
        {
            string data = NewTempDataDir();
            try
            {
                CopyDir(DataDir(), data);
                string dir = Path.Combine(data, "npc_info");
                File.WriteAllText(Path.Combine(dir, "notes.json"), "{\"note\":\"无关文件\"}");
                File.WriteAllText(Path.Combine(dir, "broken.json"), "{ 不是合法 json");
                ContentDB db = ContentDB.Load(data);
                // 旧实现会把这两个文件当角色表解析,产生 hard error → 启动拒绝。
                Assert.DoesNotContain(db.Errors, e => e.Contains("notes.json"));
                Assert.DoesNotContain(db.Errors, e => e.Contains("broken.json"));
                // 真正的角色表仍应正常解析。
                Assert.True(db.TryGetNpcInfo(1, out NpcInfoDto role1));
                Assert.NotEmpty(role1.Truths);
            }
            finally
            {
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }

        [Fact]
        public void 角色表_roles元素非对象不抛()
        {
            string data = NewTempDataDir();
            try
            {
                CopyDir(DataDir(), data);
                // 旧实现对非对象元素直接 TryGetProperty → InvalidOperationException
                // (不是 JsonException),逃出 catch 后从 ContentDB.Load 抛出。
                File.WriteAllText(Path.Combine(data, "npc_info", "roles.json"),
                    "{\"roles\":[\"farmer\"]}");
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("roles 元素必须是对象"));
            }
            finally
            {
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }
        [Fact]
        public void 角色表_lie_chance畸形时记错误不拒绝启动()
        {
            string data = NewTempDataDir();
            try
            {
                CopyDir(DataDir(), data);
                // 旧实现:OptFp → Fp32.Parse/FromDecimal 抛 SimException(不是 JsonException),
                // 逃出 LoadNpcRoles 的 catch 后从 ContentDB.Load 直接抛出,启动被拒绝。
                // role 1 = 畸形字符串;role 2 = 超量程数值(decimal 可解析、定点数越界)。
                File.WriteAllText(Path.Combine(data, "npc_info", "roles.json"),
                    "{\"roles\":["
                    + "{\"role\":1,\"truths\":[\"a\"],\"lies\":[\"b\"],\"lie_chance\":\"abc\"},"
                    + "{\"role\":2,\"truths\":[\"c\"],\"lies\":[\"d\"],\"lie_chance\":999999999}]}");
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("role 1") && e.Contains("lie_chance"));
                Assert.Contains(db.Errors, e => e.Contains("role 2") && e.Contains("lie_chance"));
                // 非法值回落默认 1/10,同元素其余字段仍生效(不丢整条角色)。
                Assert.True(db.TryGetNpcInfo(1, out NpcInfoDto role1));
                Assert.Equal(Fp32.FromRatio(1, 10).Raw, role1.LieChance.Raw);
                Assert.NotEmpty(role1.Truths);
            }
            finally
            {
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }
    }
}
