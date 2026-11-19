using SimCore.Infra;

namespace Utopia.Presentation
{
    /// <summary>表现层事件种类(C3 事实的 M0 消费子集)。</summary>
    public enum PresentationEventKind
    {
        Hit = 0,
        Death = 1,
        Spawn = 2,
        LevelUp = 3,
        SkillCast = 4,
        LootDropped = 5,
        ItemTransferred = 6,
        Gathered = 7,
        TerrainChanged = 8,
        BlockChanged = 9,
        PhaseChanged = 10,
        ProjectileHit = 11,
        NeedCritical = 12,
    }

    /// <summary>
    /// 主线程消费的表现层事件(载荷在 tick 内拷贝出来,Arena 生命周期外仍安全)。
    /// 字段按 Kind 解释:X/Y 为格或区块坐标,ItemId/Qty 为物品信息,Value 为主数值。
    /// </summary>
    public readonly struct PresentationEvent
    {
        public readonly PresentationEventKind Kind;
        public readonly EntityId Source;
        public readonly EntityId Target;
        public readonly int X;
        public readonly int Y;
        public readonly int ItemId;
        public readonly int Qty;
        public readonly int Value;
        public readonly bool Crit;
        public readonly byte Extra;

        public PresentationEvent(PresentationEventKind kind, EntityId source = default, EntityId target = default,
            int x = 0, int y = 0, int itemId = 0, int qty = 0, int value = 0, bool crit = false, byte extra = 0)
        {
            Kind = kind;
            Source = source;
            Target = target;
            X = x;
            Y = y;
            ItemId = itemId;
            Qty = qty;
            Value = value;
            Crit = crit;
            Extra = extra;
        }
    }
}
