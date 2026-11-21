namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// 门族成员配置(B4-b):一型门 = 关闭态 + 开启态 + 是否允许架在水面。
    ///
    /// <para>门族共同行为(信号驱动 → 跨边界调度刻 1 tick → 同族状态切换 → 0x119)
    /// 只有一套实现;新增门型只在此表追加一行,不在逻辑里写 <c>if (门型 == ...)</c>。</para>
    /// </summary>
    public readonly struct DoorFamily
    {
        /// <summary>配置 id(可读/诊断用;跨族判定按 <see cref="ClosedBlockId"/> 唯一性)。</summary>
        public readonly string Id;
        /// <summary>关闭态方块 ID(无信号时保持,阻挡通行)。</summary>
        public readonly ushort ClosedBlockId;
        /// <summary>开启态方块 ID(有信号时切换,可通行)。</summary>
        public readonly ushort OpenBlockId;
        /// <summary>是否允许直接架设在自然水面上(吊桥;固定桥另有 <see cref="WorldCore.IsBridge"/>)。</summary>
        public readonly bool AllowOnWater;

        public DoorFamily(string id, ushort closedBlockId, ushort openBlockId, bool allowOnWater)
        {
            Id = id;
            ClosedBlockId = closedBlockId;
            OpenBlockId = openBlockId;
            AllowOnWater = allowOnWater;
        }

        /// <summary>按信号取本族的目标方块(有信号 = 开启态,无信号 = 关闭态)。</summary>
        public ushort BlockFor(bool signal) => signal ? OpenBlockId : ClosedBlockId;
    }

    /// <summary>
    /// 门族配置表(单一事实来源;与 <see cref="BlockIds"/> 同层,不走内容表)。
    /// 添加门型:在此追加一行 + <see cref="BlockIds"/> 分配两个空闲 ID + data/blocks 硬度条目。
    /// </summary>
    public static class DoorFamilies
    {
        /// <summary>全部已登记门族(顺序即索引重建顺序,不影响确定性:调度刻按格坐标排序)。</summary>
        public static readonly DoorFamily[] All =
        {
            new DoorFamily("door", BlockIds.Door, BlockIds.DoorOpen, false),
            new DoorFamily("fence_gate", BlockIds.FenceGate, BlockIds.FenceGateOpen, false),
            new DoorFamily("drawbridge", BlockIds.DrawbridgeUp, BlockIds.DrawbridgeDown, true),
        };

        /// <summary>按任意一态方块 ID 查所属门族。</summary>
        public static bool TryGet(ushort blockId, out DoorFamily family)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].ClosedBlockId == blockId || All[i].OpenBlockId == blockId)
                {
                    family = All[i];
                    return true;
                }
            }
            family = default;
            return false;
        }

        /// <summary>是否门族方块(关闭态或开启态)。</summary>
        public static bool IsDoor(ushort blockId) => TryGet(blockId, out _);

        /// <summary>是否关闭态(阻挡通行;由 <see cref="WorldCore.IsBlocked"/> 复用)。</summary>
        public static bool IsClosed(ushort blockId)
            => TryGet(blockId, out DoorFamily family) && family.ClosedBlockId == blockId;

        /// <summary>两个 ID 是否同一门族(允许同格状态切换)。</summary>
        public static bool SameFamily(ushort a, ushort b)
            => TryGet(a, out DoorFamily fa) && TryGet(b, out DoorFamily fb)
               && fa.ClosedBlockId == fb.ClosedBlockId;

        /// <summary>该方块是否允许架设在自然水面上(门族配置;固定桥见 <see cref="WorldCore.IsBridge"/>)。</summary>
        public static bool AllowsWaterPlacement(ushort blockId)
            => TryGet(blockId, out DoorFamily family) && family.AllowOnWater;

        /// <summary>当前态 + 信号 → 同族目标态(非门族返回原 ID)。</summary>
        public static ushort DesiredBlock(ushort current, bool signal)
            => TryGet(current, out DoorFamily family) ? family.BlockFor(signal) : current;
    }
}
