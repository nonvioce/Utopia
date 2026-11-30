using System;
using System.IO;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B2b-1c S3:调度参数来自 data/npc_info/ai_schedule.json(既有 npc_info 表组),
    /// 缺失文件/缺失字段回落 <see cref="ExplicitTaskRules.Default"/>,启动不失败。
    /// </summary>
    public partial class ExplicitTaskTests
    {
        private static string TempDataRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_ai_schedule_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static void WriteSchedule(string dataDir, string json)
            => File.WriteAllText(Path.Combine(dataDir, "npc_info", "ai_schedule.json"), json);

        [Fact]
        public void 派令_调度参数按配置生效且缺表回落默认()
        {
            string root = TempDataRoot();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                Directory.CreateDirectory(Path.Combine(data, "npc_info"));

                // 1) 五个字段全部覆盖 → 引擎注入值等于 JSON 值(证明走内容表而不是硬编码)。
                WriteSchedule(data,
                    "{\"explicitYieldPeriod\":7,\"maxExplicitAttempts\":17," +
                    "\"explicitTaskBudgetTicks\":1234,\"starvationThreshold\":11," +
                    "\"safePointBlockLimit\":9}");
                SimEngine engine = SimEngine.Create(data, 20261120);
                Assert.Equal(7, engine.ExplicitRules.YieldPeriod);
                Assert.Equal(17, engine.ExplicitRules.MaxAttempts);
                Assert.Equal(1234, engine.ExplicitRules.IdleTimeoutTicks);
                Assert.Equal(11, engine.ExplicitRules.StarvationThreshold);
                Assert.Equal(9, engine.ExplicitRules.SafePointBlockLimit);

                // 2) 只写一个字段 → 其余字段回落默认。
                WriteSchedule(data, "{\"explicitYieldPeriod\":9}");
                SimEngine partial = SimEngine.Create(data, 20261120);
                Assert.Equal(9, partial.ExplicitRules.YieldPeriod);
                Assert.Equal(ExplicitTaskRules.Default.MaxAttempts, partial.ExplicitRules.MaxAttempts);
                Assert.Equal(ExplicitTaskRules.Default.IdleTimeoutTicks,
                    partial.ExplicitRules.IdleTimeoutTicks);
                Assert.Equal(ExplicitTaskRules.Default.StarvationThreshold,
                    partial.ExplicitRules.StarvationThreshold);
                Assert.Equal(ExplicitTaskRules.Default.SafePointBlockLimit,
                    partial.ExplicitRules.SafePointBlockLimit);

                // 3) 整张表缺失 → 全部默认,且启动不失败。
                File.Delete(Path.Combine(data, "npc_info", "ai_schedule.json"));
                SimEngine missing = SimEngine.Create(data, 20261120);
                Assert.Equal(ExplicitTaskRules.Default.YieldPeriod, missing.ExplicitRules.YieldPeriod);
                Assert.Equal(ExplicitTaskRules.Default.MaxAttempts, missing.ExplicitRules.MaxAttempts);
                Assert.Equal(ExplicitTaskRules.Default.IdleTimeoutTicks,
                    missing.ExplicitRules.IdleTimeoutTicks);
                Assert.Equal(ExplicitTaskRules.Default.StarvationThreshold,
                    missing.ExplicitRules.StarvationThreshold);
                Assert.Equal(ExplicitTaskRules.Default.SafePointBlockLimit,
                    missing.ExplicitRules.SafePointBlockLimit);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
