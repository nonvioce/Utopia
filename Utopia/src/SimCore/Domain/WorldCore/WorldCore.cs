using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;
using System.Text.Json.Nodes;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// 世界查询接口(04 §4.1):地形/气候/刷怪规则的只读视图,域模块经 SimContext 注入。
    /// </summary>
    public interface IWorldQuery
    {
        /// <summary>取格方块 ID(未加载格返回 0 = Air)。</summary>
        ushort GetBlock(Cell c);

        /// <summary>是否位于出生保护区块(该区块自然刷怪不生成)。</summary>
        bool IsSpawnSafeChunk(Cell c);

        /// <summary>自然基底地形(忽略采集物/覆盖;1 = 草,2 = 石,83 = 水,M2 种植校验用)。</summary>
        ushort NaturalBase(Cell c);

        /// <summary>指定半径内是否有自然水域(M4 湿度/免浇水)。</summary>
        bool NearWater(Cell c, int radius);

        /// <summary>气候采样(温度/湿度/群系/季节)。</summary>
        ClimateSample SampleClimate(Cell c);

        /// <summary>寻路成本图快照(M2 寻路启用;M0 返回空)。</summary>
        ReadOnlySpan<byte> CostMap(ChunkPos chunk);

        /// <summary>刷怪规则采样(亮度/方块/距离)。</summary>
        SpawnRuleSample SampleSpawnRule(Cell c);

        /// <summary>格所在区块是否已加载(M0 补充)。</summary>
        bool IsCellLoaded(Cell c);

        /// <summary>
        /// 格所在区块是否应继续模拟:玩家模拟半径内 ∪ 常加载集合。
        /// 各域的距离剔除统一查询此入口,不再各自复制距离条件。
        /// </summary>
        bool IsCellSimulated(Cell c);

        /// <summary>当前天气采样(M1:天气/季节影响生存与农业)。</summary>
        WeatherSample Weather { get; }

        /// <summary>
        /// 某格体感环境温度(℃,M1):季节基线 + 天气偏移 + 昼夜偏移。
        /// 不含衣物/篝火修正(由 SurvivalCore 叠加)。
        /// </summary>
        Fp32 AmbientTemperature(Cell c);
    }

    /// <summary>
    /// WorldCore(04 §4.1):区块调度、确定性地形生成、昼夜时钟、移动系统。
    ///
    /// <para><b>M0 子集</b>:单群系高度图 + 2 种方块(草/石);半径 6、预算 4 块/tick;
    /// 加载/生成/移动 + 0x110/0x118/0x119/0x11A;天气(0x11C)与季节(0x11B)M1+。</para>
    ///
    /// <para><b>确定性地形</b>:地形 = 世界种子的纯函数(双八度值噪声,格点哈希 + smoothstep 插值),
    /// 不落存储;玩家改造以"区块差异表"(Dictionary&lt;ChunkPos, 格 → 方块&gt;)覆盖在纯函数之上
    /// (T-01:Region 文件只存地形差异的内存镜像)。</para>
    ///
    /// <para><b>M0 简化</b>(文档化):
    /// <list type="bullet">
    /// <item>区块生成同步执行(纯函数,无 C7 工作线程——M0 后迁移,结果确定性不变);</item>
    /// <item>卸载不做(无 SaveSystem 时丢弃改造会丢数据;全部常驻内存);</item>
    /// <item>0x118 按单格立即发出(批合并随建造批量指令 M1 引入);</item>
    /// <item>移动路径 = Bresenham 直线(M0 无寻路,遇阻即停)。</item>
    /// </list></para>
    /// </summary>
    public sealed partial class WorldCore : IWorldQuery, ISaveSource
    {
        // ==================== 配置 ====================

        /// <summary>加载半径(区块,01 §1.2 / 04 §4.1,可配)。</summary>
        public const int LoadRadius = 6;

        /// <summary>每 tick 加载预算(区块,04 §4.1)。</summary>
        public const int LoadBudgetPerTick = 4;

        /// <summary>建造距离上限(格,M0:0x110 校验)。</summary>
        public const int BuildReach = 3;

        // ==================== 状态 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;

        /// <summary>世界种子(地形纯函数的输入;天气流 Fork 源,M1 启用)。</summary>
        private readonly ulong _worldSeed;

        /// <summary>世界生成参数(数据驱动;无数据 = 代码默认)。</summary>
        private readonly WorldGenDto _worldGen;

        /// <summary>世界随机流(天气/刷怪,worldSeed 根流;M0 未使用,状态不参与地形)。</summary>
        private readonly RngStream _worldRng;

        /// <summary>已加载区块(成员判定,从不迭代)。</summary>
        private readonly HashSet<ChunkPos> _loadedChunks = new HashSet<ChunkPos>();

        /// <summary>区块差异表:格 → 覆盖方块(T-01 Region 文件镜像;查询用,序列化时按区块序输出)。</summary>
        private readonly Dictionary<ChunkPos, Dictionary<long, ushort>> _overrides = new Dictionary<ChunkPos, Dictionary<long, ushort>>();

        /// <summary>加载队列(排序后取前 N,04 §4.1)。</summary>
        private readonly List<ChunkPos> _loadQueue = new List<ChunkPos>();

        /// <summary>玩家实体(加载队列排序基准,04 §4.1)。</summary>
        private EntityId _player;

        /// <summary>路径表:实体 → 路径点(M0 简化:PathRef 仅作变更标记)。</summary>
        private readonly Dictionary<EntityId, Cell[]> _paths = new Dictionary<EntityId, Cell[]>();

        /// <summary>每实体当前路径目标(避免 AI 每 K tick 重复寻路)。</summary>
        private readonly Dictionary<EntityId, Cell> _pathGoals = new Dictionary<EntityId, Cell>();

        /// <summary>每实体最近移动 tick(MovedSinceLastScan 判定)。</summary>
        private readonly Dictionary<EntityId, ulong> _lastMovedTick = new Dictionary<EntityId, ulong>();

        /// <summary>上次昼夜相位(0x11A 边界检测)。</summary>
        private int _lastPhase = -1;

        /// <summary>上次季节(0x11B 边界检测,M1)。</summary>
        private int _lastSeason = -1;

        /// <summary>天气马尔可夫流(worldSeed.Fork(Weather);状态入存档)。</summary>
        private RngStream _weatherRng;

        /// <summary>当前天气(M1)。</summary>
        private WeatherSample _weather;

        /// <summary>下次天气转移 tick(M1;固定区间采样,避免每 tick 抽随机)。</summary>
        private ulong _nextWeatherTick;

        /// <summary>采集物散布缓存(全局 + 每群系;首次 GetBlock 时构建,内容不变)。</summary>
        private readonly struct ScatterEntry
        {
            public readonly GatherableDto Dto;
            public readonly int Weight;

            public ScatterEntry(GatherableDto dto, int weight)
            {
                Dto = dto;
                Weight = weight;
            }
        }

        private sealed class ScatterTable
        {
            public ScatterEntry[] Grass = Array.Empty<ScatterEntry>();
            public ScatterEntry[] Stone = Array.Empty<ScatterEntry>();
            public int GrassTotal;
            public int StoneTotal;
        }

        private ScatterTable? _globalScatter;
        private readonly Dictionary<ushort, ScatterTable> _scatterByBiome = new Dictionary<ushort, ScatterTable>();
        private bool _scatterReady;

        /// <summary>表现层样式序号 → 群系 ID(内容表句柄在构造时缓存)。</summary>
        private static readonly string[] BiomeStyleIds =
        {
            "biome:temperate", "biome:desert", "biome:shroom", "biome:volcano",
            "biome:snow", "biome:autumn", "biome:ruins",
        };

        /// <summary>样式序号(0..6)→ 群系句柄;缺失为 0(表现层回退温带)。</summary>
        private readonly ushort[] _biomeHandles = new ushort[BiomeStyleIds.Length];

        /// <summary>天气转移周期(10 现实分钟 = 1 游戏日的一半?取 1800 tick = 1 分钟现实时间,便于感知)。</summary>
        public const int WeatherIntervalTicks = 1800;

        /// <summary>翻滚(M4):3 格 / 每 3 tick 一格 / 冷却 45 tick / 无敌帧 15 tick。</summary>
        public const int DodgeCells = 3;
        private const int DodgeStepTicks = 3;
        private const int DodgeCooldownTicks = 45;
        private const int DodgeInvulnTicks = 15;

        private sealed class DodgeState
        {
            public int Dx;
            public int Dy;
            public int CellsLeft;
            public int TicksToStep;
        }

        private readonly Dictionary<EntityId, DodgeState> _dodges = new Dictionary<EntityId, DodgeState>();
        private readonly Dictionary<EntityId, ulong> _dodgeReady = new Dictionary<EntityId, ulong>();
        private ushort _immunityStatusId;

        /// <summary>建造材料查询(ItemCore;装配后注入,避免构造顺序环)。</summary>
        private DomainItem.IItemQuery? _itemQuery;

        public WorldCore(IWorld world, IEventBus bus, TickArena arena, IContent content, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _worldSeed = worldSeed;
            _worldGen = content.TryGetWorldGen(out WorldGenDto wg) && wg.Id != 0
                ? wg
                : new WorldGenDto(0, Fp32.FromRatio(34, 100), Fp32.FromRatio(60, 100),
                    256, Fp32.FromRatio(7, 10), 64, 2, Fp32.FromRatio(6, 100),
                    96, Fp32.FromRatio(18, 100), Fp32.FromRatio(8, 100), BlockIds.Water, 24);
            for (int i = 0; i < BiomeStyleIds.Length; i++)
                _biomeHandles[i] = content.BiomeIdOf(BiomeStyleIds[i]);
            _worldRng = RngStream.Create(worldSeed);
            _immunityStatusId = content.StatusIdOf("status:immunity");
            _weatherRng = RngStream.Create(worldSeed).Fork(RngSalts.Weather);
            _weather = new WeatherSample(WeatherKind.Sunny,
                Calendar.TemperatureBaseline(0, 0x11), Calendar.HumidityBaseline(0, 0x11));
            _nextWeatherTick = WeatherIntervalTicks;
            BuildTownLayout();
        }

        /// <summary>注入物品查询(建造材料校验;SimEngine 在 ItemCore 构造后调用)。</summary>
        public void SetItemQuery(DomainItem.IItemQuery itemQuery) => _itemQuery = itemQuery;

        /// <summary>设置玩家实体(SimEngine 开档时调用;加载队列排序基准)。</summary>
        public void SetPlayer(EntityId player)
        {
            _player = player;
            ref CompPosition pos = ref _world.Get<CompPosition>(player);
            EnqueueChunksAround(pos.Cell);
        }

        // ==================== 请求处理(0x110,装配期注册) ====================

        /// <summary>0x110 BlockChangeRequest:发布点同步校验/应用 → 0x118/0x119(04 §4.1)。</summary>
        public void OnBlockChangeRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<BlockChangePayload>(ev.Payload);

            // B1:失败理由只反映本次操作;放置/拆除入口统一重置,避免展示上一次的旧理由。
            LastLoadMarkError = string.Empty;

            // ---- 校验(拒绝 = 丢弃 + 开发日志,不崩溃,01 §1.11) ----
            if (!ValidateBlockChange(in payload)) return;

            ushort oldId = GetBlock(payload.Cell);
            bool changed = false;
            if (payload.Action == BlockActions.Place)
            {
                changed = TryPlaceBlock(in payload, oldId);
            }
            else if (payload.Action == BlockActions.Remove)
            {
                changed = TryRemoveBlock(in payload, oldId);
            }
            else if (payload.Action == BlockActions.ClearToAir)
            {
                changed = TryClearToAir(in payload, oldId);
            }

            if (!changed) return;

            // ---- 事实发布 ----
            PublishBlockChangeFacts(in payload, oldId);
        }

        // ==================== tick 逻辑(系统序列顺位 1,02 §2.8) ====================

        /// <summary>World 槽位 tick:加载队列 → 移动系统 → 昼夜时钟 → 野生实体回收。</summary>
        public void Tick(ulong tick)
        {
            _tick = tick;
            PruneInvalidWorkAreaBindings(); // B2a:实体回收后释放队友名额
            TickPinnedChunks(tick); // B1:常加载区块优先于距离队列
            ProcessLoadQueue(tick);
            TickMovement(tick);
            TickCalendar(tick);
            TickDespawnRules(tick);
        }

        /// <summary>加载队列:按「距玩家平方距离、同距 ChunkPos 字典序」排序,每 tick 预算 4 块(04 §4.1)。</summary>
        private void ProcessLoadQueue(ulong tick)
        {
            if (_loadQueue.Count == 0) return;

            // 排序:距玩家平方距离 → ChunkPos 字典序(确定性)
            Cell playerCell = _player.IsValid && _world.Exists(_player)
                ? _world.Get<CompPosition>(_player).Cell
                : default;
            _loadQueue.Sort((a, b) =>
            {
                int da = DistSqToPlayer(a, playerCell);
                int db = DistSqToPlayer(b, playerCell);
                int c = da.CompareTo(db);
                return c != 0 ? c : CompareChunk(a, b);
            });

            int budget = LoadBudgetPerTick;
            // 队列按距离升序,最近的在队首;从队首取(旧实现从尾部取 = 先加载最远区块)。
            while (_loadQueue.Count > 0 && budget > 0)
            {
                ChunkPos cp = _loadQueue[0];
                _loadQueue.RemoveAt(0);
                if (_loadedChunks.Contains(cp)) continue;
                _loadedChunks.Add(cp); // M0:同步加载(生成是纯函数,无 I/O)
                budget--;
            }
        }

        private static int DistSqToPlayer(ChunkPos cp, Cell playerCell)
        {
            Cell origin = cp.Origin();
            Cell center = new Cell(origin.X + ChunkPos.Size / 2, origin.Y + ChunkPos.Size / 2);
            int dx = center.X - playerCell.X;
            int dy = center.Y - playerCell.Y;
            return dx * dx + dy * dy;
        }

        private static int CompareChunk(ChunkPos a, ChunkPos b)
        {
            int c = a.X.CompareTo(b.X);
            return c != 0 ? c : a.Y.CompareTo(b.Y);
        }

        /// <summary>立即加载指定格所在区块(M0 开档用;跳过排队预算,04 §4.1"允许跨区"的兜底)。</summary>
        public void EnsureLoaded(Cell cell) => _loadedChunks.Add(cell.ToChunk());

        /// <summary>玩家周围半径内全部区块入队(开档/跨区块时)。</summary>
        private void EnqueueChunksAround(Cell cell)
        {
            ChunkPos center = cell.ToChunk();
            for (int dx = -LoadRadius; dx <= LoadRadius; dx++)
            {
                for (int dy = -LoadRadius; dy <= LoadRadius; dy++)
                {
                    if (dx * dx + dy * dy > LoadRadius * LoadRadius) continue; // 圆形半径
                    var cp = new ChunkPos(center.X + dx, center.Y + dy);
                    if (!_loadedChunks.Contains(cp) && !_loadQueue.Contains(cp))
                        _loadQueue.Add(cp);
                }
            }
        }

        /// <summary>
        /// 移动系统:按 archetype 行序推进 CompMovement(04 §4.1)。
        /// Progress = 距路径起点的已走格数(定点);每 tick 累加 Speed 后逐格步进
        /// (逐格检查阻挡:直线路径遇阻即停);到达/受阻清路径。
        /// </summary>
        /// <summary>
        /// C1 DodgeRoll(M4):朝 dx/dy(或当前朝向)翻滚 3 格,每 3 tick 一步;
        /// 启动时清除普通路径并施加 15 tick 无敌(status:immunity);冷却 45 tick。
        /// </summary>
        public void OnDodgeCommand(EntityId actor, int dx, int dy)
        {
            if (!_world.Exists(actor) || !_world.Has<CompPosition>(actor)) return;
            if (_dodges.ContainsKey(actor)) return;
            if (_dodgeReady.TryGetValue(actor, out ulong ready) && _tick < ready) return;

            int sx = Math.Sign(dx);
            int sy = Math.Sign(dy);
            if (sx == 0 && sy == 0)
            {
                switch (_world.Get<CompPosition>(actor).Facing & 7)
                {
                    case 0: sy = -1; break;
                    case 1: sx = 1; sy = -1; break;
                    case 2: sx = 1; break;
                    case 3: sx = 1; sy = 1; break;
                    case 4: sy = 1; break;
                    case 5: sx = -1; sy = 1; break;
                    case 6: sx = -1; break;
                    default: sx = -1; sy = -1; break;
                }
            }

            _dodges[actor] = new DodgeState
            {
                Dx = sx,
                Dy = sy,
                CellsLeft = DodgeCells,
                TicksToStep = 0,
            };
            _dodgeReady[actor] = _tick + DodgeCooldownTicks;
            _paths[actor] = Array.Empty<Cell>();
            _pathGoals.Remove(actor);
            _lastMovedTick[actor] = _tick;

            if (_immunityStatusId != 0)
            {
                var payload = new StatusApplyPayload(_immunityStatusId, DodgeInvulnTicks, 1,
                    StatusModes.Apply, default);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, actor, default, Fp32.Zero, h));
            }
        }

        /// <summary>翻滚推进:按实体 ID 升序,每 3 tick 尝试前进一格(阻挡即结束)。</summary>
        private void TickDodges()
        {
            if (_dodges.Count == 0) return;
            var ids = new List<EntityId>(_dodges.Keys);
            ids.Sort(static (a, b) => a.Value.CompareTo(b.Value));
            for (int i = 0; i < ids.Count; i++)
            {
                EntityId id = ids[i];
                if (!_dodges.TryGetValue(id, out DodgeState? state)) continue;
                if (!_world.Exists(id) || !_world.Has<CompPosition>(id))
                {
                    _dodges.Remove(id);
                    continue;
                }
                if (state.TicksToStep > 0)
                {
                    state.TicksToStep--;
                    if (state.TicksToStep > 0) continue;
                }
                state.TicksToStep = DodgeStepTicks;
                if (state.CellsLeft <= 0)
                {
                    _dodges.Remove(id);
                    continue;
                }
                ref CompPosition pos = ref _world.Get<CompPosition>(id);
                Cell next = new Cell(pos.Cell.X + state.Dx, pos.Cell.Y + state.Dy);
                if (!IsCellLoaded(next) || IsBlocked(GetBlock(next)))
                {
                    _dodges.Remove(id);
                    continue;
                }
                pos.Facing = (byte)GridMath.DirBetween8(pos.Cell, next);
                pos.Cell = next;
                _lastMovedTick[id] = _tick;
                state.CellsLeft--;
                if (state.CellsLeft <= 0) _dodges.Remove(id);
            }
        }

        private void TickMovement(ulong tick)
        {
            TickDodges();
            int count = _world.Count<CompPosition, CompMovement>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompPosition, CompMovement>(entities);

            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (_dodges.ContainsKey(id)) continue; // 翻滚期间压过普通路径移动
                if (!_paths.TryGetValue(id, out Cell[]? path) || path.Length < 2) continue;

                ref CompPosition pos = ref _world.Get<CompPosition>(id);
                ref CompMovement mov = ref _world.Get<CompMovement>(id);

                ChunkPos chunkBefore = pos.Cell.ToChunk();
                mov.Progress += mov.Speed;
                int targetIndex = Math.Min(mov.Progress.ToIntFloor(), path.Length - 1);
                int currentIndex = Math.Min((mov.Progress - mov.Speed).ToIntFloor(), path.Length - 1);

                // 逐格步进(每格单独查阻挡;speed < 1 时 targetIndex == currentIndex,不移动)
                for (int step = currentIndex + 1; step <= targetIndex; step++)
                {
                    Cell next = path[step];
                    if (IsBlocked(GetBlock(next)))
                    {
                        _paths.Remove(id); // 路径被新方块截断:停止,下次 AI 决策重新寻路
                        _pathGoals.Remove(id);
                        break;
                    }
                    pos.Facing = (byte)GridMath.DirBetween8(pos.Cell, next);
                    pos.Cell = next;
                    _lastMovedTick[id] = tick;
                }

                if (pos.Cell == path[path.Length - 1])
                {
                    _paths.Remove(id);
                    _pathGoals.Remove(id);
                    mov.Progress = Fp32.Zero;
                }

                // 玩家跨区块边界 → 触发周边加载
                if (id == _player && pos.Cell.ToChunk() != chunkBefore)
                    EnqueueChunksAround(pos.Cell);
            }
        }

        /// <summary>
        /// 日历(M1):昼夜相位 0x11A / 季节边界 0x11B / 天气转移 0x11C。
        /// 天气每 <see cref="WeatherIntervalTicks"/> 沿马尔可夫矩阵转移一次(状态入存档);
        /// 只在天气种类变化时发事件(强度/温湿度变化由查询接口读取)。
        /// </summary>
        private void TickCalendar(ulong tick)
        {
            int phase = (int)Calendar.PhaseOfTick(tick);
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                var payload = new DayPhasePayload(Calendar.DayOfTick(tick), Calendar.TickOfDay(tick));
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Broadcast(EventIds.TimeOfDayChanged, default, default, Fp32.FromInt(phase), h));
            }

            int season = Calendar.SeasonOfTick(tick);
            if (season != _lastSeason)
            {
                bool first = _lastSeason < 0;
                _lastSeason = season;
                if (!first)
                {
                    var seasonPayload = new SeasonInfoPayload(Calendar.DayOfTick(tick));
                    uint sh = _arena.Alloc(seasonPayload);
                    _bus.Publish(SimEvent.Broadcast(EventIds.SeasonChanged, default, default, Fp32.FromInt(season), sh));
                }
            }

            if (tick < _nextWeatherTick) return;
            _nextWeatherTick = tick + WeatherIntervalTicks;
            byte oldWeather = _weather.Weather;
            byte term = Calendar.TermOfDay(Calendar.DayOfYear(tick));
            WeatherBias bias = WeatherBias.Neutral;
            if (_content.TryGetSolarTerm(term, out SolarTermDto termDto))
                bias = new WeatherBias(termDto.RainPct, termDto.SnowPct, termDto.StormPct);
            _weather = Calendar.AdvanceForTerm(ref _weatherRng, in _weather, term, 0x11, in bias);
            if (_weather.Weather == oldWeather) return;

            var weatherPayload = new WeatherSamplePayload(_weather.Weather, _weather.Temperature, _weather.Humidity, _nextWeatherTick);
            uint wh = _arena.Alloc(weatherPayload);
            _bus.Publish(SimEvent.Broadcast(EventIds.WeatherChanged, default, default, Fp32.FromInt(_weather.Weather), wh));
        }

        /// <summary>野生实体超时回收(CompDespawnRule,04 §4.1)。</summary>
        private void TickDespawnRules(ulong tick)
        {
            int count = _world.Count<CompPosition, CompDespawnRule>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompPosition, CompDespawnRule>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (_world.Get<CompDespawnRule>(id).DespawnTick <= tick)
                {
                    ForgetEntity(id);
                    _world.Despawn(id);
                }
            }
        }

        /// <summary>实体被回收时清除按实体状态:路径/目标/移动冷却/翻滚冷却。</summary>
        private void ForgetEntity(EntityId id)
        {
            _paths.Remove(id);
            _pathGoals.Remove(id);
            _lastMovedTick.Remove(id);
            _dodges.Remove(id);
            _dodgeReady.Remove(id);
        }

        // ==================== 命令路由(C1) ====================

        /// <summary>
        /// C1 MoveTo(M3):已加载区域内使用加权 A* 绕障;不可达/跨未加载区回退直线
        /// (确定性兜底,保持 M1 行为)。同目标已在寻路中则不重算。
        /// </summary>
        public void OnMoveTo(EntityId actor, Cell goal)
        {
            if (!actor.IsValid || !_world.Exists(actor) || !_world.Has<CompPosition>(actor)) return;
            ref CompPosition pos = ref _world.Get<CompPosition>(actor);
            if (!_world.Has<CompMovement>(actor)) return;
            if (pos.Cell == goal) return;
            // B2a:工作区只约束「生产目标的选择」,不约束人身移动(归家/跟随/追击不受限)。
            // C1 契约:非法命令丢弃、不崩溃。极端坐标会让 Chebyshev/直线回退溢出或
            // 触发超大 stackalloc;正常 UI/AI 目标远小于 128 格。
            long dx = (long)goal.X - pos.Cell.X;
            long dy = (long)goal.Y - pos.Cell.Y;
            if (Math.Abs(dx) > 128 || Math.Abs(dy) > 128) return;
            if (_pathGoals.TryGetValue(actor, out Cell existingGoal) && existingGoal == goal
                && _paths.ContainsKey(actor))
                return;

            Cell[] path;
            if (GridMath.Chebyshev(pos.Cell, goal) > 2 && TryFindPath(pos.Cell, goal, out Cell[] found))
                path = found;
            else
            {
                Span<Cell> waypoints = stackalloc Cell[GridMath.Chebyshev(pos.Cell, goal) + 1];
                int n = GridMath.BresenhamLine(pos.Cell, goal, waypoints);
                path = waypoints.Slice(0, n).ToArray();
            }
            _paths[actor] = path;
            _pathGoals[actor] = goal;
            _world.Get<CompMovement>(actor).Progress = Fp32.Zero;
        }

        /// <summary>是否已有到指定目标的路径(M3 AI 避免每 K tick 重复寻路)。</summary>
        public bool HasPath(EntityId actor, out Cell goal)
        {
            goal = default;
            return _paths.ContainsKey(actor) && _pathGoals.TryGetValue(actor, out goal);
        }

        /// <summary>在 start/goal 包围盒(含 6 格余量)内构建代价图并寻路。</summary>
        private bool TryFindPath(Cell start, Cell goal, out Cell[] path)
        {
            path = Array.Empty<Cell>();
            int minX = Math.Min(start.X, goal.X) - 6;
            int minY = Math.Min(start.Y, goal.Y) - 6;
            int maxX = Math.Max(start.X, goal.X) + 6;
            int maxY = Math.Max(start.Y, goal.Y) + 6;
            int width = maxX - minX + 1;
            int height = maxY - minY + 1;
            if (width <= 0 || height <= 0 || width > 128 || height > 128) return false;

            // 未加载区块无法可靠判定阻挡:回退直线(按区块起点对齐采样,覆盖全部相交区块)
            int cx0 = Cell.FloorDiv(minX, ChunkPos.Size) * ChunkPos.Size;
            int cy0 = Cell.FloorDiv(minY, ChunkPos.Size) * ChunkPos.Size;
            for (int y = cy0; y <= maxY; y += ChunkPos.Size)
            {
                for (int x = cx0; x <= maxX; x += ChunkPos.Size)
                {
                    if (!IsCellLoaded(new Cell(x, y))) return false;
                }
            }

            int total = width * height;
            var blocked = new byte[total];
            var costs = new byte[total];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    ushort block = GetBlock(new Cell(minX + x, minY + y));
                    int i = y * width + x;
                    bool isBlocked = IsBlocked(block);
                    blocked[i] = isBlocked ? (byte)1 : (byte)0;
                    costs[i] = isBlocked ? (byte)0 : (byte)1;
                }
            }
            var snapshot = new CostMapSnapshot(width, height, blocked, 0, costs);
            var request = new PathRequest(0, 0, new Cell(start.X - minX, start.Y - minY),
                new Cell(goal.X - minX, goal.Y - minY));
            PathResult result = Pathfinding.FindPath(in request, in snapshot);
            if (result.Status != PathStatus.Found || result.Waypoints.Length == 0) return false;

            path = new Cell[result.Waypoints.Length];
            for (int i = 0; i < path.Length; i++)
                path[i] = new Cell(result.Waypoints[i].X + minX, result.Waypoints[i].Y + minY);
            return true;
        }

        /// <summary>C1 StopMove:清路径。</summary>
        public void OnStopMove(EntityId actor)
        {
            _paths.Remove(actor);
            _pathGoals.Remove(actor);
        }

        // ==================== IWorldQuery 实现 ====================

        /// <summary>
        /// 取格方块 ID:覆盖优先,其次地形纯函数(未加载格返回 Air)。
        /// v0.3:草格上按格哈希加权散布采集物(05 gatherables.scatter_weight;
        /// 确定性纯函数,不消耗随机流——散布是生成的组成部分,与地形同源)。
        /// </summary>
        /// <summary>出生保护区块(玩家固定出生在世界原点所在区块;自定义出生点时同步修改)。</summary>
        public bool IsSpawnSafeChunk(Cell c) => c.ToChunk() == new ChunkPos(0, 0);

        public ushort GetBlock(Cell c)
        {
            ChunkPos cp = c.ToChunk();
            if (!_loadedChunks.Contains(cp)) return BlockIds.Air;
            if (_overrides.TryGetValue(cp, out Dictionary<long, ushort>? map) && map.TryGetValue(PackCell(c), out ushort over))
                return over;
            return GetNaturalBlock(c, out _);
        }

        /// <summary>
        /// 同 <see cref="GetBlock(Cell)"/>,额外回传自然基底(表现层区块批处理用;
        /// 避免同格二次调用 NaturalBase)。
        /// </summary>
        public ushort GetBlock(Cell c, out ushort baseBlock)
        {
            ChunkPos cp = c.ToChunk();
            if (!_loadedChunks.Contains(cp))
            {
                baseBlock = 0;
                return BlockIds.Air;
            }
            if (_overrides.TryGetValue(cp, out Dictionary<long, ushort>? map) && map.TryGetValue(PackCell(c), out ushort over))
            {
                baseBlock = NaturalBase(c);
                return over;
            }
            return GetNaturalBlock(c, out baseBlock);
        }

        /// <summary>
        /// 用已算好的自然基底取方块(批量建块用;跳过 NaturalBase 重算)。
        /// 覆盖优先;未加载格返回 Air。
        /// </summary>
        public ushort GetBlockWithBase(Cell c, ushort baseBlock)
        {
            ChunkPos cp = c.ToChunk();
            if (!_loadedChunks.Contains(cp)) return BlockIds.Air;
            if (_overrides.TryGetValue(cp, out Dictionary<long, ushort>? map) && map.TryGetValue(PackCell(c), out ushort over))
                return over;
            return ScatterBlock(c, baseBlock);
        }

        private ushort GetNaturalBlock(Cell c, out ushort baseBlock)
        {
            // 确定性地形:高度图阈值 → 草/石基底(纯函数,只依赖世界种子)
            baseBlock = NaturalBase(c);
            return ScatterBlock(c, baseBlock);
        }

        private ushort ScatterBlock(Cell c, ushort baseBlock)
        {
            // 只在草/石基底散布采集物:水/沙/城镇建筑/Boss 石墙都不长东西。
            if (baseBlock != BlockIds.Grass && baseBlock != BlockIds.Stone) return baseBlock;
            // 调试地形层:强制格不散布自然采集物(仅测试布置时命中)。
            if (_debugTerrain.Count != 0 && _debugTerrain.ContainsKey(PackCell(c))) return baseBlock;
            EnsureScatterCache();

            // 采集物散布:同格哈希一次加权抽取(0..9999),按基底分组;
            // 权重和 ≤ 10000,因此每种采集物出现概率 = weight / 10000(确定性纯函数)。
            // 群系自定义散布表优先(出现该键 = 用本表;否则继承全局)。
            ScatterTable scatter = _globalScatter!;
            if (_scatterByBiome.TryGetValue(BiomeAt(c), out ScatterTable? biomeTable))
                scatter = biomeTable;
            ScatterEntry[] table = baseBlock == BlockIds.Stone ? scatter.Stone : scatter.Grass;
            int total = baseBlock == BlockIds.Stone ? scatter.StoneTotal : scatter.GrassTotal;
            int density = ScatterDensityPct(c);
            if (total > 0 && table.Length > 0 && density > 0)
            {
                int roll = (int)(ScatterHash(_worldSeed, c, 0) % 10000UL);
                int threshold = Math.Min(10000, total * density / 100);
                if (roll < threshold)
                {
                    // 重标定到 0..total-1,避免低密度补丁偏向低权重条目。
                    int pick = (int)((long)roll * total / threshold);
                    int accum = 0;
                    for (int i = 0; i < table.Length; i++)
                    {
                        accum += table[i].Weight;
                        if (pick < accum) return table[i].Dto.TerrainId;
                    }
                }
            }
            return baseBlock;
        }

    }
}
