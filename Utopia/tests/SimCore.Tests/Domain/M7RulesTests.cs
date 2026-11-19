using System;
using System.IO;
using SimCore.Content;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M7：进度/自动化规则表必须可加载并带默认值。</summary>
    public sealed class M7RulesTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 规则表_进度与自动化参数生效()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            Assert.Equal(50, db.Progression.MaxLevel);
            Assert.Equal(3, db.Progression.BaseSkillMax);
            Assert.Equal(6, db.Progression.SkillMaxCap);
            Assert.Equal(2, db.Progression.ActiveSlots);

            Assert.Equal(4, db.Automation.SimDistanceChunks);
            Assert.Equal(1024, db.Automation.MachineBudgetPerTick);
            Assert.Equal(4096, db.Automation.PipeBudgetPerTick);
            Assert.Equal(64, db.Automation.SignalIterations);
            Assert.Equal(16, db.Automation.PistonChain);
        }

        [Fact]
        public void 规则表缺省_使用默认值()
        {
            Assert.Equal(50, ProgressionRulesDto.Default.MaxLevel);
            Assert.Equal(4, AutomationRulesDto.Default.SimDistanceChunks);
        }
    }
}
