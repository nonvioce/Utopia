using System;

namespace SimCore.Infra
{
    /// <summary>
    /// 模拟事件(01 §1.7):C3/C5/C6 通道的通用载体,16 字节紧凑结构。
    ///
    /// <para><b>两种派发形态</b>(<see cref="Flags"/>):
    /// <list type="bullet">
    /// <item><b>Directed(C5 定向请求)</b>:请求类型在装配期静态绑定所有者模块处理器,
    ///       按 <see cref="Type"/> 查表派发;<see cref="Target"/> 是载荷上下文(受影响实体;
    ///       地形/地块/订单等非实体数据填 0)。</item>
    /// <item><b>Broadcast(C6 事实广播)</b>:送达该类型所有订阅者(含 TriggerDispatcher 的触发点订阅),
    ///       按注册顺序派发。</item>
    /// </list></para>
    ///
    /// <para><b>载荷约定</b>:<see cref="Payload"/> 为 TickArena 句柄(01 §1.8),tick 内消费完毕;
    /// 广播事实事件的施动者型事件(on_hit/on_kill/on_cast)约定 Target=0、Source=施动者(01 §1.7)。</para>
    ///
    /// <para><b>派发语义</b>(T-03):Publish 即同步派发,tick 内完成全部级联;发布顺序 = 派发顺序 =
    /// 确定性顺序(ADR-0003);递归由 EventBus 全局 Depth 守卫(>3 丢弃,ADR-0013)。</para>
    /// </summary>
    public readonly struct SimEvent
    {
        /// <summary>事件类型 ID(见 <see cref="EventIds"/>,01 §1.7 分段表)。</summary>
        public readonly ushort Type;

        /// <summary>定向事件的接收者/受事实体;纯地形等非实体数据填 <see cref="EntityId.Invalid"/>。</summary>
        public readonly EntityId Target;

        /// <summary>来源实体(施动者);无来源填 <see cref="EntityId.Invalid"/>。</summary>
        public readonly EntityId Source;

        /// <summary>主数值载荷(伤害量/价格/道德值/状态 ID 等,01 §1.7 各事件定义)。</summary>
        public readonly Fp32 Value;

        /// <summary>TickArena 句柄:复杂结构化载荷(掉落列表/基因型/订单/JSON 串),0 = 无。</summary>
        public readonly uint Payload;

        /// <summary>派发形态位:1=Directed(C5 请求) 2=Broadcast(C6 事实),见 <see cref="EventFlags"/>。</summary>
        public readonly byte Flags;

        public SimEvent(ushort type, EntityId target, EntityId source, Fp32 value, uint payload, byte flags)
        {
            Type = type;
            Target = target;
            Source = source;
            Value = value;
            Payload = payload;
            Flags = flags;
        }

        /// <summary>构造定向请求事件(C5):Target=载荷上下文(受影响实体/非实体数据 0)。</summary>
        public static SimEvent Directed(ushort type, EntityId target, EntityId source, Fp32 value = default, uint payload = 0)
            => new SimEvent(type, target, source, value, payload, EventFlags.Directed);

        /// <summary>构造事实广播事件(C6):送达所有订阅者(含触发点订阅)。</summary>
        public static SimEvent Broadcast(ushort type, EntityId target, EntityId source, Fp32 value = default, uint payload = 0)
            => new SimEvent(type, target, source, value, payload, EventFlags.Broadcast);

        /// <summary>是否定向(C5)。</summary>
        public bool IsDirected => (Flags & EventFlags.Directed) != 0;

        /// <summary>是否广播(C6)。</summary>
        public bool IsBroadcast => (Flags & EventFlags.Broadcast) != 0;

        public override string ToString() => $"SimEvent(0x{Type:X3} {(IsDirected ? "D" : "B")} S={Source} T={Target} V={Value})";
    }

    /// <summary>SimEvent.Flags 位定义(01 §1.7)。</summary>
    public static class EventFlags
    {
        /// <summary>定向请求(C5 域间定向写)。</summary>
        public const byte Directed = 1;

        /// <summary>事实广播(C6 域间事实广播)。</summary>
        public const byte Broadcast = 2;
    }

    /// <summary>
    /// 事件类型 ID 常量表(01 §1.7 分段表):每域预留 16 个 ID(8 请求位 + 8 事实位),
    /// 这里只命名第一版实际使用的 ID,其余位预留。所有域模块事件必须引用本表常量,
    /// 禁止散落魔法数字——ID 即 ABI。
    /// </summary>
    public static class EventIds
    {
        // ---- Infra(0x001-0x00F)----
        /// <summary>tick 结束广播(0x001):EntityCore 状态收敛与快照产出信号;周期型触发点不走此脉冲源(03 §3.8)。</summary>
        public const ushort TickEnd = 0x001;

        // ---- EntityCore(0x100-0x10F)----
        /// <summary>0x100 伤害/治疗请求(T=受击者;V=Final,负=治疗)。</summary>
        public const ushort DamageRequest = 0x100;
        /// <summary>0x101 属性修正请求(statKey/mode/值/时长)。</summary>
        public const ushort AttributeChangeRequest = 0x101;
        /// <summary>0x102 状态施加/移除/消耗请求。</summary>
        public const ushort StatusApplyRequest = 0x102;
        /// <summary>0x103 被动增删请求。</summary>
        public const ushort PassiveChangeRequest = 0x103;
        /// <summary>0x104 角色实体生成请求(统一生成口,04 §4.0)。</summary>
        public const ushort SpawnRequest = 0x104;
        /// <summary>0x105 经验/熟练度授予请求。</summary>
        public const ushort ExpGrantRequest = 0x105;
        /// <summary>0x106 变异获得/治愈请求(M4:药物治愈、调试授予)。</summary>
        public const ushort MutationChangeRequest = 0x106;
        /// <summary>0x107 变异治愈事实。</summary>
        public const ushort MutationCured = 0x107;
        /// <summary>0x108 实体受伤事实(伤害应用后)。</summary>
        public const ushort EntityDamaged = 0x108;
        /// <summary>0x109 实体死亡事实(hp≤0 首次)。</summary>
        public const ushort EntityDied = 0x109;
        /// <summary>0x10A 实体生成完成事实(装配完成)。</summary>
        public const ushort EntitySpawned = 0x10A;
        /// <summary>0x10B 升级事实。</summary>
        public const ushort LevelUp = 0x10B;
        /// <summary>0x10C 获得变异事实。</summary>
        public const ushort MutationGained = 0x10C;
        /// <summary>0x10D 状态施加事实。</summary>
        public const ushort StatusApplied = 0x10D;
        /// <summary>0x10E 状态移除事实(到期/驱散/死亡)。</summary>
        public const ushort StatusRemoved = 0x10E;
        /// <summary>0x10F 被动变更事实(TriggerDispatcher 订阅重建索引)。</summary>
        public const ushort PassiveChanged = 0x10F;

        // ---- WorldCore(0x110-0x11F)----
        /// <summary>0x110 方块变更请求(建造/挖掘)。</summary>
        public const ushort BlockChangeRequest = 0x110;
        /// <summary>0x111 装饰物放置请求(N-012a;纯表现,不校验方块碰撞)。</summary>
        public const ushort DecorPlaceRequest = 0x111;
        /// <summary>0x112 装饰物旋转请求(4 向;1×2 交换宽高)。</summary>
        public const ushort DecorRotateRequest = 0x112;
        /// <summary>0x113 装饰物移除请求(N-012a;按 footprint 内任意一格定位)。</summary>
        public const ushort DecorRemoveRequest = 0x113;
        /// <summary>0x114 装饰物移除事实(P={Cell,DecorRef,Rotation,Actor};表现层据此清除)。</summary>
        public const ushort DecorRemoved = 0x114;
        /// <summary>0x118 地形变更事实(每受影响区块一条,SDF 脏标记)。</summary>
        public const ushort TerrainChanged = 0x118;
        /// <summary>0x119 单格方块变更事实。</summary>
        public const ushort BlockChanged = 0x119;
        /// <summary>0x11A 昼夜相位变化事实(V=相位 0-3)。</summary>
        public const ushort TimeOfDayChanged = 0x11A;
        /// <summary>0x11B 季节变化事实(V=季节)。</summary>
        public const ushort SeasonChanged = 0x11B;
        /// <summary>0x11C 天气变化事实。</summary>
        public const ushort WeatherChanged = 0x11C;
        /// <summary>0x11D 调度刻到期执行事实(B3a;P={X,Y,Kind,Data},见 ScheduledTickFiredPayload)。</summary>
        public const ushort ScheduledTickFired = 0x11D;
        /// <summary>0x11E 邻居更新通知(B3b;P={Cell,Source,Direction,Depth},见 NeighborUpdatePayload)。</summary>
        public const ushort NeighborNotified = 0x11E;
        /// <summary>0x11F 装饰物变更事实(放置/旋转;表现层据此重绘)。</summary>
        public const ushort DecorChanged = 0x11F;

        // ---- CombatCore(0x120-0x12F)----
        /// <summary>0x120 技能效果请求(T=施法者)。</summary>
        public const ushort SkillEffectRequest = 0x120;
        /// <summary>0x121 投射物生成请求(T=施法者)。</summary>
        public const ushort ProjectileSpawnRequest = 0x121;
        /// <summary>0x128 技能施放事实(施动者型:Target=0, Source=施法者)。</summary>
        public const ushort SkillCast = 0x128;
        /// <summary>0x129 命中事实(施动者型:Target=0, Source=攻击者)。</summary>
        public const ushort Hit = 0x129;
        /// <summary>0x12A 击杀事实(施动者型:Target=0, Source=击杀者)。</summary>
        public const ushort Kill = 0x12A;
        /// <summary>0x12B 掉落事实(掉落列表经 TickArena)。</summary>
        public const ushort LootDropped = 0x12B;
        /// <summary>0x12C 投射物命中事实。</summary>
        public const ushort ProjectileHit = 0x12C;

        // ---- SurvivalCore(0x130-0x13F)----
        /// <summary>0x130 进食/饮水/用药请求。</summary>
        public const ushort ConsumeRequest = 0x130;
        /// <summary>0x138 需求变化事实。</summary>
        public const ushort NeedChanged = 0x138;
        /// <summary>0x139 饥饿触底事实(0x13C 的饥饿别名,UI 兼容)。</summary>
        public const ushort Starving = 0x139;
        /// <summary>0x13A 感染疾病事实。</summary>
        public const ushort DiseaseContracted = 0x13A;
        /// <summary>0x13B 疾病治愈事实。</summary>
        public const ushort DiseaseCured = 0x13B;
        /// <summary>0x13C 需求触底事实(任一需求首次触底)。</summary>
        public const ushort NeedCritical = 0x13C;

        // ---- FarmCore(0x140-0x14F)----
        /// <summary>0x140 种植请求。</summary>
        public const ushort PlantRequest = 0x140;
        /// <summary>0x141 浇水请求。</summary>
        public const ushort WaterRequest = 0x141;
        /// <summary>0x142 收获请求。</summary>
        public const ushort HarvestRequest = 0x142;
        /// <summary>0x143 作物杂交/选种请求(M2)。</summary>
        public const ushort CropCrossRequest = 0x143;
        /// <summary>0x144 施肥请求(M4)。</summary>
        public const ushort FertilizeRequest = 0x144;
        /// <summary>0x145 除虫请求(M4)。</summary>
        public const ushort PesticideRequest = 0x145;
        /// <summary>0x146 播种成功事实(M2)。</summary>
        public const ushort CropPlanted = 0x146;
        /// <summary>0x147 作物枯萎事实(种田 v2)。</summary>
        public const ushort CropWithered = 0x147;
        /// <summary>0x148 作物成长阶段事实。</summary>
        public const ushort CropGrown = 0x148;
        /// <summary>0x149 虫害爆发事实。</summary>
        public const ushort CropPest = 0x149;
        /// <summary>0x14A 收获事实。</summary>
        public const ushort CropHarvested = 0x14A;
        /// <summary>0x14B 作物杂交完成事实(M2)。</summary>
        public const ushort CropCrossed = 0x14B;
        /// <summary>0x14C 施肥完成事实(M4;V=肥力)。</summary>
        public const ushort Fertilized = 0x14C;
        /// <summary>0x14D 除虫完成事实(M4;V=剩余虫害)。</summary>
        public const ushort PesticideApplied = 0x14D;
        /// <summary>0x14E 再生作物可再收事实(种田 v2)。</summary>
        public const ushort CropRegrown = 0x14E;

        // ---- BreedCore(0x150-0x15F)----
        /// <summary>0x150 繁殖请求。</summary>
        public const ushort BreedRequest = 0x150;
        /// <summary>0x151 驯服尝试请求。</summary>
        public const ushort TameAttemptRequest = 0x151;
        /// <summary>0x152 孵化请求。</summary>
        public const ushort HatchRequest = 0x152;
        /// <summary>0x158 子代出生事实(EntityCore 订阅落成实体)。</summary>
        public const ushort OffspringBorn = 0x158;
        /// <summary>0x159 产蛋事实。</summary>
        public const ushort EggLaid = 0x159;
        /// <summary>0x15A 驯服成功事实。</summary>
        public const ushort Tamed = 0x15A;
        /// <summary>0x15B 逃逸事实。</summary>
        public const ushort Escape = 0x15B;

        // ---- ItemCore(0x160-0x16F)----
        /// <summary>0x160 物品转移请求(一切物品移动的唯一写入口)。</summary>
        public const ushort TransferRequest = 0x160;
        /// <summary>0x161 合成请求。</summary>
        public const ushort CraftRequest = 0x161;
        /// <summary>0x162 装备请求。</summary>
        public const ushort EquipRequest = 0x162;
        /// <summary>0x163 知识授予请求。</summary>
        public const ushort KnowledgeGrantRequest = 0x163;
        /// <summary>0x168 物品转移事实。</summary>
        public const ushort ItemTransferred = 0x168;
        /// <summary>0x169 合成完成事实。</summary>
        public const ushort Crafted = 0x169;
        /// <summary>0x16A 知识解锁事实。</summary>
        public const ushort KnowledgeUnlocked = 0x16A;
        /// <summary>0x16C 工具补水请求(种田 v2;T=持有者)。</summary>
        public const ushort ToolRefillRequest = 0x16C;
        /// <summary>0x16D 耐久消耗请求(M4;T=持有者,P={itemRef, amount})。</summary>
        public const ushort DurabilityWearRequest = 0x16D;
        /// <summary>0x16B 装备更新事实。</summary>
        public const ushort Equipped = 0x16B;
        /// <summary>0x16E 工具补水完成事实。</summary>
        public const ushort ToolRefilled = 0x16E;

        // ---- EconomyCore(0x170-0x17F)----
        /// <summary>0x170 交易请求。</summary>
        public const ushort TradeRequest = 0x170;
        /// <summary>0x171 挂单请求。</summary>
        public const ushort OrderPlaceRequest = 0x171;
        /// <summary>0x178 交易完成事实。</summary>
        public const ushort TradeCompleted = 0x178;
        /// <summary>0x179 价格变化事实。</summary>
        public const ushort PriceChanged = 0x179;
        /// <summary>0x17A 订单成交事实。</summary>
        public const ushort OrderFilled = 0x17A;

        // ---- MoralityCore(0x180-0x18F)----
        /// <summary>0x180 行为上报请求(唯一计分入口)。</summary>
        public const ushort ActReportRequest = 0x180;
        /// <summary>0x188 道德值变化事实。</summary>
        public const ushort MoralityChanged = 0x188;
        /// <summary>0x189 悬赏标记事实。</summary>
        public const ushort BountyMarked = 0x189;
        /// <summary>0x18A 阵营敌视变化事实。</summary>
        public const ushort FactionHostilityChanged = 0x18A;

        // ---- AICore(0x190-0x19F)----
        /// <summary>0x190 任务分配请求。</summary>
        public const ushort TaskAssignRequest = 0x190;
        /// <summary>0x191 小队指令请求。</summary>
        public const ushort SquadOrderRequest = 0x191;
        /// <summary>0x198 任务完成事实。</summary>
        public const ushort TaskCompleted = 0x198;
        /// <summary>0x199 对话开始事实。</summary>
        public const ushort DialogueStarted = 0x199;
        /// <summary>0x19A 生产失败事实(B2b:T=执行者;采集/农活无法执行,表现层提示)。</summary>
        public const ushort WorkFailed = 0x19A;

        // ---- AutoCore(0x1A0-0x1AF)----
        /// <summary>0x1A0 机器放置请求。</summary>
        public const ushort MachinePlaceRequest = 0x1A0;
        /// <summary>0x1A1 网络连接请求。</summary>
        public const ushort NetworkConnectRequest = 0x1A1;
        /// <summary>0x1A2 机器投料请求(M3)。</summary>
        public const ushort MachineInsertRequest = 0x1A2;
        /// <summary>0x1A3 机器取货请求(M3)。</summary>
        public const ushort MachineExtractRequest = 0x1A3;
        /// <summary>0x1A4 机器拆除请求(M3)。</summary>
        public const ushort MachineRemoveRequest = 0x1A4;
        /// <summary>0x1A5 逻辑开关切换请求(M3)。</summary>
        public const ushort MachineToggleRequest = 0x1A5;
        /// <summary>0x1A7 机器拆除事实(M3)。</summary>
        public const ushort MachineRemoved = 0x1A7;
        /// <summary>0x1A8 机器状态变化事实。</summary>
        public const ushort MachineStateChanged = 0x1A8;
        /// <summary>0x1A9 网络变化事实。</summary>
        public const ushort NetworkChanged = 0x1A9;
        /// <summary>0x1AA 管道吞吐事实。</summary>
        public const ushort ItemThroughPipe = 0x1AA;

        // ---- QuestCore(0x1B0-0x1BF)----
        /// <summary>0x1B0 任务接取请求。</summary>
        public const ushort QuestAcceptRequest = 0x1B0;
        /// <summary>0x1B1 任务推进请求。</summary>
        public const ushort QuestProgressRequest = 0x1B1;
        /// <summary>0x1B8 任务接取事实。</summary>
        public const ushort QuestAccepted = 0x1B8;
        /// <summary>0x1B9 任务推进事实。</summary>
        public const ushort QuestProgressed = 0x1B9;
        /// <summary>0x1BA 任务完成事实。</summary>
        public const ushort QuestCompleted = 0x1BA;
        /// <summary>0x1BB 奖励发放事实。</summary>
        public const ushort RewardGranted = 0x1BB;
        /// <summary>0x1BC 动态任务板刷新事实(M2)。</summary>
        public const ushort QuestBoardUpdated = 0x1BC;

        // ---- GatheringCore(0x1C0-0x1CF,v0.3 新增域)----
        /// <summary>0x1C0 采集请求(T=采集者)。</summary>
        public const ushort GatherRequest = 0x1C0;
        /// <summary>0x1C8 采集完成事实(Quest 采集目标订阅)。</summary>
        public const ushort Gathered = 0x1C8;
        /// <summary>0x1C9 采集物再生事实。</summary>
        public const ushort GatherableRespawned = 0x1C9;

        // ---- AchievementCore(0x1D0-0x1DF,M5 新增域)----
        /// <summary>0x1D1 成就解锁事实(T=玩家;表现层 toast/面板刷新)。</summary>
        public const ushort AchievementUnlocked = 0x1D1;

        // ---- 统一技能域(0x1E0-0x1EF,S 批新增;与 EntityCore 0x100-0x10F 相邻但独立分段)----
        /// <summary>0x1E0 技能授予请求(T=获得技能的实体;V=技能句柄,来源见载荷)。</summary>
        public const ushort SkillGrantRequest = 0x1E0;
        /// <summary>0x1E1 技能变更事实(T=实体;V=技能句柄;表现层刷新技能书)。</summary>
        public const ushort SkillChanged = 0x1E1;
        /// <summary>0x1E2 天赋待选事实(T=玩家;载荷 = 3 个候选技能句柄)。</summary>
        public const ushort TalentDraftOpened = 0x1E2;

        // ---- S1 仓廪(0x1F0-0x1FF)----
        /// <summary>0x1F0 仓廪拆除落地失败事实(载荷 = 格/物品/数量;物品暂存待重试,表现层提示)。</summary>
        public const ushort StorageDropFailed = 0x1F0;
        /// <summary>0x1F1 投递落地提示事实(S2:投放点/背包都收不下,产出落在地面;同目标同 tick 限频一次)。</summary>
        public const ushort StorageFull = 0x1F1;
    }

    /// <summary>
    /// C1 命令(01 §1.5):表现层/AI → 模拟层的统一入口,16 字节紧凑结构。
    /// 入队不校验;tick 消费时由目标域模块校验(施法者是否眩晕、距离、冷却),
    /// 非法命令 = 丢弃 + 开发日志,永不崩溃(01 §1.11)。NPC 与玩家共用本通道。
    /// </summary>
    public readonly struct SimCommand
    {
        /// <summary>命令类型(见 <see cref="CommandIds"/>,01 §1.5 命令类型表)。</summary>
        public readonly ushort Type;

        /// <summary>执行者(玩家或 AI 控制的实体)。</summary>
        public readonly EntityId Actor;

        /// <summary>高频命令的打包参数 A(方向/格子坐标/槽位等,01 §1.5)。</summary>
        public readonly int A;

        /// <summary>高频命令的打包参数 B(01 §1.5)。</summary>
        public readonly int B;

        /// <summary>TickArena 句柄:低频复杂命令的 JSON 载荷,0 = 无。</summary>
        public readonly uint Payload;

        public SimCommand(ushort type, EntityId actor, int a, int b, uint payload = 0)
        {
            Type = type;
            Actor = actor;
            A = a;
            B = b;
            Payload = payload;
        }

        public override string ToString() => $"cmd{Type}(actor={Actor}, a={A}, b={B})";
    }

    /// <summary>C1 命令类型常量表(01 §1.5 命令类型表,ID 即 ABI)。</summary>
    public static class CommandIds
    {
        public const ushort MoveTo = 1;        // A=目标格 x,B=目标格 y
        public const ushort StopMove = 2;
        public const ushort CastSkill = 3;     // A=技能槽 0-3,B=方向枚举(0-7);指向性技能目标格走 JSON 载荷
        public const ushort BasicAttack = 4;   // A=目标 EntityId 低 32 位
        public const ushort Interact = 5;      // A=目标 EntityId
        public const ushort PlaceBlock = 6;    // A=格 x,B=格 y;载荷 {"block":"...","rotation":n}
        public const ushort RemoveBlock = 7;   // A=格 x,B=格 y
        public const ushort UseItem = 8;       // A=背包槽
        public const ushort DropItem = 9;      // A=背包槽,B=数量
        public const ushort Equip = 10;        // A=物品引用 ID
        public const ushort Craft = 11;        // A=配方引用 ID,B=次数
        public const ushort BreedRequest = 12; // A=亲本 A,B=亲本 B
        public const ushort TameAttempt = 13;  // A=目标 EntityId
        public const ushort TalkTo = 14;       // A=目标 EntityId
        public const ushort SquadOrder = 15;   // A=命令枚举
        public const ushort TradeAction = 16;  // A=城镇 ID 引用,B=数量
        public const ushort QuestChoice = 17;  // A=任务引用 ID,B=选项索引
        public const ushort EatDrink = 18;     // A=背包槽
        public const ushort Gather = 19;       // A=目标格 x,B=目标格 y;载荷=工具槽 JSON(v0.3)
        public const ushort Unequip = 20;      // A=装备槽 1 武器 / 2 护甲 / 3 饰品(M1)
        public const ushort Plant = 21;        // A=格 x,B=格 y;payload=种子物品句柄(M2)
        public const ushort Harvest = 22;      // A=格 x,B=格 y(M2)
        public const ushort Water = 23;        // A=格 x,B=格 y(M2)
        public const ushort CropCross = 24;    // A=地块 A,B=地块 B(M2 杂交选种)
        public const ushort QuestAccept = 25;  // A=任务引用(0xFF 无);B=任务板索引(0xFFFF = 直接接取);payload=任务引用(M2)
        public const ushort MachinePlace = 26;   // A=格 x,B=格 y;payload=机器句柄(M3)
        public const ushort MachineRemove = 27;  // A=格 x,B=格 y(M3)
        public const ushort MachineInsert = 28;  // A=机器 ID,B=物品句柄;payload=数量(M3)
        public const ushort MachineExtract = 29; // A=机器 ID,B=物品句柄;payload=数量(M3)
        public const ushort MachineConnect = 30;// A=机器 ID A,B=机器 ID B;payload=网络类型(M3)
        public const ushort MachineToggle = 31;  // A=机器 ID(M3 逻辑开关)
        public const ushort AssignTask = 32;     // A=实体 ID,B=任务类型;payload=目标实体 ID(M3)
        public const ushort DodgeRoll = 33;      // A=方向 dx,B=方向 dy(?1/0/1;0,0=当前朝向)(M4)
        public const ushort Fertilize = 34;      // A=格 x,B=格 y(M4 施肥)
        public const ushort Pesticide = 35;      // A=格 x,B=格 y(M4 除虫)
        public const ushort SquadOrderCell = 36; // A=目标格 x,B=目标格 y;payload=成员(M4 小队任意目标格)
        public const ushort TradeAtTown = 37;    // A=城镇 ID,B=物品;payload=(数量 & 0xFFFFFF) | (买卖方向 << 24)(M4 多城镇)
        public const ushort StopAttack = 38;     // 松开左键:清除平 A 锁定目标(M5 操作手感)
        public const ushort BasicAttackNow = 39; // 单击立即结算一次平 A(再进入冷却;M5 试玩修复)
        public const ushort TradeAtTownQuality = 40; // A=城镇,B=物品;payload=数量低20位|方向bit20|品质bit24-25(种田 v2)
        public const ushort PlaceDecor = 41;   // A=格 x,B=格 y;payload=装饰句柄低16位|朝向(0..3)<<16(N-012a)
        public const ushort RotateDecor = 42;  // A=格 x,B=格 y;payload=目标朝向 0..3(N-012a)
        public const ushort RemoveDecor = 43;  // A=格 x,B=格 y(footprint 内任意一格;N-012a)
    }
}
