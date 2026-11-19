using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SimCore.Infra;

namespace SimCore.Components
{
    /// <summary>
    /// 组件标记接口(02 §2.7):可存入 IWorld ECS 存储的组件结构体必须实现。
    /// 组件是纯数据(无行为)、unmanaged(可 ref 访问、可确定性序列化);
    /// "所有者域"指数据所有权——存储由 IWorld 托管,跨域读取走域读接口(01 §1.4)。
    /// </summary>
    public interface IComponent { }

    // ========================================================================
    // 固定容量内联数组缓冲区(02 §2.7 数组类组件约定)
    // ------------------------------------------------------------------------
    // 数组类组件(CompPassives/CompStatuses/CompTimers/CompGenome 等)用固定容量
    // 内联数组保证:值语义(组件整体赋值/拷贝无共享引用)、ref 访问、确定性序列化。
    // 超容量由 ContentDB/装配期校验拒绝。InlineArray 结构体内存布局 = 裸数组,
    // 无对象头,可直接映射到存档字节流。
    // ========================================================================

    /// <summary>容量 4 的内联数组缓冲区(技能槽)。</summary>
    [InlineArray(4)]
    public struct Buf4<T> where T : unmanaged
    {
        /// <summary>容量。</summary>
        public const int Capacity = 4;
        private T _e0;
        /// <summary>可变 Span 视图(元素访问 buf[i] 由编译器内联数组原生语义提供,无需自定义索引器)。</summary>
        [UnscopedRef]
        public Span<T> AsSpan() => MemoryMarshal.CreateSpan(ref _e0, Capacity);
        /// <summary>只读 Span 视图。</summary>
        [UnscopedRef]
        public ReadOnlySpan<T> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref _e0, Capacity);
        /// <summary>整体清零。</summary>
        public void Clear() => AsSpan().Clear();
    }

    /// <summary>容量 8 的内联数组缓冲区(任务队列/掉落表引用)。</summary>
    [InlineArray(8)]
    public struct Buf8<T> where T : unmanaged
    {
        /// <summary>容量。</summary>
        public const int Capacity = 8;
        private T _e0;
        /// <summary>可变 Span 视图(元素访问 buf[i] 由编译器内联数组原生语义提供,无需自定义索引器)。</summary>
        [UnscopedRef]
        public Span<T> AsSpan() => MemoryMarshal.CreateSpan(ref _e0, Capacity);
        /// <summary>只读 Span 视图。</summary>
        [UnscopedRef]
        public ReadOnlySpan<T> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref _e0, Capacity);
        /// <summary>整体清零。</summary>
        public void Clear() => AsSpan().Clear();
    }

    /// <summary>容量 16 的内联数组缓冲区(状态栈/定时器/效用权重)。</summary>
    [InlineArray(16)]
    public struct Buf16<T> where T : unmanaged
    {
        /// <summary>容量。</summary>
        public const int Capacity = 16;
        private T _e0;
        /// <summary>可变 Span 视图(元素访问 buf[i] 由编译器内联数组原生语义提供,无需自定义索引器)。</summary>
        [UnscopedRef]
        public Span<T> AsSpan() => MemoryMarshal.CreateSpan(ref _e0, Capacity);
        /// <summary>只读 Span 视图。</summary>
        [UnscopedRef]
        public ReadOnlySpan<T> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref _e0, Capacity);
        /// <summary>整体清零。</summary>
        public void Clear() => AsSpan().Clear();
    }

    /// <summary>容量 32 的内联数组缓冲区(被动引用/可见性 bitmap)。</summary>
    [InlineArray(32)]
    public struct Buf32<T> where T : unmanaged
    {
        /// <summary>容量。</summary>
        public const int Capacity = 32;
        private T _e0;
        /// <summary>可变 Span 视图(元素访问 buf[i] 由编译器内联数组原生语义提供,无需自定义索引器)。</summary>
        [UnscopedRef]
        public Span<T> AsSpan() => MemoryMarshal.CreateSpan(ref _e0, Capacity);
        /// <summary>只读 Span 视图。</summary>
        [UnscopedRef]
        public ReadOnlySpan<T> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref _e0, Capacity);
        /// <summary>整体清零。</summary>
        public void Clear() => AsSpan().Clear();
    }

    /// <summary>容量 512 字节的内联数组缓冲区(基因组打包位点对:≤255 位点 × 4 字节/位点)。</summary>
    [InlineArray(512)]
    public struct Buf512<T> where T : unmanaged
    {
        /// <summary>容量(元素数)。</summary>
        public const int Capacity = 512;
        private T _e0;
        /// <summary>可变 Span 视图(元素访问 buf[i] 由编译器内联数组原生语义提供,无需自定义索引器)。</summary>
        [UnscopedRef]
        public Span<T> AsSpan() => MemoryMarshal.CreateSpan(ref _e0, Capacity);
        /// <summary>只读 Span 视图。</summary>
        [UnscopedRef]
        public ReadOnlySpan<T> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref _e0, Capacity);
        /// <summary>整体清零。</summary>
        public void Clear() => AsSpan().Clear();
    }

    // ========================================================================
    // 组件目录(第一版 24 个,02 §2.7;M0 实现子集,其余结构就位供后续里程碑)
    // ========================================================================

    /// <summary>
    /// CompPosition(所有者域:WorldCore):世界格坐标 + 朝向。
    /// Facing 取值 0-7 = N,NE,E,SE,S,SW,W,NW,与 GridMath.Neighbors8 方向序对齐。
    /// </summary>
    public struct CompPosition : IComponent
    {
        /// <summary>当前格坐标。</summary>
        public Cell Cell;
        /// <summary>朝向(0-7,北起顺时针)。</summary>
        public byte Facing;
    }

    /// <summary>
    /// CompMovement(所有者域:WorldCore):沿路径移动状态。
    /// PathRef 指向 WorldCore 持有的路径点数组(pathRef 无效 = 无移动);
    /// Progress 为 Fp32 累积进度(格单位,每 tick 累加 Speed/30)。
    /// </summary>
    public struct CompMovement : IComponent
    {
        /// <summary>路径引用(WorldCore 路径表下标,-1 = 无)。</summary>
        public int PathRef;
        /// <summary>移动速度(格/tick,由 MoveSpeed 派生属性编译产物)。</summary>
        public Fp32 Speed;
        /// <summary>当前段累积进度(格)。</summary>
        public Fp32 Progress;
    }

    /// <summary>
    /// CompStats(所有者域:EntityCore):当前血量/蓝量与视图失效哈希。
    /// StatHash = 全部派生属性编译产物的哈希,变化即表现层重读详情(C2 stat_hash);
    /// ModifierVersion 单调递增,标记修饰器栈变更。
    /// </summary>
    public struct CompStats : IComponent
    {
        /// <summary>当前血量。</summary>
        public Fp32 Hp;
        /// <summary>当前蓝量。</summary>
        public Fp32 Mp;
        /// <summary>派生属性块哈希(表现层脏判定)。</summary>
        public int StatHash;
        /// <summary>修饰器栈版本号(每次 0x101/0x102/0x103 生效 +1)。</summary>
        public uint ModifierVersion;
    }

    /// <summary>
    /// CompStatBlock(所有者域:EntityCore):修饰器栈编译产物的三个哈希。
    /// 实际派生属性表(base+Σadd ×Πmult)由 EntityCore 按实体持有,本组件哈希用于
    /// 跨模块 O(1) 判断"该实体的属性视图是否与某缓存一致"(02 §2.7)。
    /// </summary>
    public struct CompStatBlock : IComponent
    {
        /// <summary>基础属性集哈希(种族/职业曲线)。</summary>
        public int BaseHash;
        /// <summary>加法修正集哈希。</summary>
        public int AdditiveHash;
        /// <summary>乘法修正集哈希。</summary>
        public int MultHash;
    }

    /// <summary>
    /// CompPassives(所有者域:EntityCore):被动引用数组,按(优先级, ID)升序排序。
    /// 每角色 ≤20(02 §2.7),超限由 EntityCore 校验拒绝。
    /// </summary>
    public struct CompPassives : IComponent
    {
        /// <summary>被动引用(统一技能表句柄,kind != active),前 Count 项有效且已排序。</summary>
        public Buf32<uint> Refs;
        /// <summary>与 Refs 对齐的技能等级(1..6;0 = 旧档缺省,按 1 处理)。</summary>
        public Buf32<byte> Levels;
        /// <summary>有效条目数。</summary>
        public byte Count;
    }

    /// <summary>
    /// CompStatuses(所有者域:EntityCore):状态栈(StatusEffectStack 模块维护)。
    /// 条目序 = 应用顺序(TickDecay/QueryModifiers 的行序契约,03 §3.4)。
    /// </summary>
    public struct CompStatuses : IComponent
    {
        /// <summary>状态条目,前 Count 项有效。</summary>
        public Buf16<StatusEntry> Entries;
        /// <summary>有效条目数(≤16,装配期校验拒绝超限)。</summary>
        public byte Count;
    }

    /// <summary>
    /// 状态条目(03 §3.4):RemainingTicks=0 表示永久状态(不衰减);
    /// Source 为施加者实体(independent 栈规则按 source 独立成条)。
    /// </summary>
    public struct StatusEntry
    {
        /// <summary>状态 ID(status 表句柄)。</summary>
        public ushort StatusId;
        /// <summary>剩余 tick(0 = 永久)。</summary>
        public int RemainingTicks;
        /// <summary>层数。</summary>
        public byte Stacks;
        /// <summary>施加者。</summary>
        public EntityId Source;
    }

    /// <summary>
    /// CompTimers(所有者域:EntityCore):绝对 tick 定时器(TimerSystem 模块维护)。
    /// 条目按 TimerId 升序维持(≤16 项);timerId 1-8 引擎内建,0x0100+ 由 ContentDB 分配且全局唯一。
    /// </summary>
    public struct CompTimers : IComponent
    {
        /// <summary>定时器条目,前 Count 项有效且按 TimerId 升序。</summary>
        public Buf16<TimerEntry> Entries;
        /// <summary>有效条目数。</summary>
        public byte Count;
    }

    /// <summary>定时器条目(03 §3.3):绝对到期 tick,就绪语义 nowTick &gt;= DueTick。</summary>
    public struct TimerEntry
    {
        /// <summary>定时器 ID。</summary>
        public ushort TimerId;
        /// <summary>绝对到期 tick。</summary>
        public ulong DueTick;
    }

    /// <summary>引擎内建定时器 ID(03 §3.3;0x0100+ 由 ContentDB 分配)。</summary>
    public enum TimerId : ushort
    {
        /// <summary>通用冷却(技能/平 A 间隔)。</summary>
        Cooldown = 1,
        /// <summary>繁殖冷却。</summary>
        BreedCooldown = 2,
        /// <summary>驯服动作计时。</summary>
        Tame = 3,
        /// <summary>疾病潜伏期。</summary>
        DiseaseIncubation = 4,
        /// <summary>机器工作周期。</summary>
        MachineCycle = 5,
        /// <summary>作物生长阶段。</summary>
        CropStage = 6,
        /// <summary>免疫窗口。</summary>
        ImmunityWindow = 7,
        /// <summary>逃逸冷却。</summary>
        EscapeCooldown = 8,
    }

    /// <summary>
    /// CompSkills(所有者域:EntityCore):技能槽(M4:职业技能在前 + 武器技能在后,最多 8 个)。
    /// ReadyTick = 冷却就绪的绝对 tick(CompTimers 冷却到期时同步刷新)。
    /// </summary>
    public struct CompSkills : IComponent
    {
        /// <summary>技能槽,前 Count 项有效(0..ClassCount 为职业技能,之后为武器技能)。</summary>
        public Buf8<SkillSlot> Slots;
        /// <summary>有效槽数。</summary>
        public byte Count;
        /// <summary>职业技能槽数量(武器技能从该下标开始)。</summary>
        public byte ClassCount;
    }

    /// <summary>技能槽条目(04 §4.3):SkillRef 为统一技能表句柄。</summary>
    public struct SkillSlot
    {
        /// <summary>技能引用。</summary>
        public ushort SkillRef;
        /// <summary>冷却就绪 tick(nowTick &gt;= ReadyTick 即就绪)。</summary>
        public ulong ReadyTick;
        /// <summary>技能等级(1..6;0 = 旧档缺省按 1)。</summary>
        public int Level;
        /// <summary>来源(<see cref="Content.SkillSource"/>;用于武器技能轨重建时保留已学技能)。</summary>
        public byte Source;
    }

    /// <summary>
    /// CompActiveSlots(所有者域:EntityCore):主动技能快捷槽(需求 S-09:只有 2 个)。
    /// 槽位引用技能书条目;冷却/等级在 CompSkills 条目上,换槽不丢冷却。
    /// </summary>
    public struct CompActiveSlots : IComponent
    {
        /// <summary>槽位技能引用(0 = 空;最多 2 项)。</summary>
        public Buf8<ushort> Slots;
        /// <summary>有效槽数(0..2;固定读取前 2 项)。</summary>
        public byte Count;
    }

    /// <summary>CompInventory(所有者域:ItemCore):库存表引用(M1 起使用)。</summary>
    public struct CompInventory : IComponent
    {
        /// <summary>ItemCore 库存表行引用。</summary>
        public int OwnerRef;
    }

    /// <summary>
    /// CompGenome(所有者域:BreedCore):二倍体打包位点对(03 §3.6)。
    /// 每个等位基因 2 字节 (locusIdx, alleleIdx),二倍体每位点 4 字节;
    /// 数组序 = genes 表 loci 行序,禁止重排。M2 起使用。
    /// </summary>
    public struct CompGenome : IComponent
    {
        /// <summary>打包位点对字节,前 Length 字节有效。</summary>
        public Buf512<byte> Bytes;
        /// <summary>有效字节数(位点数 × 4)。</summary>
        public ushort Length;
    }

    /// <summary>CompTaming(所有者域:BreedCore):驯服度与驯服者(M1 起使用)。</summary>
    public struct CompTaming : IComponent
    {
        /// <summary>驯服度(0..1,低于阈值触发逃逸判定)。</summary>
        public Fp32 Tameness;
        /// <summary>驯服者(无主 = Invalid)。</summary>
        public EntityId Tamer;
        /// <summary>逃逸冷却计数。</summary>
        public byte EscapeCooldown;
    }

    /// <summary>
    /// CompEgg(所有者域:BreedCore):卵生繁殖的蛋实体(M2)。
    /// 蛋实体 = CompPosition + CompEgg,不参与角色属性/战斗;到期由 BreedCore 孵化。
    /// </summary>
    public struct CompEgg : IComponent
    {
        /// <summary>种族句柄(子代种族)。</summary>
        public ushort RaceRef;
        /// <summary>孵化到期 tick。</summary>
        public ulong HatchDueTick;
        /// <summary>主人。</summary>
        public EntityId Owner;
    }

    /// <summary>
    /// CompGroundItem(所有者域:ItemCore):地面掉落物实体(M4)。
    /// 实体 = CompPosition + CompGroundItem;拾取延迟后自动入玩家背包,到期未拾取则消失。
    /// </summary>
    public struct CompGroundItem : IComponent
    {
        /// <summary>物品句柄。</summary>
        public ushort ItemId;
        /// <summary>数量。</summary>
        public int Count;
        /// <summary>剩余耐久(0 = 无耐久/未记录,拾取时回退模板值)。</summary>
        public int Durability;
        /// <summary>可拾取 tick(丢弃后的保护期,防原地瞬间捡回)。</summary>
        public ulong PickupTick;
        /// <summary>消失 tick(0 = 不自动消失)。</summary>
        public ulong DespawnTick;
        /// <summary>种子基因组(M4 每粒种子基因;GenomeLength = 0 = 无)。</summary>
        public Buf32<byte> Genome;
        /// <summary>基因组有效长度。</summary>
        public byte GenomeLength;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极;种田 v2)。</summary>
        public byte Quality;
    }

    /// <summary>CompMorality(所有者域:MoralityCore):道德值与状态位(M2 起使用)。</summary>
    public struct CompMorality : IComponent
    {
        /// <summary>道德值(clamp[-1000, 1000])。</summary>
        public int Morality;
        /// <summary>道德状态位(正常/警惕/敌视/通缉)。</summary>
        public ushort Flags;
    }

    /// <summary>CompNeeds(所有者域:SurvivalCore):四项生存压力(M1 起使用)。</summary>
    public struct CompNeeds : IComponent
    {
        /// <summary>饥饿(0..1,0=饿死线)。</summary>
        public Fp32 Hunger;
        /// <summary>口渴。</summary>
        public Fp32 Thirst;
        /// <summary>体温(℃)。</summary>
        public Fp32 BodyTemp;
        /// <summary>疾病压力。</summary>
        public Fp32 Disease;
    }

    /// <summary>CompTaskQueue(所有者域:AICore):任务表引用队列(M2 起使用)。</summary>
    public struct CompTaskQueue : IComponent
    {
        /// <summary>任务引用,前 Count 项有效(按优先级降序排列)。</summary>
        public Buf8<uint> TaskRefs;
        /// <summary>任务优先级(与 TaskRefs 平行;数值越大越先执行)。</summary>
        public Buf8<byte> Priorities;
        /// <summary>有效任务数。</summary>
        public byte Count;
    }

    /// <summary>CompUtility(所有者域:AICore):效用评估权重缓存(M2 起使用)。</summary>
    public struct CompUtility : IComponent
    {
        /// <summary>效用权重,前 Count 项有效。</summary>
        public Buf16<int> Weights;
        /// <summary>有效权重数。</summary>
        public byte Count;
    }

    /// <summary>CompFaction(所有者域:MoralityCore):阵营归属与声望(M2 起使用)。</summary>
    public struct CompFaction : IComponent
    {
        /// <summary>阵营引用(factions 表句柄)。</summary>
        public ushort FactionRef;
        /// <summary>声望(-128..127)。</summary>
        public sbyte Reputation;
    }

    /// <summary>CompCrop(所有者域:FarmCore):作物地块引用(M2 起使用)。</summary>
    public struct CompCrop : IComponent
    {
        /// <summary>FarmCore 地块表行引用(-1 = 无)。</summary>
        public int PlotRef;
    }

    /// <summary>CompMachine(所有者域:AutoCore):机器引用与状态(M3 起使用)。</summary>
    public struct CompMachine : IComponent
    {
        /// <summary>AutoCore 机器表行引用。</summary>
        public uint MachineRef;
        /// <summary>机器状态(0 idle / 1 working / 2 starved / 3 blocked)。</summary>
        public byte State;
    }

    /// <summary>CompNetworkNode(所有者域:AutoCore):能源/管道网络节点(M3 起使用)。</summary>
    public struct CompNetworkNode : IComponent
    {
        /// <summary>AutoCore 网络节点表引用。</summary>
        public uint NodeRef;
        /// <summary>网络类型(energy/pipe/logic)。</summary>
        public ushort NetKind;
    }

    /// <summary>CompVision(所有者域:AICore):可见性 bitmap(M2 起使用)。</summary>
    public struct CompVision : IComponent
    {
        /// <summary>可见性 bitmap,前 Count 字节有效。</summary>
        public Buf32<byte> VisibleCache;
        /// <summary>有效字节数。</summary>
        public byte Count;
    }

    /// <summary>CompSquad(所有者域:AICore):小队归属与指令(M3)。</summary>
    public struct CompSquad : IComponent
    {
        /// <summary>队长(0 = 无小队)。</summary>
        public EntityId Leader;
        /// <summary>指令(0 跟随 / 1 停留 / 2 攻击 / 3 移动到格)。</summary>
        public byte Order;
        /// <summary>目标格(Order=3 用)。</summary>
        public short TargetX;
        public short TargetY;
        /// <summary>攻击目标(Order=2 用)。</summary>
        public EntityId Target;
    }

    /// <summary>
    /// CompDespawnRule(所有者域:WorldCore):野生实体超时回收规则。
    /// DespawnTick = 绝对回收 tick(野生无名实体不存档、离场消失,T-02)。
    /// </summary>
    public struct CompDespawnRule : IComponent
    {
        /// <summary>回收规则引用(despawn_rules 表句柄)。</summary>
        public ushort RuleRef;
        /// <summary>到期回收的绝对 tick。</summary>
        public ulong DespawnTick;
    }

    /// <summary>CompAI(所有者域:AICore):AI 大脑引用与作息状态(M2 起使用)。</summary>
    public struct CompAI : IComponent
    {
        /// <summary>大脑表引用。</summary>
        public ushort BrainRef;
        /// <summary>作息状态(白天劳作/夜晚归家/守卫)。</summary>
        public byte ScheduleState;
        /// <summary>出生/巢穴格(野生怪最大追击距离的锚点;NPC 为岗位格)。</summary>
        public short HomeX;
        public short HomeY;
    }

    /// <summary>NPC 角色常量(M2:城镇 NPC 身份/作息)。</summary>
    public static class NpcRoles
    {
        /// <summary>非 NPC(玩家/怪物/宠物)。</summary>
        public const byte None = 0;
        /// <summary>农民:自主种植/浇水/收获。</summary>
        public const byte Farmer = 1;
        /// <summary>商人:城镇交易点。</summary>
        public const byte Merchant = 2;
        /// <summary>守卫:通缉玩家追击。</summary>
        public const byte Guard = 3;
    }

    /// <summary>
    /// CompNpc(所有者域:AICore/M2):城镇 NPC 标记与家位置。
    /// role = 0 表示非 NPC(玩家/怪物/宠物),因此所有角色 archetype 都带本组件。
    /// </summary>
    public struct CompNpc : IComponent
    {
        /// <summary>角色(<see cref="NpcRoles"/>)。</summary>
        public byte Role;
        /// <summary>名字索引(表现层按角色+索引生成称呼)。</summary>
        public byte NameIndex;
        /// <summary>家格 X。</summary>
        public short HomeX;
        /// <summary>家格 Y。</summary>
        public short HomeY;
        /// <summary>所属派系句柄(M4;0 = 无派系)。</summary>
        public ushort FactionRef;
    }

    /// <summary>CompLoot(所有者域:CombatCore):掉落表引用集(击杀时抽取)。</summary>
    public struct CompLoot : IComponent
    {
        /// <summary>掉落表引用,前 Count 项有效。</summary>
        public Buf8<uint> DropTableRefs;
        /// <summary>有效引用数。</summary>
        public byte Count;
    }

    /// <summary>
    /// CompProjectile(所有者域:CombatCore):投射物飞行状态。
    /// T = 已飞行时间(tick);每 tick T += 速度步进,GridMath 步进 + 碰撞检测(04 §4.3)。
    /// </summary>
    public struct CompProjectile : IComponent
    {
        /// <summary>起点格。</summary>
        public Cell Origin;
        /// <summary>目标格。</summary>
        public Cell Target;
        /// <summary>已飞行时间(tick)。</summary>
        public Fp32 T;
        /// <summary>技能引用(命中结算回查技能定义)。</summary>
        public ushort SkillRef;
    }

    // ========================================================================
    // 属性键注册表(03 §3.7 原语与 04 §4.2 属性编译共用)
    // ========================================================================

    /// <summary>
    /// 属性键(StatKey):0x101 属性修正请求、被动 stat_add/stat_mult 原语、
    /// 属性编译 (base+Σadd)×Πmult 的统一键空间。第一版固定集;扩展需同步
    /// ContentDB 注册表与表现层属性面板映射。
    /// </summary>
    public enum StatKey : ushort
    {
        /// <summary>主属性:力量。</summary>
        Str = 1,
        /// <summary>主属性:敏捷。</summary>
        Agi = 2,
        /// <summary>主属性:智力。</summary>
        Int = 3,
        /// <summary>主属性:体力。</summary>
        Vit = 4,
        /// <summary>最大血量。</summary>
        MaxHp = 5,
        /// <summary>最大蓝量。</summary>
        MaxMp = 6,
        /// <summary>血量回复(tick)。</summary>
        HpRegen = 7,
        /// <summary>蓝量回复(tick)。</summary>
        MpRegen = 8,
        /// <summary>攻击力(平 A 基数)。</summary>
        Attack = 9,
        /// <summary>护甲(物理减免)。</summary>
        Armor = 10,
        /// <summary>抗性(法术减免)。</summary>
        Resist = 11,
        /// <summary>移动速度(格/tick)。</summary>
        MoveSpeed = 12,
        /// <summary>攻速(次/tick 的倒数表示,1 = 每 30 tick 一击)。</summary>
        AttackSpeed = 13,
        /// <summary>暴击率(0..1)。</summary>
        CritChance = 14,
        /// <summary>暴击倍率(1.5 = 150%)。</summary>
        CritMult = 15,
        /// <summary>吸血率(0..1)。</summary>
        Lifesteal = 16,
        /// <summary>反弹率(0..1)。</summary>
        Reflect = 17,
        /// <summary>伤害输出修正(乘法)。</summary>
        DamageOut = 18,
        /// <summary>冷却修正(乘法,1 = 不变)。</summary>
        CooldownMult = 19,
        /// <summary>消耗修正(乘法)。</summary>
        CostMult = 20,
        /// <summary>掉落率修正(加法)。</summary>
        DropRate = 21,
        /// <summary>经验率修正(乘法)。</summary>
        ExpRate = 22,
        /// <summary>护盾池(状态 shield 的每层盾量来源)。</summary>
        ShieldPool = 23,
        /// <summary>
        /// 幸运(v0.3 新增,衍生属性):仅影响掉落稀有件权重(LootTable luck 挂钩,03 §3.12)。
        /// 不进主属性加点,来源 = 装备/天赋/被动(0x101/静态被动 stat_add)。
        /// </summary>
        Luck = 24,
        /// <summary>作物生长速率修正(加法倍率;FarmCore 基因表现型用,M2)。</summary>
        CropGrowth = 25,
        /// <summary>作物产量修正(加法倍率;FarmCore 收获用,M2)。</summary>
        CropYield = 26,
        /// <summary>作物抗虫修正(加法,0..1;FarmCore 虫害判定用,M2)。</summary>
        CropPestResist = 27,
        /// <summary>作物气候耐受修正(温度区间外扩 ℃;FarmCore 环境因子用,M2)。</summary>
        CropHardiness = 28,
        // ---- S 批新增(只追加;消费点见设计 09 §3.7.4)----
        /// <summary>所有技能等级上限加成(加法;运行时夹取 3..6)。</summary>
        SkillMaxLevelBonus = 29,
        /// <summary>采集耗时倍率(乘法,1 = 不变;GatheringCore)。</summary>
        GatherSpeedMult = 30,
        /// <summary>采集掉落倍率(乘法;GatheringCore)。</summary>
        GatherDropMult = 31,
        /// <summary>范围采集半径(格;0 = 无)。</summary>
        GatherAreaRadius = 32,
        /// <summary>自动收获半径(格;0 = 无)。</summary>
        AutoHarvestRadius = 33,
        /// <summary>家畜副产品产量倍率(乘法)。</summary>
        LivestockProductMult = 34,
        /// <summary>家畜繁殖成功率加成(加法,0..1)。</summary>
        BreedChanceAdd = 35,
        /// <summary>管道吞吐倍率(乘法)。</summary>
        PipeThroughputMult = 36,
        /// <summary>仓储/机器缓冲容量倍率(乘法)。</summary>
        StorageCapacityMult = 37,
        /// <summary>自动灼烧半径(格;0 = 无)。</summary>
        AutoBurnRadius = 38,
        /// <summary>自动灼烧伤害(tick 间隔由 AutoCore 读)。</summary>
        AutoBurnDamage = 39,
        /// <summary>怪物掉落倍率(乘法)。</summary>
        LootMult = 40,
        /// <summary>生存四类衰减倍率(乘法,1 = 不变)。</summary>
        SurvivalDecayMult = 41,
        /// <summary>银行存款利率加成(加法;银行冻结时仅数据)。</summary>
        BankInterestAdd = 42,
        /// <summary>商店买入价倍率(乘法)。</summary>
        ShopPriceMult = 43,
        /// <summary>商店卖出价倍率(乘法)。</summary>
        ShopSellMult = 44,
        /// <summary>交易手续费倍率(乘法)。</summary>
        TradeFeeMult = 45,
        /// <summary>合成材料消耗倍率(乘法)。</summary>
        CraftCostMult = 46,
        /// <summary>合成双产概率(加法,0..1)。</summary>
        CraftExtraOutputChance = 47,
        /// <summary>额外装备槽数量(加法;EntityCore/ItemCore)。</summary>
        ExtraEquipSlot = 48,
        /// <summary>饥饿免疫(0 = 无,1 = 完全不饿;线性减免)。</summary>
        HungerImmunity = 49,
        /// <summary>口渴免疫(0 = 无,1 = 完全不渴)。</summary>
        ThirstImmunity = 50,
        /// <summary>疾病免疫(0 = 无,1 = 完全不病)。</summary>
        DiseaseImmunity = 51,
        /// <summary>寒冷免疫(0 = 无,1 = 完全不冷)。</summary>
        ColdImmunity = 52,
        /// <summary>中暑免疫(0 = 无,1 = 完全不中暑)。</summary>
        HeatImmunity = 53,
    }
}
