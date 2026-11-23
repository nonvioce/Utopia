using System;
using SimCore.Infra;

namespace SimCore.Content
{
    // 由 ContentContracts.World.cs 拆出的 v0.3 机器/任务/变异/经济 DTO(仅拆文件,内容与顺序未变)。

    // ========================================================================
    // v0.3 机器 / 任务 / 变异 / 经济(05 §5.2 各表)
    // ========================================================================

    /// <summary>机器类别(05 machines.category;能源已删除,Wire 复用旧 Energy 槽位)。</summary>
    public enum MachineCategory : byte
    {
        /// <summary>逻辑电路(与/或/非/MOS/时钟/开关/灯)。</summary>
        Logic = 0,
        /// <summary>信号线(4 邻域自动连接,只传 0/1)。</summary>
        Wire = 1,
        /// <summary>物品管道。</summary>
        Pipe = 2,
        /// <summary>加工机。</summary>
        Crafter = 3,
        /// <summary>农业机(浇水/采集/孵化)。</summary>
        Farm = 4,
        /// <summary>刷怪塔。</summary>
        Spawner = 5,
        /// <summary>位移机(活塞)。</summary>
        Movement = 6,
    }

    /// <summary>机器加工配方(05 machines.process)。</summary>
    public readonly struct MachineProcessSpec
    {
        /// <summary>输入(行序)。</summary>
        public readonly ushort[] Inputs;
        /// <summary>输出(行序)。</summary>
        public readonly ushort[] Outputs;
        /// <summary>单周期时长(tick)。</summary>
        public readonly int DurationTicks;

        public MachineProcessSpec(ushort[] inputs, ushort[] outputs, int durationTicks)
        {
            Inputs = inputs;
            Outputs = outputs;
            DurationTicks = durationTicks;
        }
    }

    /// <summary>农业机自动动作位(M3 farm_actions)。</summary>
    [Flags]
    public enum MachineFarmActions : byte
    {
        /// <summary>无。</summary>
        None = 0,
        /// <summary>自动浇水。</summary>
        Water = 1,
        /// <summary>自动收获(归机器主人)。</summary>
        Harvest = 2,
        /// <summary>自动播种(机器主人背包种子)。</summary>
        Plant = 4,
        /// <summary>自动孵化(M4 孵化器;半径内到期蛋)。</summary>
        Hatch = 8,
    }

    /// <summary>逻辑电路角色(M3 logic_fn.role)。</summary>
    public enum LogicRole : byte
    {
        /// <summary>非逻辑机。</summary>
        None = 0,
        /// <summary>手动开关(0x1A5 切换)。</summary>
        Switch = 1,
        /// <summary>指示灯(输入为 1 亮;仅表现)。</summary>
        Lamp = 2,
        /// <summary>与门。</summary>
        And = 3,
        /// <summary>或门。</summary>
        Or = 4,
        /// <summary>非门。</summary>
        Not = 5,
        /// <summary>理想 MOS 管:控制端=1 时数据端→输出端。</summary>
        Mos = 6,
        /// <summary>信号发生器/时钟:每 N tick 翻转。</summary>
        Clock = 7,
        /// <summary>B4-e 侦测器:相邻容器/方块状态变化时输出 1 tick 脉冲。</summary>
        Detector = 8,
        /// <summary>B4-e 计数器:输入上升沿累计到阈值时输出 1 tick 脉冲。</summary>
        Counter = 9,
    }

    /// <summary>机器端口位(8 位:每方向 in/out;信号线四向全通)。</summary>
    public static class MachinePorts
    {
        public const byte NIn = 1, NOut = 2, EIn = 4, EOut = 8;
        public const byte SIn = 16, SOut = 32, WIn = 64, WOut = 128;
        public const byte AllIn = NIn | EIn | SIn | WIn;
        public const byte AllOut = NOut | EOut | SOut | WOut;
        public const byte All = AllIn | AllOut;
    }

    /// <summary>机器 DTO(05 §5.2 machines;P3 去能源 + 端口/朝向/节拍)。</summary>
    public readonly struct MachineDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>类别。</summary>
        public readonly MachineCategory Category;
        /// <summary>加工配方(非加工机 = null)。</summary>
        public readonly MachineProcessSpec? Process;
        /// <summary>建造需知识(0 = 无)。</summary>
        public readonly ushort KnowledgeReq;
        /// <summary>农业机自动动作。</summary>
        public readonly MachineFarmActions FarmActions;
        /// <summary>农业机作用半径(格)。</summary>
        public readonly int FarmRadius;
        /// <summary>刷怪塔种族句柄(0 = 无)。</summary>
        public readonly ushort SpawnRaceRef;
        /// <summary>刷怪间隔(tick)。</summary>
        public readonly int SpawnIntervalTicks;
        /// <summary>单塔存活上限。</summary>
        public readonly int SpawnMax;
        /// <summary>逻辑角色。</summary>
        public readonly LogicRole LogicRole;
        /// <summary>取水半径(格;0 = 无需水源)。</summary>
        public readonly int WaterIntakeRadius;
        /// <summary>机器处理间隔(tick;0 = 用默认 10)。</summary>
        public readonly int Interval;
        /// <summary>通用作用半径(采集器 = 1,仅面前 1 格)。</summary>
        public readonly int Range;
        /// <summary>端口位掩码(<see cref="MachinePorts"/>)。</summary>
        public readonly byte Ports;
        /// <summary>默认朝向(0=N/1=E/2=S/3=W)。</summary>
        public readonly byte DefaultRot;
        /// <summary>采集器工具等级(不足 = MissingTool)。</summary>
        public readonly byte ToolTier;
        /// <summary>B4-e 计数器阈值(累计上升沿数;缺省 3)。</summary>
        public readonly int Threshold;

        public MachineDto(ushort id, MachineCategory category, MachineProcessSpec? process,
            ushort knowledgeReq = 0, MachineFarmActions farmActions = MachineFarmActions.None,
            int farmRadius = 0, ushort spawnRaceRef = 0, int spawnIntervalTicks = 0,
            int spawnMax = 0, LogicRole logicRole = LogicRole.None,
            int waterIntakeRadius = 0, int interval = 0, int range = 1,
            byte ports = 0, byte defaultRot = 0, byte toolTier = 0, int threshold = 3)
        {
            Id = id;
            Category = category;
            Process = process;
            KnowledgeReq = knowledgeReq;
            FarmActions = farmActions;
            FarmRadius = farmRadius;
            SpawnRaceRef = spawnRaceRef;
            SpawnIntervalTicks = spawnIntervalTicks;
            SpawnMax = spawnMax;
            LogicRole = logicRole;
            WaterIntakeRadius = waterIntakeRadius;
            Interval = interval;
            Range = range;
            Ports = ports;
            DefaultRot = defaultRot;
            ToolTier = toolTier;
            Threshold = threshold;
        }
    }

    /// <summary>任务链类别(05 quests.chain,v0.3:主线纯引导无强制)。</summary>
    public enum QuestChain : byte
    {
        /// <summary>主线(引导性教学链;唯一例外 = 最终 Boss 需接主线)。</summary>
        Main = 0,
        /// <summary>手写支线。</summary>
        Side = 1,
        /// <summary>动态模板(公告板/委托,模板 + 参数随机生成)。</summary>
        Dynamic = 2,
    }

    /// <summary>任务目标类型(05 quests.stages.objectives.type)。</summary>
    public enum QuestObjectiveType : byte
    {
        /// <summary>击杀(kill)。</summary>
        Kill = 0,
        /// <summary>收集(collect)。</summary>
        Collect = 1,
        /// <summary>对话(talk)。</summary>
        Talk = 2,
        /// <summary>建造(build)。</summary>
        Build = 3,
        /// <summary>到达(reach)。</summary>
        Reach = 4,
        /// <summary>采集(gather,v0.3)。</summary>
        Gather = 5,
    }

    /// <summary>任务目标(05 quests.stages.objectives)。</summary>
    public readonly struct QuestObjectiveSpec
    {
        /// <summary>目标类型。</summary>
        public readonly QuestObjectiveType Type;
        /// <summary>目标引用(物品/种族/NPC 句柄,按类型语义)。</summary>
        public readonly ushort TargetRef;
        /// <summary>目标数量。</summary>
        public readonly int Count;

        public QuestObjectiveSpec(QuestObjectiveType type, ushort targetRef, int count)
        {
            Type = type;
            TargetRef = targetRef;
            Count = count;
        }
    }

    /// <summary>任务阶段奖励(05 quests.stages.reward;主线 Boss 天赋发放点)。</summary>
    public readonly struct QuestRewardSpec
    {
        /// <summary>物品奖励(行序)。</summary>
        public readonly ushort[] Items;
        /// <summary>经验奖励。</summary>
        public readonly int Exp;
        /// <summary>被动奖励(天赋承载,Boss 天赋途径)。</summary>
        public readonly uint PassiveId;

        public QuestRewardSpec(ushort[] items, int exp, uint passiveId)
        {
            Items = items;
            Exp = exp;
            PassiveId = passiveId;
        }
    }

    /// <summary>任务阶段(05 quests.stages)。</summary>
    public readonly struct QuestStageSpec
    {
        /// <summary>目标列表(全部达成 → 阶段完成)。</summary>
        public readonly QuestObjectiveSpec[] Objectives;
        /// <summary>阶段奖励。</summary>
        public readonly QuestRewardSpec Reward;

        public QuestStageSpec(QuestObjectiveSpec[] objectives, QuestRewardSpec reward)
        {
            Objectives = objectives;
            Reward = reward;
        }
    }

    /// <summary>动态任务模板参数(05 quests.dynamic_params;公告板每游戏日抽参数刷新)。</summary>
    public readonly struct QuestDynamicParams
    {
        /// <summary>可选目标池(物品/种族句柄)。</summary>
        public readonly ushort[] TargetPool;
        /// <summary>数量区间 [min, max]。</summary>
        public readonly int CountMin;
        /// <summary>数量区间上限(含)。</summary>
        public readonly int CountMax;
        /// <summary>奖励物品池。</summary>
        public readonly ushort[] RewardPool;

        public QuestDynamicParams(ushort[] targetPool, int countMin, int countMax, ushort[] rewardPool)
        {
            TargetPool = targetPool;
            CountMin = countMin;
            CountMax = countMax;
            RewardPool = rewardPool;
        }
    }

    /// <summary>任务 DTO(05 §5.2 quests)。</summary>
    public readonly struct QuestDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>链类别。</summary>
        public readonly QuestChain Chain;
        /// <summary>前置任务句柄(全部完成才可接取;主线仅作指引)。</summary>
        public readonly ushort[] Prerequisites;
        /// <summary>阶段(行序 = 阶段序)。</summary>
        public readonly QuestStageSpec[] Stages;
        /// <summary>动态模板参数(仅 dynamic)。</summary>
        public readonly QuestDynamicParams Dynamic;
        /// <summary>发布者 NPC 角色(farmer/merchant/guard;主支线用于与对话表一致性校验)。</summary>
        public readonly string NpcRef;

        public QuestDto(ushort id, QuestChain chain, QuestStageSpec[] stages, QuestDynamicParams dynamic,
            ushort[]? prerequisites = null, string npcRef = "")
        {
            Id = id;
            Chain = chain;
            Stages = stages;
            Dynamic = dynamic;
            Prerequisites = prerequisites ?? Array.Empty<ushort>();
            NpcRef = npcRef;
        }
    }

    /// <summary>变异触发类别(05 mutations.trigger_category,内容设计 4.6 四途径)。</summary>
    public enum MutationCategory : byte
    {
        /// <summary>随机事件触发。</summary>
        Random = 0,
        /// <summary>环境诱发(群系/污染)。</summary>
        Env = 1,
        /// <summary>药物诱发。</summary>
        Drug = 2,
        /// <summary>繁殖遗传。</summary>
        Heredity = 3,
    }

    /// <summary>变异 DTO(05 §5.2 mutations)。</summary>
    public readonly struct MutationDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>内容 ID(如 mutation:thick_hide;表现层按 ID 查本地化/日志)。</summary>
        public readonly string StringId;
        /// <summary>显示名(取自 data/mutations 的 name;缺省回退 StringId)。</summary>
        public readonly string Name;
        /// <summary>触发类别。</summary>
        public readonly MutationCategory Category;
        /// <summary>抽取权重。</summary>
        public readonly int Weight;
        /// <summary>遗传继承概率:所有 trigger_category 均参与,>0 即掷。</summary>
        public readonly Fp32 HeredityProb;
        /// <summary>属性效应。</summary>
        public readonly StatModifier[] StatEffects;
        /// <summary>变异承载的被动句柄(可空)。</summary>
        public readonly uint[] Passives;
        /// <summary>治疗道具句柄(0 = 不可治)。</summary>
        public readonly ushort CureItemId;
        /// <summary>方向标签(0xFF = 中立)。</summary>
        public readonly byte Direction;
        /// <summary>
        /// 条件效果阈值(B5-c):生命百分比低于该值(0-100)时 stat_effects 才生效;
        /// 0 = 无条件(永久生效)。
        /// </summary>
        public readonly int HpBelowPercent;
        /// <summary>
        /// 变异附加平 A 射程(B5-e,整数格):叠加在基础/武器射程之上;0 = 无加成。
        /// </summary>
        public readonly int ReachBonus;

        public MutationDto(ushort id, string stringId, string name, MutationCategory category, int weight,
            Fp32 heredityProb, StatModifier[] statEffects, uint[] passives, ushort cureItemId, byte direction,
            int hpBelowPercent, int reachBonus)
        {
            Id = id;
            StringId = stringId;
            Name = name;
            Category = category;
            Weight = weight;
            HeredityProb = heredityProb;
            StatEffects = statEffects;
            Passives = passives;
            CureItemId = cureItemId;
            Direction = direction;
            HpBelowPercent = hpBelowPercent;
            ReachBonus = reachBonus;
        }
    }

    /// <summary>物价供需曲线参数(05 economy,PricingModel 输入)。</summary>
    public readonly struct EconomyParams
    {
        /// <summary>基准价。</summary>
        public readonly Fp32 Base;
        /// <summary>弹性系数。</summary>
        public readonly Fp32 K;
        /// <summary>最低倍率。</summary>
        public readonly Fp32 Min;
        /// <summary>最高倍率。</summary>
        public readonly Fp32 Max;

        public EconomyParams(Fp32 priceBase, Fp32 k, Fp32 min, Fp32 max)
        {
            Base = priceBase;
            K = k;
            Min = min;
            Max = max;
        }
    }

    /// <summary>配方输入条目(05 recipes.inputs)。</summary>
    public readonly struct RecipeInputSpec
    {
        /// <summary>材料物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Count;

        public RecipeInputSpec(ushort itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>配方输出(05 recipes.output)。</summary>
    public readonly struct RecipeOutputSpec
    {
        /// <summary>产物物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Count;

        public RecipeOutputSpec(ushort itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>
    /// 配方 DTO(05 §5.2 recipes):合成/锻造的统一定义,知识解锁后可用(KnowledgeGate)。
    /// </summary>
    public readonly struct RecipeDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>材料(行序 = 校验/消耗序)。</summary>
        public readonly RecipeInputSpec[] Inputs;
        /// <summary>产物。</summary>
        public readonly RecipeOutputSpec Output;
        /// <summary>工作站物品句柄(0 = 不需要携带工作站物品)。</summary>
        public readonly ushort StationItemId;
        /// <summary>工作站方块句柄(0 = 不需要邻近方块;M8 工作台)。</summary>
        public readonly ushort StationBlockId;
        /// <summary>知识解锁句柄(0 = 无门槛)。</summary>
        public readonly ushort KnowledgeReq;
        /// <summary>制作时长(tick)。</summary>
        public readonly int TimeTicks;
        /// <summary>方向标签(0xFF = 中立)。</summary>
        public readonly byte Direction;

        public RecipeDto(ushort id, RecipeInputSpec[] inputs, RecipeOutputSpec output,
            ushort stationItemId, ushort knowledgeReq, int timeTicks, byte direction,
            ushort stationBlockId = 0)
        {
            Id = id;
            Inputs = inputs;
            Output = output;
            StationItemId = stationItemId;
            StationBlockId = stationBlockId;
            KnowledgeReq = knowledgeReq;
            TimeTicks = timeTicks;
            Direction = direction;
        }
    }
}
