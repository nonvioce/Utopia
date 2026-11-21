using SimCore.Infra;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// ItemCore 事件载荷定义(04 §4.8)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>物品转移原因常量(0x160 载荷 reason;审计与 Quest 判定用)。</summary>
    public static class TransferReasons
    {
        /// <summary>拾取(地面掉落)。</summary>
        public const byte Pickup = 0;
        /// <summary>消耗(进食/饮水/用药/抓捕道具)。</summary>
        public const byte Consume = 1;
        /// <summary>掉落(死亡/丢弃)。</summary>
        public const byte Drop = 2;
        /// <summary>交易。</summary>
        public const byte Trade = 3;
        /// <summary>合成材料/产物。</summary>
        public const byte Craft = 4;
        /// <summary>任务奖励。</summary>
        public const byte Reward = 5;
        /// <summary>采集产出。</summary>
        public const byte Gather = 6;
        /// <summary>机器吞吐。</summary>
        public const byte Machine = 7;
    }

    /// <summary>0x160 TransferRequest 载荷(04 §4.8):一切物品移动的唯一写入口。</summary>
    public readonly struct TransferPayload
    {
        /// <summary>来源库存持有者(Invalid = 世界/掉落源)。</summary>
        public readonly EntityId FromInv;
        /// <summary>目标库存持有者(Invalid = 销毁)。</summary>
        public readonly EntityId ToInv;
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;
        /// <summary>原因(<see cref="TransferReasons"/>)。</summary>
        public readonly byte Reason;
        /// <summary>基因组字节句柄(M4 每粒种子基因;0 = 无)。TickArena 有效期内读取。</summary>
        public readonly uint GenomeHandle;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极;种田 v2)。</summary>
        public readonly byte Quality;
        /// <summary>是否严格按品质扣减(false = 品质 0 时任意品质,兼容旧调用)。</summary>
        public readonly bool StrictQuality;

        public TransferPayload(EntityId fromInv, EntityId toInv, ushort itemId, int qty, byte reason,
            uint genomeHandle = 0, byte quality = 0, bool strictQuality = false)
        {
            FromInv = fromInv;
            ToInv = toInv;
            ItemId = itemId;
            Qty = qty;
            Reason = reason;
            GenomeHandle = genomeHandle;
            Quality = quality;
            StrictQuality = strictQuality;
        }
    }

    /// <summary>0x161 CraftRequest 载荷(04 §4.8)。</summary>
    public readonly struct CraftPayload
    {
        /// <summary>配方句柄。</summary>
        public readonly ushort RecipeRef;
        /// <summary>制作次数。</summary>
        public readonly int Count;

        public CraftPayload(ushort recipeRef, int count)
        {
            RecipeRef = recipeRef;
            Count = count;
        }
    }

    /// <summary>0x162 EquipRequest 载荷(04 §4.8)。</summary>
    public readonly struct EquipPayload
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemRef;
        /// <summary>装备槽(1 武器 / 2 护甲 / 3 饰品;0 = 卸下同槽)。</summary>
        public readonly byte Slot;

        public EquipPayload(ushort itemRef, byte slot)
        {
            ItemRef = itemRef;
            Slot = slot;
        }
    }

    /// <summary>知识来源常量(0x163 载荷 source;v0.3 增 fusion)。</summary>
    public static class KnowledgeSources
    {
        public const byte Book = 0;
        public const byte Mentor = 1;
        public const byte Quest = 2;
        public const byte Proficiency = 3;
        public const byte Fusion = 4; // v0.3:方向融合(ADR-0015)
    }

    /// <summary>0x163 KnowledgeGrantRequest 载荷(04 §4.8)。</summary>
    public readonly struct KnowledgePayload
    {
        /// <summary>知识句柄。</summary>
        public readonly ushort KnowledgeId;
        /// <summary>来源(<see cref="KnowledgeSources"/>)。</summary>
        public readonly byte Source;

        public KnowledgePayload(ushort knowledgeId, byte source)
        {
            KnowledgeId = knowledgeId;
            Source = source;
        }
    }

    /// <summary>0x168 ItemTransferred 载荷(04 §4.8)。</summary>
    public readonly struct TransferInfoPayload
    {
        /// <summary>来源。</summary>
        public readonly EntityId From;
        /// <summary>目标。</summary>
        public readonly EntityId To;
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;
        /// <summary>原因。</summary>
        public readonly byte Reason;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极)。</summary>
        public readonly byte Quality;

        public TransferInfoPayload(EntityId from, EntityId to, ushort itemId, int qty, byte reason,
            byte quality = 0)
        {
            From = from;
            To = to;
            ItemId = itemId;
            Qty = qty;
            Reason = reason;
            Quality = quality;
        }
    }

    /// <summary>0x169 Crafted 载荷(04 §4.8)。</summary>
    public readonly struct CraftInfoPayload
    {
        /// <summary>配方句柄。</summary>
        public readonly ushort RecipeRef;
        /// <summary>产出物品句柄。</summary>
        public readonly ushort OutputItemId;
        /// <summary>产出数量。</summary>
        public readonly int Count;

        public CraftInfoPayload(ushort recipeRef, ushort outputItemId, int count)
        {
            RecipeRef = recipeRef;
            OutputItemId = outputItemId;
            Count = count;
        }
    }

    /// <summary>0x1F0 StorageDropFailed 载荷(S1:仓廪拆除时内容物暂无法落地)。</summary>
    public readonly struct StorageDropFailedPayload
    {
        /// <summary>仓廪所在格(拆除位置)。</summary>
        public readonly Cell Cell;
        /// <summary>未能落地的物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>未能落地的数量。</summary>
        public readonly int Count;

        public StorageDropFailedPayload(Cell cell, ushort itemId, int count)
        {
            Cell = cell;
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>
    /// 0x1F1 StorageFull 载荷(S2):投放点仓廪与队友背包都收不下,采集产出改为落地。
    /// 表现层按「同目标同 tick 一次」toast,不刷屏。
    /// </summary>
    public readonly struct StorageFullPayload
    {
        /// <summary>落地格(队友所在格)。</summary>
        public readonly Cell Cell;
        /// <summary>未能入包的物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>落地数量。</summary>
        public readonly int Qty;

        public StorageFullPayload(Cell cell, ushort itemId, int qty)
        {
            Cell = cell;
            ItemId = itemId;
            Qty = qty;
        }
    }

    /// <summary>0x16A KnowledgeUnlocked 载荷(04 §4.8)。</summary>
    public readonly struct KnowledgeInfoPayload
    {
        /// <summary>知识句柄。</summary>
        public readonly ushort KnowledgeId;
        /// <summary>来源。</summary>
        public readonly byte Source;

        public KnowledgeInfoPayload(ushort knowledgeId, byte source)
        {
            KnowledgeId = knowledgeId;
            Source = source;
        }
    }

}
