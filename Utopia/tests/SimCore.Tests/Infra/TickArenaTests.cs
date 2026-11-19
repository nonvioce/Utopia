using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Infra
{
    /// <summary>TickArena 边界:单次分配不得超过一块,失败后不得污染游标/块状态。</summary>
    public class TickArenaTests
    {
        [Fact]
        public void 单次分配超过一块_抛SimException且游标不污染()
        {
            var arena = new TickArena();
            Assert.Throws<SimException>(() => arena.AllocBytes(new byte[70_000]));

            // 失败后仍能正常分配与读回,证明游标没有停在非法位置。
            uint h = arena.Alloc(123);
            Assert.Equal(123, arena.GetRef<int>(h));
        }

        [Fact]
        public void 跨tick重复大分配_复用已有块()
        {
            var arena = new TickArena();
            var payload = new byte[10_000];
            for (int tick = 0; tick < 3; tick++)
            {
                arena.Reset();
                for (int i = 0; i < 8; i++) arena.AllocBytes(payload); // 8×10004 > 64KB → 需 2 块
                Assert.True(arena.BlockCount <= 2, $"tick {tick} 块数={arena.BlockCount},未复用旧块");
            }
        }
    }
}
