using System;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Infra
{
    /// <summary>SimLog 环形缓冲:Recent 必须返回最近 N 条,而不是最旧 N 条。</summary>
    public class SimLogTests
    {
        [Fact]
        public void Recent_返回最近N条_按时间序()
        {
            Action<SimLog.Level, string>? oldSink = SimLog.Sink;
            SimLog.Clear();
            SimLog.Sink = (_, _) => { };
            try
            {
                for (int i = 0; i < 5; i++) SimLog.Info("m" + i);
                string[] recent = SimLog.Recent(3);
                Assert.Equal(3, recent.Length);
                Assert.Contains("m2", recent[0]);
                Assert.Contains("m3", recent[1]);
                Assert.Contains("m4", recent[2]);
            }
            finally
            {
                SimLog.Sink = oldSink;
                SimLog.Clear();
            }
        }
    }
}
