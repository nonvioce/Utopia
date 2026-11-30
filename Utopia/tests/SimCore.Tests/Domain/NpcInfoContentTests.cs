using System;
using System.IO;
using SimCore.Content;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B2b-1c S3b:data/npc_info 加载容错(评审 #4/#5)。
    /// ai_schedule.json 根节点非对象不得打崩启动;目录内无关 json 不得当角色表解析。
    /// </summary>
    public class NpcInfoContentTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string CopyDataToTemp()
        {
            string src = DataDir();
            string dst = Path.Combine(Path.GetTempPath(), "utopia_npcinfo_test_" + Guid.NewGuid().ToString("N"));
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

        [Fact]
        public void 调度表_根节点不是对象时回落默认值()
        {
            string data = CopyDataToTemp();
            try
            {
                // 数组根:TryGetProperty 会抛 InvalidOperationException(不是 JsonException)。
                File.WriteAllText(Path.Combine(data, "npc_info", "ai_schedule.json"), "[]");
                ContentDB db = ContentDB.Load(data); // 旧实现会直接抛出,测试红
                Assert.Equal(AiScheduleDto.DefaultExplicitYieldPeriod, db.AiSchedule.ExplicitYieldPeriod);
                Assert.Equal(AiScheduleDto.DefaultMaxExplicitAttempts, db.AiSchedule.MaxExplicitAttempts);
                Assert.Equal(AiScheduleDto.DefaultExplicitTaskBudgetTicks, db.AiSchedule.ExplicitTaskBudgetTicks);
                Assert.Equal(AiScheduleDto.DefaultStarvationThreshold, db.AiSchedule.StarvationThreshold);
                Assert.Equal(AiScheduleDto.DefaultSafePointBlockLimit, db.AiSchedule.SafePointBlockLimit);
            }
            finally
            {
                Directory.Delete(data, true);
            }
        }

        [Fact]
        public void 角色表_目录内无关json不影响启动()
        {
            string data = CopyDataToTemp();
            try
            {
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
                Directory.Delete(data, true);
            }
        }
    }
}
