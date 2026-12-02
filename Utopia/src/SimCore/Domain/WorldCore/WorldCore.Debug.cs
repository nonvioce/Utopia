using System.Collections.Generic;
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
            _nearWaterCache = null;
        }
    }
}
