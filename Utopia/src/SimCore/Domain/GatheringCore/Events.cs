using SimCore.Infra;

namespace SimCore.Domain.GatheringCore
{
    // 注:0x1C0 GatherPayload 与 0x1C8 GatherResultPayload 已入 Infra/EventPayloads.cs
    // (AICore/QuestCore 跨域发布与订阅,域间禁止类型互引,01 §1.1 依赖规则)。
    // 本文件仅保留 0x1C9 GatherableRespawned 载荷(GatheringCore 专属)。


    /// <summary>0x1C9 GatherableRespawned 载荷(04 §4.5):再生计时到期恢复地形。</summary>
    public readonly struct GatherableRespawnPayload
    {
        /// <summary>再生格。</summary>
        public readonly Cell Cell;
        /// <summary>采集物句柄。</summary>
        public readonly ushort GatherableId;

        public GatherableRespawnPayload(Cell cell, ushort gatherableId)
        {
            Cell = cell;
            GatherableId = gatherableId;
        }
    }
}
