using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using DomainAi = SimCore.Domain.AICore;
using DomainAuto = SimCore.Domain.AutoCore;
using DomainBreed = SimCore.Domain.BreedCore;
using DomainCombat = SimCore.Domain.CombatCore;
using DomainEconomy = SimCore.Domain.EconomyCore;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainGather = SimCore.Domain.GatheringCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using DomainQuest = SimCore.Domain.QuestCore;
using DomainAchievements = SimCore.Domain.AchievementCore;
using DomainAppearance = SimCore.Domain.AppearanceCore;
using DomainSurvival = SimCore.Domain.SurvivalCore;
using DomainWorld = SimCore.Domain.WorldCore;
using SimCore.Save;

namespace SimCore.World
{
    /// <summary>
    /// C2 状态快照(01 §1.6):模拟层 → 表现层的紧凑 SoA 数组。
    /// M0 简化:每 tick 全量重建(脏列表增量与双缓冲插值随 SimViewBridge 在 Game.dll 落地)。
    /// 数组行序 = archetype id 升序 → 存储行序(确定性)。
    /// </summary>
    public sealed class SimSnapshot
    {
        /// <summary>实体 ID(PackedInt32 直通)。</summary>
        public int[] Ids = Array.Empty<int>();

        /// <summary>格坐标 x,y 交替(PackedInt32)。</summary>
        public int[] Pos = Array.Empty<int>();

        /// <summary>hp、mp 的 Fp32 raw 交替(PackedInt32)。</summary>
        public int[] HpMp = Array.Empty<int>();

        /// <summary>属性块哈希(视图失效判定)。</summary>
        public int[] StatHash = Array.Empty<int>();

        /// <summary>状态位(0 = 无;位 0 = 死亡标记,位 1-3 = 朝向)。</summary>
        public int[] Flags = Array.Empty<int>();

        /// <summary>动画状态机 hash(M0 恒 0)。</summary>
        public int[] Anim = Array.Empty<int>();

        /// <summary>本快照实体数。</summary>
        public int Count { get; private set; }

        internal void SetCount(int count) => Count = count;
    }

    /// <summary>
    /// SimEngine:组合根 + 主循环(01 §1.10 / 02 §2.8)。
    ///
    /// <para><b>装配顺序</b>(01 §1.10):ContentDB 加载校验(失败拒绝启动)→ TickArena/EventBus →
    /// 世界随机流 → 按固定顺序装配 13 个域模块(注入机制模块与读接口)→ 请求处理器与事实订阅
    /// 注册(定向请求静态绑定所有者,01 §1.7)。</para>
    ///
    /// <para><b>主循环</b>(02 §2.8 固定系统顺序,v0.3 含 Gathering):
    /// <code>
    /// Arena.Reset → 消费 C1 命令 → World(1)→ Survival(2)→ Gathering(3)→ AI(4)→ Combat(5)
    /// → Farm(6)→ Breed(7)→ Auto(8)→ Economy(9)→ Morality(10)→ Quest(11)
    /// → TriggerDispatcher.PeriodicScan(T-06) → TickEnd(0x001)广播 → C2 快照产出
    /// </code>
    /// 顺序即 ABI:新系统只能追加到所在域的固定位置(02 §2.8)。</para>
    ///
    /// <para><b>错误处理</b>(01 §1.11):数据表错误 = 拒绝启动(列出全部错误);内部不变量破坏 =
    /// SimException 冒泡(崩溃转储);非法命令 = 域模块校验丢弃。</para>
    /// </summary>
    public sealed partial class SimEngine : ISaveSource
    {
        // ==================== 装配组件(13 域模块 + 机制) ====================

        private readonly World _world;
        private readonly EventBus _bus;
        private readonly TickArena _arena;
        private readonly ContentDB _content;
        private readonly EffectRegistry _registry;
        private readonly TriggerDispatcher _dispatcher;
        private readonly DomainWorld.WorldCore _worldCore;
        private readonly DomainEntity.EntityCore _entityCore;
        private readonly DomainCombat.CombatCore _combatCore;
        private readonly DomainItem.ItemCore _itemCore;
        private readonly DomainSurvival.SurvivalCore _survivalCore;
        private readonly DomainGather.GatheringCore _gatheringCore;
        private readonly DomainFarm.FarmCore _farmCore;
        private readonly DomainBreed.BreedCore _breedCore;
        private readonly DomainEconomy.EconomyCore _economyCore;
        private readonly DomainMorality.MoralityCore _moralityCore;
        private readonly DomainAi.AICore _aiCore;
        private readonly DomainAuto.AutoCore _autoCore;
        private readonly DomainQuest.QuestCore _questCore;
        private readonly DomainAchievements.AchievementCore _achievementCore;
        private readonly DomainAppearance.AppearanceCore _appearanceCore;
        private readonly RequestSink _sink;
        private readonly ulong _worldSeed;

        /// <summary>世界种子(表现层/桥做确定性派生随机用)。</summary>
        public ulong WorldSeed => _worldSeed;

        /// <summary>存档系统(06 §6.9;唯一接触 IO 的模块,后端可替换)。</summary>
        private SaveSystem _saveSystem = null!;

        /// <summary>被动周期扫描随机流(worldSeed.Fork(Passive),03 §3.8)。</summary>
        private RngStream _passiveRng;

        /// <summary>复活点(默认出生点；睡觉绑定床后更新；随存档保存)。</summary>
        private Cell _respawnCell;

        private readonly List<SimCommand> _commands = new List<SimCommand>(64);
        private ulong _tick;

        // ---- 自动存档(M1:每游戏日;06 §6.5 触发条件) ----
        private int _autoSaveSlot;
        private int _autoSaveInterval;
        private ulong _lastAutoSaveTick;    // 最近一次成功自动存档
        private ulong _lastAutoSaveAttempt; // 最近一次尝试(成功/失败/跳过)

        /// <summary>当前 tick。</summary>
        public ulong TickCount => _tick;

        /// <summary>世界存储(测试/桥接访问)。</summary>
        public World World => _world;

        /// <summary>事件总线(测试/桥接访问)。</summary>
        public EventBus Bus => _bus;

        /// <summary>内容库(测试/桥接访问)。</summary>
        public ContentDB Content => _content;

        /// <summary>世界域模块(测试/桥接访问:GetBlock/SampleClimate)。</summary>
        public DomainWorld.WorldCore WorldCore => _worldCore;

        /// <summary>世界内容开关(城镇建筑/NPC/Boss;测试默认关,SimHost 开档前打开)。</summary>
        public bool WorldContentEnabled
        {
            get => _worldCore.WorldContentEnabled;
            set => _worldCore.WorldContentEnabled = value;
        }

        /// <summary>成就开关(默认关;SimHost 开档前打开,单元测试世界不变)。</summary>
        public bool AchievementsEnabled
        {
            get => _achievementCore.Enabled;
            set => _achievementCore.Enabled = value;
        }

        /// <summary>实体域(测试/桥接查询用)。</summary>
        public DomainEntity.EntityCore EntityCore => _entityCore;

        /// <summary>实体只读查询接口(表现层 C2:HUD 最大血量/种族;只读无副作用)。</summary>
        public DomainEntity.IEntityQuery Entities => _entityCore;

        /// <summary>物品只读查询接口(表现层 C2:背包/装备/知识;写操作仍只走命令与请求)。</summary>
        public DomainItem.IItemQuery Items => _itemCore;

        /// <summary>
        /// 物品域具体实现(仓廪容器交互/测试用;域间协作仍只走 <see cref="Items"/> 只读视图,
        /// 写操作保持 0x160 唯一入口)。S1 起提供。
        /// </summary>
        public DomainItem.ItemCore ItemCore => _itemCore;

        /// <summary>战斗域(测试/宿主:读条查询等)。</summary>
        public DomainCombat.CombatCore Combat => _combatCore;

        /// <summary>野生 AI 实体数(自然刷怪配额/HUD 用)。</summary>
        public int WildMonsterCount => _entityCore.WildMonsterCount;

        /// <summary>自然刷怪开关(宿主开启;单元测试默认关闭)。</summary>
        public void SetNaturalSpawnsEnabled(bool enabled) => _entityCore.SetNaturalSpawnsEnabled(enabled);

        /// <summary>生存只读查询(M1:需求/体感温度/疾病;表现层 HUD)。</summary>
        public DomainSurvival.ISurvivalQuery Survival => _survivalCore;

        /// <summary>生存域(测试/宿主:疾病注入、低温暴露等系统动作)。</summary>
        public DomainSurvival.SurvivalCore SurvivalCore => _survivalCore;

        /// <summary>采集/建造内容查询(表现层交互提示)。</summary>
        public DomainGather.IGatherQuery Gather => _gatheringCore;

        /// <summary>农业地块只读查询(M2:表现层作物渲染/交互提示)。</summary>
        public DomainFarm.IFarmQuery FarmPlots => _farmCore;

        /// <summary>繁殖/蛋只读查询(M2:表现层蛋标记)。</summary>
        public DomainBreed.IBreedQuery Breeds => _breedCore;

        /// <summary>经济域(M2:商店查询/交易;写操作仍只走命令与请求)。</summary>
        public DomainEconomy.EconomyCore Economy => _economyCore;

        /// <summary>道德只读查询(M2:HUD/NPC 后果)。</summary>
        public DomainMorality.IMoralityQuery Morality => _moralityCore;

        /// <summary>任务域(M2:任务板/实例只读视图;写操作走请求)。</summary>
        public DomainQuest.QuestCore Quests => _questCore;

        /// <summary>成就域(M5;3 条主线/生活/探索)。</summary>
        public DomainAchievements.AchievementCore Achievements => _achievementCore;

        /// <summary>外观域(B6-a;预设编号 + 版本号,不参与 tick)。</summary>
        public DomainAppearance.AppearanceCore Appearance => _appearanceCore;

        /// <summary>自动化域(M3:机器/网络只读视图;写操作走请求)。</summary>
        public DomainAuto.AutoCore Auto => _autoCore;

        /// <summary>AI 只读查询(M3:宠物任务/小队)。</summary>
        public DomainAi.IAIQuery AI => _aiCore;

        /// <summary>存活 NPC 数(M2;role != 0)。</summary>
        public int NpcCount
        {
            get
            {
                int count = _world.Count<CompNpc, CompStats>();
                if (count == 0) return 0;
                EntityId[] ids = new EntityId[count];
                int n = _world.QueryInto<CompNpc, CompStats>(ids);
                int alive = 0;
                for (int i = 0; i < n; i++)
                    if (_world.Get<CompNpc>(ids[i]).Role != NpcRoles.None) alive++;
                return alive;
            }
        }

        /// <summary>C2 快照(每 tick 末更新)。</summary>
        public SimSnapshot Snapshot { get; } = new SimSnapshot();

        /// <summary>玩家实体。</summary>
        public EntityId Player { get; private set; }

        /// <summary>M0 测试怪物实体(0 = 未生成)。</summary>
        public EntityId Monster { get; private set; }

        /// <summary>载荷暂存区(测试/桥接访问)。</summary>
        public TickArena Arena => _arena;

        // ==================== 装配 ====================

        /// <summary>
        /// 组合根(01 §1.10):加载数据表 + 装配全部 13 个域模块。数据表校验失败抛
        /// <see cref="SimException"/>(列出全部错误)——启动报错退出,绝不带错运行。
        /// </summary>
        public static SimEngine Create(string dataDir, ulong worldSeed, string? saveRoot = null,
            ISaveBackend? saveBackend = null)
        {
            // 1. ContentDB:加载 → 引用完整性校验 → 失败 = 报错退出(架构 6.5)
            ContentDB content = LoadValidatedContent(dataDir);
            // 1b. 外观预设表(纯表现层):SimCore 只用条目数做轮换边界,坏表同样拒绝启动。
            AppearancePresetTable appearancePresets = AppearancePresetTable.Load(dataDir);

            // 2. 基础设施
            var world = new World();
            var bus = new EventBus();
            var arena = new TickArena();

            // 3. 机制模块
            var registry = new EffectRegistry(content);
            var dispatcher = new TriggerDispatcher(registry, content);
            var sink = new RequestSink(arena, bus);

            // 4. archetype 注册(装配期,02 §2.7)
            EngineArchetypes arches = CreateArchetypes(world);
            ArchetypeId charArchetype = arches.Character;
            ArchetypeId projectileArchetype = arches.Projectile;
            ArchetypeId eggArchetype = arches.Egg;
            ArchetypeId groundItemArchetype = arches.GroundItem;

            // 5. 域模块(固定装配顺序,01 §1.10)
            var worldCore = new DomainWorld.WorldCore(world, bus, arena, content, worldSeed);
            var entityCore = new DomainEntity.EntityCore(world, bus, arena, content, dispatcher, worldCore, worldCore,
                charArchetype, worldSeed, registry, sink);
            var combatCore = new DomainCombat.CombatCore(world, bus, arena, content, entityCore, registry, projectileArchetype, worldSeed);
            combatCore.SetSink(sink);
            var itemCore = new DomainItem.ItemCore(world, bus, arena, content, entityCore, worldCore,
                worldCore); // 最后一项: S2 投放点只读查询(IWorkAreaQuery)
            itemCore.SetGroundItemArchetype(groundItemArchetype);
            combatCore.SetItemQuery(itemCore);
            worldCore.SetItemQuery(itemCore);
            var survivalCore = new DomainSurvival.SurvivalCore(world, bus, arena, content, worldCore, entityCore, itemCore,
                registry, sink, worldSeed);
            var gatheringCore = new DomainGather.GatheringCore(world, bus, arena, content, worldCore, entityCore, itemCore);
            var farmCore = new DomainFarm.FarmCore(world, bus, arena, content, worldCore, entityCore, itemCore, worldSeed);
            var breedCore = new DomainBreed.BreedCore(world, bus, arena, content, entityCore, itemCore, worldSeed,
                eggArchetype);
            var economyCore = new DomainEconomy.EconomyCore(world, bus, arena, content, entityCore, itemCore, worldSeed);
            var moralityCore = new DomainMorality.MoralityCore(world, bus, arena, content, entityCore);
            economyCore.SetMoralityQuery(moralityCore);
            var aiCore = new DomainAi.AICore(world, bus, arena, content, entityCore, worldCore, worldCore,
                combatCore, farmCore, itemCore, moralityCore);
            aiCore.ConfigureExplicitTask(DomainAi.ExplicitTaskRules.FromContent(content.AiSchedule));
            var autoCore = new DomainAuto.AutoCore(world, bus, arena, content, entityCore, itemCore, worldCore, farmCore);
            autoCore.SetBreedQuery(breedCore);
            var questCore = new DomainQuest.QuestCore(world, bus, arena, content, entityCore, worldSeed);
            questCore.SetMoralityQuery(moralityCore);
            var achievementCore = new DomainAchievements.AchievementCore(world, bus, arena, content, worldCore,
                entityCore);
            achievementCore.Subscribe(bus);
            var appearanceCore = new DomainAppearance.AppearanceCore(appearancePresets.Count);

            var engine = new SimEngine(world, bus, arena, content, registry, dispatcher,
                worldCore, entityCore, combatCore, itemCore, survivalCore, gatheringCore,
                farmCore, breedCore, economyCore, moralityCore, aiCore, autoCore, questCore,
                achievementCore, appearanceCore, sink, worldSeed);

            // 6a. 存档系统:后端(宿主可换 SQLite)+ 备份轮转 + 域模块存档源(固定注册序,06 §6.9)
            engine.InitializeSaveSystem(dataDir, saveRoot, saveBackend);

            // 6. 请求处理器注册(定向请求静态绑定所有者,01 §1.7)
            engine.SubscribeRequestHandlers();

            // 7. 事实订阅(跨域协作,04 §4.x 各域订阅表)
            engine.SubscribeFactHandlers();

            // 8. 触发点订阅:TriggerDispatcher 订阅全部触发点映射的事实事件(01 §1.7 映射表)。
            engine.SubscribeTriggerHandlers();

            return engine;
        }

        private SimEngine(World world, EventBus bus, TickArena arena, ContentDB content,
            EffectRegistry registry, TriggerDispatcher dispatcher,
            DomainWorld.WorldCore worldCore, DomainEntity.EntityCore entityCore, DomainCombat.CombatCore combatCore,
            DomainItem.ItemCore itemCore, DomainSurvival.SurvivalCore survivalCore, DomainGather.GatheringCore gatheringCore,
            DomainFarm.FarmCore farmCore, DomainBreed.BreedCore breedCore, DomainEconomy.EconomyCore economyCore,
            DomainMorality.MoralityCore moralityCore, DomainAi.AICore aiCore, DomainAuto.AutoCore autoCore,
            DomainQuest.QuestCore questCore, DomainAchievements.AchievementCore achievementCore,
            DomainAppearance.AppearanceCore appearanceCore, RequestSink sink, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            // 未开档/未读档前的运行期默认值跟随内容表的 default,不再硬编码困难档。
            _difficultyDto = content.DefaultDifficulty;
            _difficulty = DifficultyRules.From(in _difficultyDto);
            DifficultyId = _difficultyDto.Id;
            _registry = registry;
            _dispatcher = dispatcher;
            _worldCore = worldCore;
            _entityCore = entityCore;
            _combatCore = combatCore;
            _itemCore = itemCore;
            _survivalCore = survivalCore;
            _gatheringCore = gatheringCore;
            _farmCore = farmCore;
            _breedCore = breedCore;
            _economyCore = economyCore;
            _moralityCore = moralityCore;
            _aiCore = aiCore;
            _autoCore = autoCore;
            _questCore = questCore;
            _achievementCore = achievementCore;
            _appearanceCore = appearanceCore;
            _sink = sink;
            _worldSeed = worldSeed;
            _passiveRng = RngStream.Create(worldSeed).Fork(RngSalts.Passive);
        }

        // ==================== 开档 ====================

        /// <summary>
        /// 开档初始化:玩家 + 测试怪物 + 默认城镇 + 初始物资。经 0x104/0x160 统一生成口。
        /// 调用前须保证 tick 上下文中 arena 可用(本方法内部 Reset,独立于主循环)。
        /// <paramref name="playerRace"/>/<paramref name="playerClass"/> 为 0 时使用默认
        /// human + warrior;非 0 时必须存在于内容表(可选性由表现层/桥按 player_selectable 把关)。
        /// </summary>
        public void StartNewGame(Cell playerSpawn, Cell monsterSpawn,
            ushort playerRace = 0, ushort playerClass = 0, ushort playerSprite = 0, ushort difficulty = 0)
        {
            if (_world.AliveCount > 0)
            {
                ResetForLoad();
                _tick = 0;
                _lastAutoSaveTick = 0;
                _lastAutoSaveAttempt = 0;
            }
            _scheduledTicks.Clear(); // 新档不带上一局遗留的调度刻
            _arena.Reset();
            ApplyDifficulty(difficulty);

            // M5:先定位 Boss 巢穴(纯函数;必须在区块生成前设置,石墙才会落在自然基底上)
            Cell bossLair = new Cell(int.MaxValue, int.MaxValue);
            if (WorldContentEnabled)
            {
                bossLair = LocateBossLair();
                if (bossLair.X != int.MaxValue) _worldCore.SetBossLair(bossLair);
            }

            // 出生区块立即加载(0x104 校验要求区块已加载;加载队列在 Tick 才处理)
            _worldCore.EnsureLoaded(playerSpawn);
            _worldCore.EnsureLoaded(monsterSpawn);

            // 出生格被地形阻挡(石头)时螺旋找可走格(固定序,确定性;0x104 拒绝在被挡格生成)
            playerSpawn = FindWalkableCell(playerSpawn);
            monsterSpawn = FindWalkableCell(monsterSpawn);
            _respawnCell = playerSpawn;

            // 玩家(默认 human + farmer;主菜单可传入选中的种族/职业)
            // 兜底用 race:human(非可选,10/10/10/10 基准)+ class:farmer(被动不改变属性,无头/测试口径稳定)
            ushort raceRef = _content.RaceIdOf("race:human");
            ushort classRef = _content.ClassIdOf("class:farmer");
            if (raceRef == 0 || classRef == 0)
                throw new SimException("开档失败:数据表缺 race:human / class:farmer");
            if (playerRace != 0)
            {
                if (!_content.TryGetRace(playerRace, out _))
                    throw new SimException($"开档失败:种族句柄 {playerRace} 不存在");
                raceRef = playerRace;
            }
            if (playerClass != 0)
            {
                if (!_content.TryGetClass(playerClass, out _))
                    throw new SimException($"开档失败:职业句柄 {playerClass} 不存在");
                classRef = playerClass;
            }
            var spec = new DomainEntity.SpawnSpecPayload(raceRef, classRef, playerSpawn, default, 0, playerSprite);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, default, Fp32.Zero, h));
            Player = _entityCore.LastSpawned;
            if (!Player.IsValid)
                throw new SimException("玩家生成失败,近日志:" + string.Join(" | ", SimLog.Recent(6)));
            FinishPlayerSetup(Player);

            // 测试怪物(种族 goblin,无职业):带掉落表 + 超时回收 + AI 大脑
            Monster = SpawnMonster(monsterSpawn);

            // M5:城镇 NPC(数据驱动布置) + 主线 Boss(遗迹巢穴)
            if (WorldContentEnabled)
            {
                SpawnTownContent();
                if (bossLair.X != int.MaxValue) SpawnBoss(bossLair);
            }

            // 默认城镇 + 初始物资(统一金币 ×100,经 0x160 唯一写入口)
            _economyCore.EnsureAllTowns();
            _questCore.EnsureBoard();
            ushort gold = _content.ItemIdOf("item:gold");
            if (gold != 0) GrantItem(Player, gold, 100);
        }

        /// <summary>设置复活点(表现层睡床时调用;默认出生点)。</summary>
        public void SetRespawnCell(Cell cell) => _respawnCell = cell;

        /// <summary>当前复活点(测试/表现层查询)。</summary>
        public Cell RespawnCell => _respawnCell;

        /// <summary>
        /// 玩家复活(表现层 Enter):玩家尸体保留在实体表中，这里恢复存活并移动到复活点。
        /// 背包已在死亡时由 ItemCore 落到死亡格，复活不返还。
        /// </summary>
        public bool RespawnPlayer()
        {
            if (_difficulty.Ironman)
            {
                SimLog.Warn("铁人档:玩家死亡不可复活");
                return false;
            }
            if (!Player.IsValid || !_world.Exists(Player) || _entityCore.IsAlive(Player)) return false;
            _worldCore.EnsureLoaded(_respawnCell);
            Cell cell = FindWalkableCell(_respawnCell);
            if (!_entityCore.RespawnPlayer(cell)) return false;
            _survivalCore.ResetNeedCarries();
            _worldCore.OnStopMove(Player);
            _combatCore.ResetForRespawn(Player);
            BuildSnapshot();
            return true;
        }

        /// <summary>移除所有城镇 NPC(用户要求出生点不再有四个静态 NPC;测试/数据驱动城镇可继续用 SpawnTownNpcs)。</summary>
        public int RemoveTownNpcs() => _entityCore.RemoveNpcEntities();

        /// <summary>
        /// 生成城镇 NPC(商人/农民×2/守卫;持久实体,随存档保存)。
        /// 由表现层开档后调用(测试可选择性调用,避免影响纯 M0/M1 回归)。
        /// </summary>
        public int SpawnTownNpcs(Cell center)
        {
            int spawned = 0;
            if (SpawnNpc(new Cell(center.X + 5, center.Y), NpcRoles.Merchant, 0).IsValid) spawned++;
            if (SpawnNpc(new Cell(center.X - 5, center.Y), NpcRoles.Farmer, 0).IsValid) spawned++;
            if (SpawnNpc(new Cell(center.X - 5, center.Y + 3), NpcRoles.Farmer, 1).IsValid) spawned++;
            if (SpawnNpc(new Cell(center.X + 5, center.Y + 3), NpcRoles.Guard, 0).IsValid) spawned++;
            return spawned;
        }

        /// <summary>B2a:队友实际接活次数(自检/调试入口)。</summary>
        public int WorkAcceptedCount(EntityId npc) => _aiCore.WorkAcceptedCount(npc);

        /// <summary>B2a:队友因工作区门控被拒的取活次数(自检/调试入口)。</summary>
        public int WorkRejectedCount(EntityId npc) => _aiCore.WorkRejectedCount(npc);

        /// <summary>B2b:队友当前登记的作业格(自检/调试入口;无 = default)。</summary>
        public Cell ReservedCellOf(EntityId npc) => _aiCore.ReservedCellOf(npc);

        /// <summary>B2b:该格是否在失败冷却中(自检/调试入口)。</summary>
        public bool IsTargetCoolingDown(Cell cell) => _aiCore.IsTargetCoolingDown(cell);

        /// <summary>B2b:该格累计失败次数(自检/调试入口)。</summary>
        public int TargetFailureCount(Cell cell) => _aiCore.TargetFailureCount(cell);

        /// <summary>B2b:该格是否已放弃(连续失败达阈值且长冷却未过;选目标会跳过)。</summary>
        public bool IsTargetSkipped(Cell cell) => _aiCore.IsTargetSkipped(cell);

        /// <summary>
        /// B2b-1c S2 注入口:显式派令调度参数(让位周期/尝试上限/无进展超时/饥饿阈值/
        /// 非安全点上限)。S3 由 <c>data/npc_info/ai_schedule.json</c> 解析后调用。
        /// </summary>
        public void ConfigureExplicitTask(in DomainAi.ExplicitTaskRules rules)
            => _aiCore.ConfigureExplicitTask(rules);

        /// <summary>B2b-1c:当前显式派令调度参数(自检/调试入口)。</summary>
        public DomainAi.ExplicitTaskRules ExplicitRules => _aiCore.ExplicitRules;

        /// <summary>B2b-1c:显式派令当前连续失败尝试数(自检/调试入口)。</summary>
        public int ExplicitAttemptsOf(EntityId npc) => _aiCore.ExplicitAttemptsOf(npc);

        /// <summary>B2b-1c R2:农活无产出连投计数(自检/调试入口)。</summary>
        public int FarmNoProgressStreakOf(EntityId npc) => _aiCore.FarmNoProgressStreakOf(npc);

        /// <summary>B2b-1c R3:连续被农活拿走槽位的计数(自检/调试入口)。</summary>
        public int ExplicitSkippedStreakOf(EntityId npc) => _aiCore.ExplicitSkippedStreakOf(npc);

        /// <summary>B2b-1c R4:非安全点抢占被拒计数(自检/调试入口)。</summary>
        public int BlockedPreemptCountOf(EntityId npc) => _aiCore.BlockedPreemptCountOf(npc);

        /// <summary>B2b-1c §4.3:该实体当前是否处于可切换槽位归属的安全点(只读)。</summary>
        public bool IsSafePoint(EntityId npc) => _aiCore.IsSafePoint(npc);

        /// <summary>
        /// B2a:玩家把队友指派到指定锚点的工作区(绑定只由此入口触发,路过不会自动绑定)。
        /// 无工作区/满员/目标不是 NPC 时返回 false。
        /// </summary>
        public bool BindNpcToWorkArea(EntityId npc, Cell anchor)
        {
            if (!_world.Exists(npc) || !_world.Has<CompPosition>(npc))
            {
                _worldCore.ReportWorkAreaError("目标不是存活的队友实体");
                return false;
            }
            if (!_worldCore.TryGetWorkAreaAt(anchor, out DomainWorld.WorkAreaView area))
            {
                _worldCore.ReportWorkAreaError("该位置没有工作区");
                return false;
            }
            return _worldCore.TryBindTeammate(area.Id, npc);
        }

        /// <summary>B2a:玩家把队友指派到其当前所在格的工作区(要求该格恰好是锚点格)。</summary>
        public bool BindNpcToWorkArea(EntityId npc)
        {
            if (!_world.Exists(npc) || !_world.Has<CompPosition>(npc))
            {
                _worldCore.ReportWorkAreaError("目标不是存活的队友实体");
                return false;
            }
            return BindNpcToWorkArea(npc, _world.Get<CompPosition>(npc).Cell);
        }

        /// <summary>B2a:玩家按队友解绑(幂等;不影响其他队友与区域)。</summary>
        public bool UnbindNpcFromWorkArea(EntityId npc) => _worldCore.UnbindTeammate(npc);

        /// <summary>
        /// S2:给锚点处的工作区指定/更换投放点(目标格必须已是仓廪)。
        /// 失败理由写 <see cref="DomainWorld.WorldCore.LastWorkAreaError"/>。
        /// </summary>
        public bool SetWorkAreaDropoff(Cell anchor, Cell storage)
            => _worldCore.SetDropoff(anchor, storage);

        /// <summary>S2:取消锚点处工作区的投放点(幂等;无工作区返回 false)。</summary>
        public bool ClearWorkAreaDropoff(Cell anchor) => _worldCore.ClearDropoff(anchor);

        /// <summary>S2:按工作区锚点查询投放点(仓廪已拆则立即失效)。</summary>
        public bool TryGetWorkAreaDropoff(Cell anchor, out Cell cell)
            => _worldCore.TryGetDropoffAt(anchor, out cell);

        /// <summary>
        /// 生成城镇 NPC(M2):human 种族、无职业、CompNpc/CompAI;农民带种子,
        /// 商人带金币;持久实体(不挂 CompDespawnRule),随存档保存。
        /// </summary>
        public EntityId SpawnNpc(Cell cell, byte role, byte nameIndex)
        {
            ushort human = _content.RaceIdOf("race:human");
            if (human == 0) return default;
            _worldCore.EnsureLoaded(cell);
            cell = FindWalkableCell(cell);

            var spec = new DomainEntity.SpawnSpecPayload(human, 0, cell, default, 0);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, default, Fp32.Zero, h));
            EntityId id = _entityCore.LastSpawned;
            if (!id.IsValid) return default;

            ushort factionRef = _content.FactionIdOf(role == NpcRoles.Guard
                ? "faction:guards" : "faction:townsfolk");
            if (factionRef == 0) factionRef = _content.FactionIdOf("faction:townsfolk");
            _world.Get<CompNpc>(id) = new CompNpc
            {
                Role = role,
                NameIndex = nameIndex,
                HomeX = (short)cell.X,
                HomeY = (short)cell.Y,
                FactionRef = factionRef,
            };
            _world.Add(id, new CompAI
            {
                BrainRef = _content.BrainForRole(role), ScheduleState = 0,
                HomeX = (short)cell.X, HomeY = (short)cell.Y,
            });

            if (role == NpcRoles.Farmer)
            {
                GrantItem(id, _content.ItemIdOf("item:wheat_seed"), 12);
                GrantItem(id, _content.ItemIdOf("item:berry_seed"), 8);
                GrantItem(id, _content.ItemIdOf("item:carrot_seed"), 6);
            }
            else if (role == NpcRoles.Merchant)
            {
                GrantItem(id, _content.ItemIdOf("item:gold"), 300);
            }
            return id;
        }

        /// <summary>
        /// 生成一只 M0 测试怪物(哥布林;带掉落表 / 超时回收 / AI 大脑)。
        /// 表现层刷怪与开档共用同一生成口(0x104 + 组件装配)。
        /// 主循环之外调用(内部不 Reset Arena;与 StartNewGame 同一约定)。
        /// </summary>
        public EntityId SpawnMonster(Cell cell)
        {
            ushort goblin = _content.RaceIdOf("race:goblin");
            if (goblin == 0) return default;

            _worldCore.EnsureLoaded(cell);
            cell = FindWalkableCell(cell);

            var spec = new DomainEntity.SpawnSpecPayload(goblin, 0, cell, default, 0, isWild: true);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, default, Fp32.Zero, h));
            EntityId id = _entityCore.LastSpawned;
            if (!id.IsValid) return default;

            uint goblinLoot = _content.LootTableIdOf("loot:goblin");
            var loot = new CompLoot();
            loot.DropTableRefs[0] = goblinLoot;
            loot.Count = 1;
            _world.Add(id, in loot);
            _world.Add(id, new CompDespawnRule { RuleRef = 0, DespawnTick = _tick + SimClock.TicksPerDay });
            _world.Add(id, new CompAI
            {
                BrainRef = _content.BrainForRace(goblin), ScheduleState = 0,
                HomeX = (short)cell.X, HomeY = (short)cell.Y,
            });
            return id;
        }

        /// <summary>M4 主线 Boss:在指定格生成巨魔王(持久实体,掉落表 + AI,不超时回收)。</summary>
        public EntityId SpawnBoss(Cell cell)
        {
            ushort race = _content.RaceIdOf("race:ogre_king");
            if (race == 0) return default;

            _worldCore.EnsureLoaded(cell);
            cell = FindWalkableCell(cell);
            var spec = new DomainEntity.SpawnSpecPayload(race, 0, cell, default, 0, isWild: true);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, default, Fp32.Zero, h));
            EntityId id = _entityCore.LastSpawned;
            if (!id.IsValid) return default;

            uint lootRef = _content.LootTableIdOf("loot:ogre_king");
            var loot = new CompLoot();
            loot.DropTableRefs[0] = lootRef;
            loot.Count = 1;
            _world.Add(id, in loot);
            _world.Add(id, new CompAI
            {
                BrainRef = _content.BrainForRace(race), ScheduleState = 0,
                HomeX = (short)cell.X, HomeY = (short)cell.Y,
            });
            return id;
        }

        /// <summary>
        /// 系统发放物品(开档初始物资 / M0 调试):经 0x160 唯一写入口,From = 无效(系统)。
        /// 主循环之外调用(表现层初始化用)。
        /// </summary>
        public bool GrantItem(EntityId to, ushort itemId, int count)
        {
            if (!to.IsValid || count <= 0 || itemId == 0) return false;
            var transfer = new DomainItem.TransferPayload(default, to, itemId, count, DomainItem.TransferReasons.Reward);
            uint th = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, default, Fp32.Zero, th));
            return true;
        }

        /// <summary>立即冲刷待处理的 0x168 转移(开档发放装备后马上装备用)。</summary>
        public void FlushItemTransfers() => _itemCore.FlushPendingTransfers();

        /// <summary>M4 派系声望调整(赎罪/捐赠/调试入口;跨阈值自动广播 0x18A)。</summary>
        public bool AdjustFactionReputation(EntityId actor, ushort factionRef, int delta)
            => _moralityCore.AdjustFactionReputation(actor, factionRef, delta);

        /// <summary>
        /// 系统授予被动(开档"额外选 2 个被动"):经 0x103 唯一入口,来源 = 天赋。
        /// 已持有/句柄不存在会被 EntityCore 静默去重/拒绝。主循环之外调用。
        /// </summary>
        public bool GrantPassive(EntityId to, uint passiveRef)
        {
            if (!to.IsValid || passiveRef == 0) return false;
            var payload = new DomainEntity.PassiveChangePayload(passiveRef, 0, (byte)PassiveSourceKind.Talent);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.PassiveChangeRequest, to, to, Fp32.Zero, h));
            return true;
        }

        /// <summary>调试/测试/内容铺量:产一枚立即到期的蛋(M4 孵化器验收)。</summary>
        public EntityId DebugLayEgg(ushort raceRef, Cell cell, EntityId owner)
            => _breedCore.DebugLayEgg(raceRef, cell, owner);

        /// <summary>调试/测试/内容铺量:授予带基因组的种子(M4 每粒种子基因)。</summary>
        public bool GrantItemWithGenome(EntityId to, ushort itemId, int count, ReadOnlySpan<byte> genome)
        {
            if (!to.IsValid || count <= 0 || itemId == 0) return false;
            uint gh = genome.Length > 0 ? _arena.AllocBytes(genome) : 0;
            var transfer = new DomainItem.TransferPayload(default, to, itemId, count,
                DomainItem.TransferReasons.Reward, gh);
            uint th = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, default, Fp32.Zero, th));
            return true;
        }

        /// <summary>
        /// 自检/演示用:快进 N tick,期间每 tick 为全部地块补水并定期治疗玩家。
        /// 仅表现层调试入口调用;不改变正式主循环语义。
        /// </summary>
        /// <summary>调试/自检:传送玩家到指定格(加载区块并重排加载队列)。</summary>
        public bool DebugTeleportPlayer(Cell cell)
        {
            if (!Player.IsValid || !_entityCore.IsAlive(Player)) return false;
            _worldCore.EnsureLoaded(cell);
            _world.Get<CompPosition>(Player).Cell = cell;
            _worldCore.SetPlayer(Player);
            return true;
        }

        /// <summary>测试专用:跳过生长日结算,直接把地块置为成熟(与 DebugFarmAdvance 同一调试口径)。</summary>
        public void DebugMaturePlot(int plotId) => _farmCore.DebugSetMature(plotId);

        public void DebugFarmAdvance(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Tick();
                _arena.Reset();
                if (Player.IsValid && _entityCore.IsAlive(Player))
                {
                    for (int p = 0; p < _farmCore.PlotCount; p++)
                    {
                        DomainFarm.PlotView plot = _farmCore.GetPlotAt(p);
                        if (plot.Mature) continue;
                        var water = new DomainFarm.WaterPayload(plot.PlotId, Fp32.FromRatio(1, 2), 1);
                        uint wh = _arena.Alloc(water);
                        _bus.Publish(SimEvent.Directed(EventIds.WaterRequest, Player, Player, Fp32.Zero, wh));
                    }
                    if (i % 10 == 0)
                    {
                        var heal = new DamagePayload(DamageType.True, 0);
                        uint hh = _arena.Alloc(heal);
                        _bus.Publish(SimEvent.Directed(EventIds.DamageRequest, Player, default,
                            Fp32.FromInt(-9999), hh));
                    }
                }
            }
        }

        /// <summary>
        /// 螺旋搜索可走格(首选格被阻挡或落在石基底时,按固定环序向外找,确定性)。
        /// 第一轮要求草地基底(避开石基底采集物),第二轮放宽到任意可走格。
        /// 搜索限定在首选格所在区块内(32×32,已 EnsureLoaded):未加载区块的 GetBlock 返回 Air
        /// 会误判"可走",且出生必须落在已加载区。
        /// </summary>
        private Cell FindWalkableCell(Cell preferred)
        {
            // 优先草地基底:新采集物允许在山地(石基底)散布且可走,
            // 但出生/刷怪点应落在草地上,避免一开档就被矿脉包围。
            Cell grassFirst = SearchWalkable(preferred, requireGrass: true);
            if (grassFirst.X != int.MinValue) return grassFirst;
            Cell anyWalkable = SearchWalkable(preferred, requireGrass: false);
            return anyWalkable.X != int.MinValue ? anyWalkable : preferred;
        }

    }
}
