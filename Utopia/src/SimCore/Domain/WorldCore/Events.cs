using SimCore.Components;
using SimCore.Infra;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// WorldCore 事件载荷定义(04 §4.1)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>方块 ID(M0 子集:草/石两种方块,04 §4.1)。</summary>
    public static class BlockIds
    {
        /// <summary>空气(空块,占位)。</summary>
        public const ushort Air = 0;
        /// <summary>草方块(可行走)。</summary>
        public const ushort Grass = 1;
        /// <summary>石头(阻挡移动,地形障碍)。</summary>
        public const ushort Stone = 2;
        /// <summary>玩家铺设木地板(可通行;M0 表现层使用,M1 起由可放置物品消耗生成)。</summary>
        public const ushort WoodFloor = 5;
        /// <summary>篝火(可通行;附近提供保暖,M1 生存温度)。</summary>
        public const ushort Campfire = 6;
        /// <summary>玩家铺设石砖(阻挡移动;与自然石头区分,可拆除返还)。</summary>
        public const ushort PlacedStone = 7;
        /// <summary>倒木采集物散布地形(M1;可采集木材)。</summary>
        public const ushort FallenLog = 8;
        /// <summary>耕地(M4;可放置,种植保湿/增产;82 为采集物地形之后的首个空闲 ID)。</summary>
        public const ushort Farmland = 82;
        /// <summary>水域(河/湖/海;自然生成,不可通行;83 = 耕地之后首个空闲 ID)。</summary>
        public const ushort Water = 83;
        /// <summary>沙滩(水域周围过渡;自然生成,可通行;84)。</summary>
        public const ushort Sand = 84;
        /// <summary>火把(可通行;夜间发光;85 = 沙滩之后首个空闲 ID)。</summary>
        public const ushort Torch = 85;
        /// <summary>床(可通行;夜晚睡到天亮;86)。</summary>
        public const ushort Bed = 86;
        /// <summary>木栅栏(阻挡移动;可拆除;87)。</summary>
        public const ushort Fence = 87;
        /// <summary>工作台(阻挡移动;靠近才能合成进阶配方;88,追加不重排)。</summary>
        public const ushort Workbench = 88;
        /// <summary>村庄任务板(阻挡移动;靠近打开每日委托;89,追加不重排)。</summary>
        public const ushort QuestBoard = 89;
        /// <summary>木桥(P4;可铺在水面且可通行;90,追加不重排)。</summary>
        public const ushort BridgeWood = 90;
        /// <summary>石桥(P4;可铺在水面且可通行;91)。</summary>
        public const ushort BridgeStone = 91;
        /// <summary>稻草人(种田 v2;可通行;乌鸦保护半径 9;92,追加不重排)。</summary>
        public const ushort Scarecrow = 92;
        /// <summary>加载标记(B1;可通行;放置后所在区块常加载;93,追加不重排)。</summary>
        public const ushort LoadMark = 93;
        /// <summary>工作区标记(B2a;可通行;放置后创建队友工作区;94,追加不重排)。</summary>
        public const ushort WorkArea = 94;
        /// <summary>仓廪(S1;阻挡移动;固定 12 槽容器,拆除时内容物落地;95,追加不重排)。</summary>
        public const ushort Storage = 95;
        /// <summary>枢门关闭态(B3c;阻挡移动;受机器信号驱动开启;96,追加不重排)。</summary>
        public const ushort Door = 96;
        /// <summary>枢门开启态(B3c;可通行;信号撤销后恢复关闭;97,追加不重排)。</summary>
        public const ushort DoorOpen = 97;
        /// <summary>栅栏门关闭态(B4b;阻挡移动;信号驱动开启;98,追加不重排)。</summary>
        public const ushort FenceGate = 98;
        /// <summary>栅栏门开启态(B4b;可通行;信号撤销后恢复关闭;99,追加不重排)。</summary>
        public const ushort FenceGateOpen = 99;
        /// <summary>吊桥收起态(B4b;架在水面、阻挡移动;信号驱动放下;100,追加不重排)。</summary>
        public const ushort DrawbridgeUp = 100;
        /// <summary>吊桥放下态(B4b;架在水面、可通行;信号撤销后收起;101,追加不重排)。</summary>
        public const ushort DrawbridgeDown = 101;
        /// <summary>泉水采集物散布地形(M1;可采集饮用水)。</summary>
        public const ushort Spring = 9;
    }

    /// <summary>0x110 BlockChangeRequest 载荷(04 §4.1)。</summary>
    public readonly struct BlockChangePayload
    {
        /// <summary>目标格。</summary>
        public readonly Cell Cell;
        /// <summary>方块 ID(<see cref="BlockIds"/>)。</summary>
        public readonly ushort BlockId;
        /// <summary>动作(0 放置 / 1 移除,<see cref="BlockActions"/>)。</summary>
        public readonly byte Action;
        /// <summary>执行者。</summary>
        public readonly EntityId Actor;

        public BlockChangePayload(Cell cell, ushort blockId, byte action, EntityId actor)
        {
            Cell = cell;
            BlockId = blockId;
            Action = action;
            Actor = actor;
        }
    }

    /// <summary>0x110 动作常量。</summary>
    public static class BlockActions
    {
        public const byte Place = 0;
        public const byte Remove = 1;

        /// <summary>
        /// 系统清格(B4-a,仅 actor=0):把格写为 Air 覆盖。
        /// 方块活塞把方块移走后用它留下「空」格(普通 Remove 会回落到自然地形)。
        /// </summary>
        public const byte ClearToAir = 2;
    }

    /// <summary>0x119 BlockChanged 载荷(04 §4.1)。</summary>
    public readonly struct BlockDiffPayload
    {
        /// <summary>变更格。</summary>
        public readonly Cell Cell;
        /// <summary>旧方块 ID。</summary>
        public readonly ushort OldId;
        /// <summary>新方块 ID。</summary>
        public readonly ushort NewId;
        /// <summary>执行者。</summary>
        public readonly EntityId Actor;

        public BlockDiffPayload(Cell cell, ushort oldId, ushort newId, EntityId actor)
        {
            Cell = cell;
            OldId = oldId;
            NewId = newId;
            Actor = actor;
        }
    }

    /// <summary>0x118 TerrainChanged 载荷(04 §4.1):每个受影响区块一条。</summary>
    public readonly struct ChunkDiffPayload
    {
        /// <summary>受影响区块。</summary>
        public readonly ChunkPos Chunk;
        /// <summary>变更格列表(按提交序)。</summary>
        public readonly Buf32<Cell> Cells;
        /// <summary>变更格数。</summary>
        public readonly byte Count;

        public ChunkDiffPayload(ChunkPos chunk, Buf32<Cell> cells, byte count)
        {
            Chunk = chunk;
            Cells = cells;
            Count = count;
        }
    }

    /// <summary>0x11A TimeOfDayChanged 载荷(04 §4.1)。</summary>
    public readonly struct DayPhasePayload
    {
        /// <summary>第几天(0 起)。</summary>
        public readonly int Day;
        /// <summary>当日内 tick。</summary>
        public readonly int TickOfDay;

        public DayPhasePayload(int day, int tickOfDay)
        {
            Day = day;
            TickOfDay = tickOfDay;
        }
    }

    /// <summary>0x11B SeasonChanged 载荷(M1)。</summary>
    public readonly struct SeasonInfoPayload
    {
        /// <summary>季节首日(0 起)。</summary>
        public readonly int Day;

        public SeasonInfoPayload(int day) => Day = day;
    }

    /// <summary>0x11C WeatherChanged 载荷(M1)。</summary>
    public readonly struct WeatherSamplePayload
    {
        /// <summary>天气态(<see cref="WeatherKind"/>)。</summary>
        public readonly byte Kind;
        /// <summary>气温(℃)。</summary>
        public readonly Fp32 Temperature;
        /// <summary>湿度(0..1)。</summary>
        public readonly Fp32 Humidity;
        /// <summary>下次转移 tick。</summary>
        public readonly ulong NextChangeTick;

        public WeatherSamplePayload(byte kind, Fp32 temperature, Fp32 humidity, ulong nextChangeTick)
        {
            Kind = kind;
            Temperature = temperature;
            Humidity = humidity;
            NextChangeTick = nextChangeTick;
        }
    }

    /// <summary>气候采样(04 §4.1 SampleClimate):温度带(高字节)+ 湿度档(低字节),03 §3.14 编码。</summary>
    public readonly struct ClimateSample
    {
        /// <summary>温度带(0 寒 / 1 温 / 2 热)。</summary>
        public readonly byte TempBand;
        /// <summary>湿度档(0 干 / 1 中 / 2 湿)。</summary>
        public readonly byte HumBand;
        /// <summary>群系句柄(0 = 无;M4 起来自 biomes 内容表)。</summary>
        public readonly ushort BiomeRef;

        public ClimateSample(byte tempBand, byte humBand, ushort biomeRef)
        {
            TempBand = tempBand;
            HumBand = humBand;
            BiomeRef = biomeRef;
        }

        /// <summary>编码为 Calendar 气候参数(高字节温度带、低字节湿度档)。</summary>
        public int Encoded => (TempBand << 4) | HumBand;
    }

    /// <summary>刷怪规则采样(M0 恒为"不可刷怪"占位;04 §4.1 SampleSpawnRule)。</summary>
    public readonly struct SpawnRuleSample
    {
        /// <summary>该格亮度等级(0-15,M0 恒 15)。</summary>
        public readonly byte Light;
        /// <summary>该格方块 ID。</summary>
        public readonly ushort BlockId;
        /// <summary>是否允许自然刷怪(M0 恒 false)。</summary>
        public readonly bool CanSpawn;

        public SpawnRuleSample(byte light, ushort blockId, bool canSpawn)
        {
            Light = light;
            BlockId = blockId;
            CanSpawn = canSpawn;
        }
    }
}
