using System;
using SimCore.Components;

namespace SimCore.Infra
{
    // ==================== 0x101 属性修正 ====================

    /// <summary>0x101 AttributeChangeRequest 载荷(03 §3.7 / 04 §4.2)。</summary>
    public readonly struct AttrChangePayload
    {
        /// <summary>属性键(<see cref="Components.StatKey"/>)。</summary>
        public readonly ushort StatKey;
        /// <summary>修正模式(0 Add / 1 Mult,<see cref="StatModes"/>)。</summary>
        public readonly byte Mode;
        /// <summary>修正值。</summary>
        public readonly Fp32 Value;
        /// <summary>持续 tick(0 = 永久;>0 为临时修正,由 EntityCore 记账到期回收)。</summary>
        public readonly int DurationTicks;

        /// <summary>
        /// 修正来源(M1):0 = 无来源(被动/变异/脚本);非 0 = 可按来源整体回滚
        /// (装备 = 物品句柄)。Mode=RemoveSource 时按本字段移除对应永久修正。
        /// </summary>
        public readonly uint SourceRef;

        public AttrChangePayload(ushort statKey, byte mode, Fp32 value, int durationTicks)
            : this(statKey, mode, value, durationTicks, 0)
        {
        }

        public AttrChangePayload(ushort statKey, byte mode, Fp32 value, int durationTicks, uint sourceRef)
        {
            StatKey = statKey;
            Mode = mode;
            Value = value;
            DurationTicks = durationTicks;
            SourceRef = sourceRef;
        }
    }

    /// <summary>属性修正模式常量(0x101 载荷 Mode 字段)。</summary>
    public static class StatModes
    {
        public const byte Add = 0;
        public const byte Mult = 1;
        /// <summary>
        /// M1:按 SourceRef 移除全部永久修正(装备卸下/被动移除用)。
        /// 值字段与 StatKey 在此模式下忽略;只影响永久修正集,不触碰临时修正。
        /// </summary>
        public const byte RemoveSource = 2;
    }

    // ==================== 0x102 状态施加 ====================

    /// <summary>0x102 StatusApplyRequest 载荷(04 §4.2)。</summary>
    public readonly struct StatusApplyPayload
    {
        /// <summary>状态句柄。</summary>
        public readonly ushort StatusId;
        /// <summary>持续 tick(&lt;0 用状态表默认;0 = 永久;>0 覆盖)。</summary>
        public readonly int DurationTicks;
        /// <summary>层数。</summary>
        public readonly byte Stacks;
        /// <summary>模式(0 apply / 1 remove / 2 consume,<see cref="StatusModes"/>)。</summary>
        public readonly byte Mode;
        /// <summary>施加者。</summary>
        public readonly EntityId Source;

        public StatusApplyPayload(ushort statusId, int durationTicks, byte stacks, byte mode, EntityId source)
        {
            StatusId = statusId;
            DurationTicks = durationTicks;
            Stacks = stacks;
            Mode = mode;
            Source = source;
        }
    }

    /// <summary>0x102 状态施加模式常量(03 §3.4 / 04 §4.2)。</summary>
    public static class StatusModes
    {
        public const byte Apply = 0;
        public const byte Remove = 1;
        public const byte Consume = 2;
    }

    // ==================== 0x100 伤害/治疗 ====================

    /// <summary>0x100 DamageRequest 载荷(04 §4.2:ushort type + byte flags)。</summary>
    public readonly struct DamagePayload
    {
        /// <summary>伤害类型(<see cref="Mech.DamageType"/>)。</summary>
        public readonly ushort Type;
        /// <summary>标志位(M0:0;预留致死不可治疗等)。</summary>
        public readonly byte Flags;

        public DamagePayload(ushort type, byte flags)
        {
            Type = type;
            Flags = flags;
        }
    }

    // ==================== 0x120 技能效果 ====================

    /// <summary>0x120 SkillEffectRequest 载荷(03 §3.7 补充定义)。</summary>
    public readonly struct SkillEffectPayload
    {
        /// <summary>动作(1 displace / 2 summon / 3 revive,<see cref="SkillVerbs"/>)。</summary>
        public readonly byte Verb;
        /// <summary>引用 ID(召唤物/技能句柄,按 Verb 语义)。</summary>
        public readonly ushort Id;
        /// <summary>数值载荷(位移格数/召唤强度等)。</summary>
        public readonly Fp32 Value;
        /// <summary>目标格(位移方向/召唤落点)。</summary>
        public readonly Cell TargetCell;

        public SkillEffectPayload(byte verb, ushort id, Fp32 value, Cell targetCell)
        {
            Verb = verb;
            Id = id;
            Value = value;
            TargetCell = targetCell;
        }
    }

    /// <summary>0x120 技能效果动作常量。</summary>
    public static class SkillVerbs
    {
        public const byte Displace = 1;
        public const byte Summon = 2;
        public const byte Revive = 3;
    }

    // ==================== 0x1C0/0x1C8 采集(GatheringCore;AICore 跨域发布,载荷入 Infra) ====================

    /// <summary>0x1C0 GatherRequest 载荷(04 §4.5):采集目标格 + 工具句柄。</summary>
    public readonly struct GatherPayload
    {
        /// <summary>ToolRef 哨兵:自动选择持有者最高等级工具(AI/旧命令兼容)。</summary>
        public const ushort AutoTool = 0xFFFF;

        /// <summary>目标格。</summary>
        public readonly Cell Cell;
        /// <summary>工具物品句柄(0 = 徒手;AutoTool = 自动选最优)。</summary>
        public readonly ushort ToolRef;

        public GatherPayload(Cell cell, ushort toolRef)
        {
            Cell = cell;
            ToolRef = toolRef;
        }
    }

    /// <summary>0x1C8 Gathered 载荷(04 §4.5):采集结算结果(QuestCore 跨域订阅,载荷入 Infra)。</summary>
    public readonly struct GatherResultPayload
    {
        /// <summary>采集格。</summary>
        public readonly Cell Cell;
        /// <summary>采集物句柄。</summary>
        public readonly ushort GatherableId;
        /// <summary>产出物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>产出数量。</summary>
        public readonly int Qty;
        /// <summary>采集者。</summary>
        public readonly EntityId Actor;

        public GatherResultPayload(Cell cell, ushort gatherableId, ushort itemId, int qty, EntityId actor)
        {
            Cell = cell;
            GatherableId = gatherableId;
            ItemId = itemId;
            Qty = qty;
            Actor = actor;
        }
    }

    // ==================== 0x180 行为上报(MoralityCore) ====================

    /// <summary>0x180 ActReportRequest 载荷(04 §4.10):行为上报,唯一计分入口。跨域共用(BreedCore 人形繁殖上报等)。</summary>
    public readonly struct ActReportPayload
    {
        /// <summary>行为类型(<see cref="ActTypes"/>)。</summary>
        public readonly ushort ActType;
        /// <summary>受害者(0 = 无)。</summary>
        public readonly EntityId Victim;
        /// <summary>上下文引用(地块/物品等;0 = 无)。</summary>
        public readonly uint ContextRef;

        public ActReportPayload(ushort actType, EntityId victim, uint contextRef)
        {
            ActType = actType;
            Victim = victim;
            ContextRef = contextRef;
        }
    }

    /// <summary>
    /// 道德行为类型常量(05 morality 表 act_type;内容设计三节已确认涨跌规则):
    /// 偷窃/破坏/杀 NPC/养殖人形 = 减道德;帮助/捐赠 = 加道德。
    /// </summary>
    public static class ActTypes
    {
        /// <summary>偷窃 NPC 财产。</summary>
        public const ushort Steal = 1;
        /// <summary>破坏城镇/农田/建筑。</summary>
        public const ushort BreakProperty = 2;
        /// <summary>攻击/杀死 NPC。</summary>
        public const ushort KillNpc = 3;
        /// <summary>养殖人形角色。</summary>
        public const ushort BreedHumanoid = 4;
        /// <summary>帮助 NPC(任务完成等)。</summary>
        public const ushort Help = 5;
        /// <summary>捐献物资/赎罪。</summary>
        public const ushort Donate = 6;
    }

    /// <summary>0x16D 耐久消耗请求载荷(M4;T=持有者)。</summary>
    public readonly struct DurabilityWearPayload
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemRef;
        /// <summary>消耗点数。</summary>
        public readonly int Amount;

        public DurabilityWearPayload(ushort itemRef, int amount)
        {
            ItemRef = itemRef;
            Amount = amount;
        }
    }

    /// <summary>0x16C 工具补水请求载荷(种田 v2;T=持有者;Amount=0 表示补满)。</summary>
    public readonly struct ToolRefillPayload
    {
        public readonly ushort ItemRef;
        public readonly int Amount;

        public ToolRefillPayload(ushort itemRef, int amount = 0)
        {
            ItemRef = itemRef;
            Amount = amount;
        }
    }

    /// <summary>0x16E 工具补水完成事实。</summary>
    public readonly struct ToolRefilledPayload
    {
        public readonly ushort ItemRef;
        public readonly int Durability;

        public ToolRefilledPayload(ushort itemRef, int durability)
        {
            ItemRef = itemRef;
            Durability = durability;
        }
    }

    /// <summary>0x16B Equipped 载荷(04 §4.8;跨域:EntityCore 据此同步武器技能轨)。</summary>
    public readonly struct EquipInfoPayload
    {
        /// <summary>槽位(1 武器 / 2 护甲 / 3 饰品)。</summary>
        public readonly byte Slot;
        /// <summary>新装备物品句柄(0 = 卸下)。</summary>
        public readonly ushort ItemRef;
        /// <summary>被替换的旧装备句柄(0 = 无)。</summary>
        public readonly ushort Replaced;

        public EquipInfoPayload(byte slot, ushort itemRef, ushort replaced)
        {
            Slot = slot;
            ItemRef = itemRef;
            Replaced = replaced;
        }
    }

    /// <summary>变异变更模式(0x106 MutationChangeRequest)。</summary>
    public static class MutationModes
    {
        /// <summary>获得变异。</summary>
        public const byte Grant = 0;
        /// <summary>用药物治愈:按 ItemRef 找可治愈的变异。</summary>
        public const byte Cure = 1;
    }

    /// <summary>变异来源标签(0x106 Source 字段,同时进入 MutationView.Source)。</summary>
    public static class MutationSources
    {
        /// <summary>随机事件途径。</summary>
        public const byte Random = 0;
        /// <summary>药物/变异物途径。</summary>
        public const byte Drug = 1;
        /// <summary>环境途径。</summary>
        public const byte Env = 2;
        /// <summary>调试授予。</summary>
        public const byte Debug = 3;
        /// <summary>繁殖遗传(B5-h:BreedCore 在 Cross 时定下,孵化后经 0x106 落地)。</summary>
        public const byte Heredity = 4;
    }

    /// <summary>0x106 MutationChangeRequest 载荷(跨域:SurvivalCore 药物/调试授予 → EntityCore)。</summary>
    public readonly struct MutationChangePayload
    {
        /// <summary>变异句柄(Grant 使用)。</summary>
        public readonly ushort MutationRef;
        /// <summary>模式(<see cref="MutationModes"/>)。</summary>
        public readonly byte Mode;
        /// <summary>药物物品句柄(Cure 使用)。</summary>
        public readonly ushort ItemRef;
        /// <summary>来源(<see cref="MutationSources"/>:0 随机 / 1 药物 / 2 环境 / 3 调试 / 4 遗传)。</summary>
        public readonly byte Source;

        public MutationChangePayload(ushort mutationRef, byte mode, ushort itemRef, byte source)
        {
            MutationRef = mutationRef;
            Mode = mode;
            ItemRef = itemRef;
            Source = source;
        }
    }

    /// <summary>掉落条目(0x12B 载荷内联,04 §4.3 DropList[];跨域载荷放 Infra)。</summary>
    public readonly struct DropItem
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;

        public DropItem(ushort itemId, int qty)
        {
            ItemId = itemId;
            Qty = qty;
        }
    }

    /// <summary>0x12B LootDropped 载荷(04 §4.3;固定容量内联数组,ItemCore 订阅落物)。</summary>
    public readonly struct DropListPayload
    {
        /// <summary>掉落条目(前 Count 项有效)。</summary>
        public readonly Buf8<DropItem> Items;
        /// <summary>条目数。</summary>
        public readonly byte Count;

        public DropListPayload(Buf8<DropItem> items, byte count)
        {
            Items = items;
            // Count 必须与 InlineArray 容量一致,否则消费端 items[i] 会越界。
            Count = (byte)Math.Min((int)count, Buf8<DropItem>.Capacity);
        }
    }

    // ==================== 0x19A 生产失败(B2b) ====================

    /// <summary>
    /// 0x19A WorkFailed 失败原因(跨域共享:AICore/GatheringCore 发布,表现层映射文案)。
    /// 0 保留为「未分类」,新增原因只在末尾追加(事件载荷 ABI)。
    /// </summary>
    public static class WorkFailureReasons
    {
        /// <summary>缺工具(目标要求工具,执行者背包没有)。</summary>
        public const byte NoTool = 1;
        /// <summary>工具等级不足。</summary>
        public const byte ToolTier = 2;
        /// <summary>工具类型不符。</summary>
        public const byte ToolType = 3;
        /// <summary>采集熟练度不足。</summary>
        public const byte Proficiency = 4;
        /// <summary>超出操作距离(请求被拒)。</summary>
        public const byte OutOfReach = 5;
        /// <summary>走不到(被挡/长时间无进展)。</summary>
        public const byte Unreachable = 6;
    }

    /// <summary>0x19A 生产类别(表现层据此区分提示文案;与 AICore.TaskTypes 解耦)。</summary>
    public static class WorkTaskKinds
    {
        /// <summary>采集。</summary>
        public const byte Gather = 1;
        /// <summary>农活(收获/浇水/播种)。</summary>
        public const byte Farm = 2;
    }

    /// <summary>0x19A WorkFailed 载荷(B2b):队友生产目标执行失败,供表现层提示。</summary>
    public readonly struct WorkFailedPayload
    {
        /// <summary>执行者(队友)。</summary>
        public readonly EntityId Worker;
        /// <summary>失败目标格(采集格 / 地块格)。</summary>
        public readonly Cell Cell;
        /// <summary>生产类别(<see cref="WorkTaskKinds"/>)。</summary>
        public readonly byte TaskKind;
        /// <summary>失败原因(<see cref="WorkFailureReasons"/>)。</summary>
        public readonly byte Reason;

        public WorkFailedPayload(EntityId worker, Cell cell, byte taskKind, byte reason)
        {
            Worker = worker;
            Cell = cell;
            TaskKind = taskKind;
            Reason = reason;
        }
    }
}
