using System.Collections.Generic;
using SimCore.Infra;

namespace SimCore.Domain.WorldCore
{
    public sealed partial class WorldCore
    {
        /// <summary>
        /// 收集某覆盖方块 ID 的全部格(B3c 门索引读档重建用)。
        /// 遍历顺序不保证,调用方如需确定性自行排序。
        /// </summary>
        public void CollectOverrideCells(ushort blockId, ICollection<Cell> into)
        {
            if (blockId == 0) return;
            foreach (KeyValuePair<ChunkPos, Dictionary<long, ushort>> chunk in _overrides)
            {
                foreach (KeyValuePair<long, ushort> e in chunk.Value)
                {
                    if (e.Value != blockId) continue;
                    into.Add(new Cell((int)(e.Key >> 32), (int)(uint)e.Key));
                }
            }
        }
    }
}
