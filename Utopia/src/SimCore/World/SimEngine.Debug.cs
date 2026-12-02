using SimCore.Infra;

namespace SimCore.World
{
    public sealed partial class SimEngine
    {
        /// <summary>
        /// 仅供测试/演示:把矩形区域强制设为指定方块,并刷新自然基线/水域判定缓存。
        /// 不写玩家覆盖层、不进存档契约、不参与确定性基线;生产路径不得调用。
        /// 断言性测试用它在固定坐标构造地形前提,替代扫描世界找地形形状。
        /// </summary>
        public void DebugFillTerrain(Cell origin, int width, int height, ushort blockId)
            => _worldCore.DebugFillTerrain(origin, width, height, blockId);
    }
}
