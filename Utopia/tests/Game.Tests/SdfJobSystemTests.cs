using System.Diagnostics;
using System.Threading;
using GameCore.World;
using SimCore.Infra;
using Xunit;

namespace Game.Tests
{
    /// <summary>C7 工作线程:提交/回投/最新结果判定(08 §8.1)。</summary>
    public class SdfJobSystemTests
    {
        [Fact]
        public void Submit_ComputesAndReturnsTextureOnMainQueue()
        {
            using var jobs = new SdfJobSystem();
            int cells = SdfField.ChunkCells * SdfField.ChunkCells;
            var mask = new byte[cells];
            for (int i = 0; i < cells; i++) mask[i] = SdfField.Grass;
            var edit = new byte[cells];
            var chunk = new ChunkPos(0, 0);

            long id = jobs.Submit(chunk, mask, edit);
            Assert.NotEqual(0, id);

            SdfJobSystem.JobResult? result = null;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000 && result == null)
            {
                jobs.Drain(8, r => result = r);
                if (result == null) Thread.Sleep(5);
            }

            Assert.NotNull(result);
            Assert.Equal(chunk, result!.Chunk);
            Assert.Equal(id, result.RequestId);
            Assert.Null(result.Error);
            Assert.Equal(SdfField.TextureSize * SdfField.TextureSize * 4, result.Rgba.Length);
            Assert.True(jobs.IsLatest(chunk, id));
        }

        [Fact]
        public void Submit_SameChunkTwice_LatestIdWins()
        {
            using var jobs = new SdfJobSystem();
            int cells = SdfField.ChunkCells * SdfField.ChunkCells;
            var mask = new byte[cells];
            var edit = new byte[cells];
            var chunk = new ChunkPos(3, -2);

            long first = jobs.Submit(chunk, mask, edit);
            long second = jobs.Submit(chunk, mask, edit);
            Assert.True(second > first);
            Assert.False(jobs.IsLatest(chunk, first));
            Assert.True(jobs.IsLatest(chunk, second));

            // 等待工作线程处理完两个任务(结果排空)。
            var sw = Stopwatch.StartNew();
            int drained = 0;
            while (sw.ElapsedMilliseconds < 5000 && drained < 2)
                drained += jobs.Drain(8, _ => { });
            Assert.Equal(2, drained);
        }
    }
}
