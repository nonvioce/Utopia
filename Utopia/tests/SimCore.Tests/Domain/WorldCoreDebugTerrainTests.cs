using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using SimCore.Components;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// 调试地形层的状态泄漏回归(B10-4):逐线程水域缓存按代次失效、读档清空强制基底。
    /// 这两处都会让同一份存档在不同线程/引擎实例上得到不同世界。
    /// </summary>
    [Collection("WorldStateSerial")]
    public class WorldCoreDebugTerrainTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b10_4_debugterrain_" + Guid.NewGuid().ToString("N"));

        private static SimEngine NewEngine(string? root = null)
        {
            SimEngine engine = root == null
                ? SimEngine.Create(DataDir(), 20261120)
                : SimEngine.Create(DataDir(), 20261120, root);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static bool TryFindWater(DomainWorld.WorldCore wc, out Cell found)
        {
            for (int y = -256; y <= 256; y += 4)
                for (int x = -256; x <= 256; x += 4)
                {
                    var c = new Cell(x, y);
                    if (wc.NaturalBase(c) != DomainWorld.BlockIds.Water) continue;
                    found = c;
                    return true;
                }
            found = default;
            return false;
        }

        private static bool TryFindGrass(DomainWorld.WorldCore wc, Cell center, int radius, out Cell found)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (wc.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (wc.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>调试地形层是私有实现细节,用例直接核对它确实被清空(而非只看单格行为)。</summary>
        private static int DebugTerrainCount(DomainWorld.WorldCore wc)
        {
            FieldInfo? field = typeof(DomainWorld.WorldCore).GetField(
                "_debugTerrain", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            var terrain = (Dictionary<long, ushort>)field!.GetValue(wc)!;
            return terrain.Count;
        }

        [Fact]
        public void 调试地形_水域缓存按代次跨线程失效()
        {
            SimEngine engine = NewEngine();
            var wc = engine.WorldCore;
            Assert.True(TryFindWater(wc, out Cell water), "世界中应生成水域(海/河/湖)");
            // 前提:水域格半径为 0 时判为近水。
            Assert.True(wc.NearWater(water, 0));

            bool sawBeforeFill = false;
            bool sawAfterFill = true;
            Exception? workerError = null;
            using var warmed = new ManualResetEventSlim(false);
            using var filled = new ManualResetEventSlim(false);
            // 专用线程(不复用线程池),保证它拥有自己的 [ThreadStatic] 缓存实例。
            var worker = new Thread(() =>
            {
                try
                {
                    // 关键:先在填充前查询一次,让该线程的缓存记住"这里有水"。
                    sawBeforeFill = wc.NearWater(water, 0);
                    warmed.Set();
                    filled.Wait();
                    // 填充后该线程必须按代次丢弃旧缓存并重算。
                    sawAfterFill = wc.NearWater(water, 0);
                }
                catch (Exception ex)
                {
                    workerError = ex;
                }
                finally
                {
                    warmed.Set(); // 工作线程异常时也别让主线程卡在 Wait 上
                }
            })
            { IsBackground = true };
            worker.Start();
            Assert.True(warmed.Wait(TimeSpan.FromSeconds(30)), "工作线程未能完成填充前查询");
            Assert.Null(workerError);
            Assert.True(sawBeforeFill, "前提失败:填充前该格应被判为近水");

            wc.DebugFillTerrain(water, 1, 1, DomainWorld.BlockIds.Grass);
            Assert.False(wc.NearWater(water, 0), "主线程应看到填充后的地形");

            filled.Set();
            Assert.True(worker.Join(TimeSpan.FromSeconds(30)), "工作线程未退出");
            Assert.Null(workerError);
            // 删掉 DebugFillTerrain 里的 InvalidateNearWaterCache()(改回只清当前线程缓存)
            // → 工作线程仍返回填充前的 true → 此处红。
            Assert.False(sawAfterFill, "工作线程应看到填充后的地形(旧缓存未按代次失效)");
        }

        [Fact]
        public void 调试地形_读档清除强制基底并使缓存失效()
        {
            string root = TempRoot();
            try
            {
                SimEngine engine = NewEngine(root);
                var wc = engine.WorldCore;
                Cell spawn = engine.World.Get<CompPosition>(engine.Player).Cell;
                Assert.True(TryFindGrass(wc, spawn, 3, out Cell cell), "出生点附近应有自然草地");
                ushort natural = wc.GetBlock(cell);
                Assert.Equal(DomainWorld.BlockIds.Grass, natural);
                Assert.True(engine.SaveGame(1), "正常存档应成功");

                engine.DebugFillTerrain(cell, 1, 1, DomainWorld.BlockIds.Water);
                Assert.Equal(DomainWorld.BlockIds.Water, wc.GetBlock(cell)); // 前提:填充生效
                // 预热本线程缓存:填充后该格按调试层判为近水。
                Assert.True(wc.NearWater(cell, 0));
                Assert.Equal(1, DebugTerrainCount(wc)); // 前提:调试层确有残留

                Assert.True(engine.LoadGame(1), engine.LastLoadError);
                wc.EnsureLoaded(cell); // 读档只保证玩家所在区块加载,显式加载被测区块

                // 删掉 LoadSave 调用的 ClearDebugTerrain() 里的 _debugTerrain.Clear()
                // (或整个调用)→ GetBlock 仍返回 Water、计数为 1 → 红。
                Assert.Equal(natural, wc.GetBlock(cell));
                Assert.Equal(natural, wc.NaturalBase(cell));
                Assert.Equal(0, DebugTerrainCount(wc));
                // 删掉 ClearDebugTerrain() 里的 InvalidateNearWaterCache() → 本线程缓存仍返回 true → 红。
                Assert.False(wc.NearWater(cell, 0), "读档后水域缓存应失效,回到存档/自然值");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }

    /// <summary>
    /// 调试地形层改的是进程级静态缓存代次,必须和其它用例串行,
    /// 否则并发读档会在被测用例的预热与断言之间清掉缓存,造成假绿。
    /// </summary>
    [CollectionDefinition("WorldStateSerial", DisableParallelization = true)]
    public sealed class WorldStateSerial
    {
    }
}
