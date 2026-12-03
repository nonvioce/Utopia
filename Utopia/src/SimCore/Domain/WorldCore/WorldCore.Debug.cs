using System;
using System.Collections.Generic;
using System.Threading;
using SimCore.Infra;

namespace SimCore.Domain.WorldCore
{
    public sealed partial class WorldCore
    {
        /// <summary>
        /// 调试地形层:格 → 强制自然基底。仅测试/演示用(见 <see cref="DebugFillTerrain"/>),
        /// 不进存档、不参与确定性基线;空表时查询结果与正式地形完全一致。
        /// </summary>
        private readonly Dictionary<long, ushort> _debugTerrain = new Dictionary<long, ushort>();

        private ushort ForcedBase(Cell c)
            => _debugTerrain.Count != 0 && _debugTerrain.TryGetValue(PackCell(c), out ushort block)
                ? block : (ushort)0;

        /// <summary>
        /// 仅供测试/演示:把矩形区域强制设为指定方块并刷新自然基线/水域判定缓存。
        /// 不写玩家覆盖层、不进存档契约、不参与确定性基线;生产路径不得调用。
        /// 覆盖 <see cref="NaturalBase"/> 而非 <c>_overrides</c>,是为了让
        /// 「自然基底 = 草」与「可放置采集物」同时成立(覆盖层会占位阻止放置)。
        /// </summary>
        public void DebugFillTerrain(Cell origin, int width, int height, ushort blockId)
        {
            if (blockId == 0 || width <= 0 || height <= 0) return;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var c = new Cell(origin.X + x, origin.Y + y);
                    EnsureLoaded(c);
                    _debugTerrain[PackCell(c)] = blockId;
                }
            // 强制基底改变了 NaturalBase,旧的水域判定(逐线程缓存)必须整体失效。
            // 只清当前线程的缓存不够(其他线程仍返回填充前结果),按代次让所有线程惰性重建。
            InvalidateNearWaterCache();
        }

        /// <summary>
        /// 读档用:调试地形层不进存档,必须清空;并让旧地形算出的水域缓存整体失效
        /// (SimEngine.LoadGame 复用同一 WorldCore 实例)。
        /// </summary>
        private void ClearDebugTerrain()
        {
            _debugTerrain.Clear();
            InvalidateNearWaterCache();
        }

        /// <summary>
        /// 水域判定缓存代次:调试地形层/读档等全局状态变化时递增。缓存是 [ThreadStatic] 的,
        /// 只清当前线程会泄漏旧结果给其他线程;各线程比对自己见过的代次,不一致就重建。
        /// </summary>
        private static long _nearWaterCacheEpoch;

        [ThreadStatic] private static long _nearWaterCacheEpochSeen;

        /// <summary>
        /// 本线程的缓存是否已过期:比对代次,不一致时记下新代次并返回 true
        /// (调用方据此重建缓存;无锁,不串行化 NearWater)。
        /// </summary>
        private static bool NearWaterCacheOutdated()
        {
            long epoch = Volatile.Read(ref _nearWaterCacheEpoch);
            if (_nearWaterCacheEpochSeen == epoch) return false;
            _nearWaterCacheEpochSeen = epoch;
            return true;
        }

        /// <summary>让所有线程的逐线程水域缓存惰性失效(无锁)。</summary>
        private static void InvalidateNearWaterCache() => Interlocked.Increment(ref _nearWaterCacheEpoch);
    }
}
