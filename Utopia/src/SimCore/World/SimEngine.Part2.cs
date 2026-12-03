using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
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
using DomainSurvival = SimCore.Domain.SurvivalCore;
using DomainWorld = SimCore.Domain.WorldCore;
using SimCore.Save;


namespace SimCore.World
{
    public sealed partial class SimEngine : ISaveSource
    {
        /// <summary>螺旋搜索可走格(环序固定);requireGrass 时跳过石基底格。未找到返回 (int.MinValue,int.MinValue)。</summary>
        private Cell SearchWalkable(Cell preferred, bool requireGrass)
        {
            if (IsWalkableSpawnCell(preferred, requireGrass)) return preferred;
            ChunkPos chunk = preferred.ToChunk();
            Cell origin = chunk.Origin();
            int maxRadius = ChunkPos.Size + 16; // 覆盖区块内最坏情况(对角 ~45 格)
            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue; // 只走当前环
                        var c = new Cell(preferred.X + dx, preferred.Y + dy);
                        if (c.X < origin.X || c.Y < origin.Y || c.X >= origin.X + ChunkPos.Size || c.Y >= origin.Y + ChunkPos.Size)
                            continue; // 留在已加载区块内
                        if (IsWalkableSpawnCell(c, requireGrass)) return c;
                    }
                }
            }
            return new Cell(int.MinValue, int.MinValue);
        }

        private bool IsWalkableSpawnCell(Cell c, bool requireGrass)
        {
            if (DomainWorld.WorldCore.IsBlocked(_worldCore.GetBlock(c))) return false;
            ushort baseBlock = _worldCore.NaturalBase(c);
            if (baseBlock == DomainWorld.BlockIds.Water) return false; // 出生/刷怪不落在水面
            if (requireGrass && baseBlock != DomainWorld.BlockIds.Grass) return false;
            return true;
        }

        // ==================== 存档(06 §6.5/6.6 对外 API) ====================

        /// <summary>
        /// 存档到槽位(1-5;成功返回 true)。玩家死亡/不存在时拒绝——避免写入无玩家的坏档
        /// (死亡态存档读档后无法继续游戏)。
        /// </summary>
        public bool SaveGame(int slot, SaveKind kind = SaveKind.Manual)
        {
            if (!Player.IsValid || !_entityCore.IsAlive(Player))
            {
                SimLog.Warn($"存档拒绝(slot {slot}):玩家未存活(死亡态不写档)");
                return false;
            }
            return _saveSystem.Save(slot, kind);
        }

        /// <summary>
        /// 读档(M1 全量):先校验/迁移读取(失败不破坏当前状态)→ 重置世界与域状态 →
        /// 各域重建 → 实体重编译/订阅重建 → 玩家与加载范围恢复。
        /// </summary>
        public bool LoadGame(int slot)
        {
            LastLoadError = null;
            if (!_saveSystem.TryRead(slot, out SaveReader reader))
            {
                LastLoadError = "存档不存在、校验失败或备份不可用";
                return false;
            }

            if (!TryGetValidReader(slot, reader, out SaveReader validReader)) return false;
            reader = validReader;
            if (!TryReadSavedSeed(reader, out ulong savedSeed)) return false;
            if (savedSeed != 0 && savedSeed != _worldSeed)
            {
                LastLoadError = $"存档种子 {savedSeed} 与当前世界 {_worldSeed} 不一致";
                SimLog.Error($"读档拒绝:存档种子 {savedSeed} 与当前世界 {_worldSeed} 不一致(需用存档种子重建引擎)");
                return false;
            }

            SaveReader emergency;
            try
            {
                emergency = _saveSystem.CaptureSnapshot();
            }
            catch (Exception ex)
            {
                LastLoadError = "读档前状态快照失败:" + ex.Message;
                SimLog.Error($"读档前快照失败,放弃读档:{ex.Message}");
                return false;
            }
            ResetForLoad();
            if (!_saveSystem.Apply(reader))
            {
                ResetForLoad();
                if (_saveSystem.Apply(emergency))
                {
                    FinishLoad();
                    LastLoadError = $"存档结构损坏,已回滚到读档前状态(slot {slot})";
                    SimLog.Error($"读档应用失败,已回滚到读档前状态(slot {slot})");
                }
                else
                {
                    LastLoadError = $"读档应用失败且回滚失败(slot {slot}),请重启或读取备份";
                    SimLog.Error($"读档应用失败且回滚失败(slot {slot}),请重启或读取备份");
                }
                return false;
            }
            FinishLoad();
            return true;
        }

        /// <summary>实体完整性预检失败(典型:死亡态坏档)→ 回退最近备份再试一次。</summary>
        private bool TryGetValidReader(int slot, SaveReader reader, out SaveReader valid)
        {
            valid = reader;
            bool ok;
            string error;
            try
            {
                ok = ValidateSaveForLoad(reader, out error);
            }
            catch (Exception ex)
            {
                LastLoadError = "存档预检异常:" + ex.Message;
                SimLog.Error($"读档预检异常:{ex.Message}");
                return false;
            }
            if (ok) return true;

            SimLog.Warn($"读档预检失败:{error};尝试回退最近备份");
            bool restoredOk = false;
            SaveReader restored = null!;
            try
            {
                restoredOk = _saveSystem.RestoreLatestBackup(slot)
                    && _saveSystem.TryRead(slot, out restored)
                    && ValidateSaveForLoad(restored, out _);
                if (restoredOk) valid = restored;
            }
            catch (Exception ex)
            {
                SimLog.Warn($"备份回退失败:{ex.Message}");
            }
            if (!restoredOk)
            {
                LastLoadError = error;
                SimLog.Error($"读档拒绝:{error}");
            }
            return restoredOk;
        }

        private bool TryReadSavedSeed(SaveReader reader, out ulong savedSeed)
        {
            savedSeed = 0;
            try
            {
                savedSeed = reader.Section("meta")?["world_seed"]?.GetValue<ulong>() ?? 0;
                return true;
            }
            catch (Exception ex)
            {
                LastLoadError = "存档 meta 损坏:" + ex.Message;
                SimLog.Error($"读档拒绝:meta 解析失败({ex.Message})");
                return false;
            }
        }

        /// <summary>读档收尾:实体重编译/订阅、玩家与加载范围、快照。</summary>
        private void FinishLoad()
        {
            _entityCore.FinalizeLoad();
            _questCore.EnsureBoard();
            RebuildDoorIndex(); // B3c:门是普通覆盖方块,读档后按覆盖层重建索引
            // 巢穴石墙是 OverlayBlock 的纯函数产物,不在 _overrides 里;跨种子读档时
            // 新引擎没跑过 StartNewGame,必须在这里重新定位,否则石墙消失。
            if (WorldContentEnabled)
            {
                Cell lair = LocateBossLair();
                if (lair.X != int.MaxValue) _worldCore.SetBossLair(lair);
            }
            _lastAutoSaveAttempt = _tick; // 读档后一个完整间隔才自动存档(不算成功存档)
            if (Player.IsValid && _world.Exists(Player) && _world.Has<CompPosition>(Player))
            {
                _worldCore.SetPlayer(Player);
                _itemCore.SetPlayer(Player);
                _entityCore.SetPlayer(Player);
                // 读档后重新施加难度玩家加成(经验/掉落),并接回成就玩家。
                _entityCore.ApplyPlayerDifficulty(Player, in _difficulty);
                _achievementCore.SetPlayer(Player);
                _worldCore.EnsureLoaded(_world.Get<CompPosition>(Player).Cell);
                _aiCore.SetPlayer(Player);
                // 城镇 NPC 暂不启用:读档后由 SimHost 移除旧档中的 NPC。
            }
            // B4a:机器格与待执行调度刻目标格所在区块必须可读——方块活塞/门读 GetBlock,
            // 未加载区块返回 Air,会让读档后的方块状态与延迟动作看似丢失。
            _autoCore.ForEachMachineCell(_worldCore.EnsureLoaded);
            // B4c2:仓廪格与搬运相邻格也要可读(信号/目标方块判定依赖 GetBlock)。
            foreach (Cell storageCell in _itemCore.StorageCells) _worldCore.EnsureLoaded(storageCell);
            EnsureScheduledTickCellsLoaded();
            // B2a:各域重建完成后自愈工作区(丢弃幽灵区/悬空绑定,释放过期名额)。
            _worldCore.ValidateWorkAreasAfterLoad();
            BuildSnapshot();
        }

        /// <summary>槽是否存在。</summary>
        public bool SaveExists(int slot) => _saveSystem.Exists(slot);

        /// <summary>删除存档槽(保留备份)。</summary>
        public bool DeleteSave(int slot) => _saveSystem.Delete(slot);

        /// <summary>存档槽摘要(种子/进度/版本;存档界面用)。</summary>
        public SimCore.Save.SaveSlotInfo GetSaveInfo(int slot) => _saveSystem.GetSlotInfo(slot);

        /// <summary>读取存档世界种子(表现层跨种子载入时重建引擎)。</summary>
        public bool TryGetSaveSeed(int slot, out ulong seed) => _saveSystem.TryGetWorldSeed(slot, out seed);

        /// <summary>
        /// 读档预检:版本/玩家实体完整性(不含种子,种子由表现层决定是否重建引擎)。
        /// </summary>
        private static bool ValidateSaveForLoad(SaveReader reader, out string error)
        {
            error = string.Empty;
            if (reader.Root["legacy_incomplete"]?.GetValue<bool>() == true)
            {
                error = "v1 旧存档数据不完整(缺少实体位置/种族),M1 不支持继续游玩";
                return false;
            }
            uint savedPlayer = reader.Section("meta")?["player"]?.GetValue<uint>() ?? 0;
            if (savedPlayer == 0 || !SaveContainsEntity(reader, savedPlayer))
            {
                error = "存档缺少玩家实体(可能是死亡态存档)";
                return false;
            }
            return true;
        }

        /// <summary>存档实体列表中是否存在指定 ID 的完整实体条目(v2)。</summary>
        private static bool SaveContainsEntity(SaveReader reader, uint entityId)
        {
            if (reader.Section("entities")?["list"] is not JsonArray list) return false;
            foreach (JsonNode? node in list)
            {
                if (node is not JsonObject e) continue;
                if (e["id"]?.GetValue<uint>() == entityId && e.ContainsKey("race")) return true;
            }
            return false;
        }

        /// <summary>启用自动存档(每 intervalTicks 一次;0 = 关闭)。</summary>
        public void EnableAutoSave(int slot, int intervalTicks = SimClock.TicksPerDay)
        {
            _autoSaveSlot = slot;
            _autoSaveInterval = intervalTicks;
            _lastAutoSaveAttempt = _tick;
        }

        /// <summary>最近一次自动存档 tick(0 = 从未)。</summary>
        public ulong LastAutoSaveTick => _lastAutoSaveTick;

        /// <summary>最近一次读档失败原因(表现层 toast 展示;成功读档清空)。</summary>
        public string? LastLoadError { get; private set; }

        /// <summary>重置全部域状态(读档重建前;保留 ContentDB/archetype/事件订阅装配)。</summary>
        private void ResetForLoad()
        {
            _commands.Clear();
            _arena.Reset();
            _world.Clear();
            _entityCore.ResetForLoad();
            _worldCore.ResetForLoad();
            _combatCore.ResetForLoad();
            _aiCore.ResetForLoad();
            _autoCore.ResetForLoad();
            _appearanceCore.Reset();
            _scheduledTicks.Clear();
            _doorCells.Clear();
            Player = default;
            Monster = default;
            _respawnCell = default;
            _tick = 0;
        }

        /// <summary>meta 分节(M1):tick / 世界种子 / 玩家 / 被动随机流状态。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("meta");
            s["tick"] = _tick;
            s["world_seed"] = _worldSeed;
            s["player"] = Player.Value;
            s["respawn"] = new JsonObject { ["x"] = _respawnCell.X, ["y"] = _respawnCell.Y };
            (ulong s0, ulong s1) = _passiveRng.State;
            s["passive_rng"] = new JsonObject { ["s0"] = s0, ["s1"] = s1 };
            s["difficulty"] = string.IsNullOrEmpty(_difficultyDto.StringId)
                ? _content.DefaultDifficulty.StringId : _difficultyDto.StringId;
            WriteScheduledTicks(w); // B3a:延迟调度刻(独立分节,旧档缺失 = 空队列)
        }

        /// <summary>读回 meta(最早应用;实体重建依赖 tick)。</summary>
        public void LoadSave(SaveReader r)
        {
            LoadScheduledTicks(r); // B3a:调度刻按绝对到期 tick 原样恢复,与 meta 先后无关
            JsonObject? s = r.Section("meta");
            if (s == null) return;
            _tick = s["tick"]?.GetValue<ulong>() ?? 0;
            Player = new EntityId(s["player"]?.GetValue<uint>() ?? 0);
            if (s["respawn"] is JsonObject respawn)
                _respawnCell = new Cell(respawn["x"]?.GetValue<int>() ?? 0, respawn["y"]?.GetValue<int>() ?? 0);

            // 难度:缺字段回退困难,未知 ID 回退困难(SimLog.Warn);随后注入各域。
            string diffId = s["difficulty"]?.GetValue<string>() ?? "difficulty:hard";
            ApplyDifficulty(diffId);
            InjectDifficulty(Player);

            ulong savedSeed = s["world_seed"]?.GetValue<ulong>() ?? _worldSeed;
            if (savedSeed != _worldSeed)
                SimLog.Warn($"读档:存档种子 {savedSeed} 与当前引擎种子 {_worldSeed} 不一致(地形将不匹配)");
            if (s["passive_rng"] is JsonObject rng)
            {
                _passiveRng = RngStream.FromState(
                    rng["s0"]?.GetValue<ulong>() ?? 0,
                    rng["s1"]?.GetValue<ulong>() ?? 0);
            }
        }

        // ==================== 主循环 ====================

        /// <summary>入队命令(C1;玩家与 AI 共用,01 §1.5)。入队不校验,消费时校验。</summary>
        public void EnqueueCommand(in SimCommand command)
        {
            _commands.Add(command);
        }

        /// <summary>
        /// 推进一个 tick(30Hz 固定步长,02 §2.8 系统顺序 1-11)。
        /// </summary>
        public void Tick()
        {
            _arena.Reset();
            _entityCore.BeginTick(_tick);
            _combatCore.BeginTick(_tick);
            _itemCore.BeginTick(_tick);
            _survivalCore.BeginTick(_tick);
            _gatheringCore.BeginTick(_tick);
            _farmCore.BeginTick(_tick);
            _breedCore.BeginTick(_tick);
            _economyCore.BeginTick(_tick);
            _moralityCore.BeginTick(_tick);
            _aiCore.BeginTick(_tick);
            _autoCore.BeginTick(_tick);
            _autoCore.SetPlayer(Player);
            _questCore.BeginTick(_tick);

            // 1. 消费 C1 命令(tick 开始统一消费,01 §1.4)
            DrainCommands();

            // 2-11. 域模块 tick(固定顺序,02 §2.8)
            _worldCore.Tick(_tick);        // 顺位 1:区块加载 → 移动 → 日历 → 回收
            _survivalCore.Tick();          // 顺位 2:生存压力
            _gatheringCore.Tick();         // 顺位 3:采集物再生(v0.3)
            _aiCore.Tick();                // 顺位 4:AI 效用决策
            _combatCore.Tick();            // 顺位 5:投射物 → 平 A
            _farmCore.Tick();              // 顺位 6:作物生长
            _breedCore.Tick();             // 顺位 7:孵化/驯服度
            _autoCore.Tick();              // 顺位 8:机器加工
            TickBlockActuators();          // B3c:门等方块执行件(跨边界经调度刻延迟 1 tick)
            TickPistonBlockActuators();    // B4a:方块活塞移动意图 → 调度刻(延迟 1 tick)
            TickContainerHaul();           // B4c2:信号驱动仓廪互联搬运 → 调度刻(延迟 1 tick)
            _economyCore.Tick();           // 顺位 9:撮合/物价
            _moralityCore.Tick();          // 顺位 10:道德衰减
            _questCore.Tick();             // 顺位 11:任务完成判定
            _achievementCore.Tick();       // 顺位 12:成就 reach 判定(M5)

            // 周期型触发点扫描(T-06:on_tick/on_move,K=10)
            _dispatcher.PeriodicScan(_tick, _entityCore, ref _passiveRng, _sink);

            // TickEnd(0x001):EntityCore 状态收敛与回收 → 快照产出信号(02 §2.8)
            _bus.Publish(SimEvent.Broadcast(EventIds.TickEnd, default, default, Fp32.Zero, 0));

            // tick 安全点(深度 0):冲刷 0x168 转移事实(含合成/掉落/建造链)
            _itemCore.FlushPendingTransfers();

            // C2 快照产出
            BuildSnapshot();

            _tick++;

            // B3a:tick 边界执行到期调度刻(预算 256,超出顺延;效果对下一 tick 域系统可见)
            DrainScheduledTicks();

            // 自动存档(每游戏日;存档在 tick 边界发生,状态静止)
            if (_autoSaveSlot >= 1 && _autoSaveInterval > 0
                && _tick - _lastAutoSaveAttempt >= (ulong)_autoSaveInterval)
            {
                _lastAutoSaveAttempt = _tick;
                if (!Player.IsValid || !_entityCore.IsAlive(Player))
                {
                    SimLog.Debug("自动存档跳过:玩家死亡/不存在");
                }
                else if (_saveSystem.Save(_autoSaveSlot, SaveKind.Auto))
                {
                    _lastAutoSaveTick = _tick;
                }
                else
                {
                    SimLog.Warn($"自动存档失败(slot {_autoSaveSlot})");
                }
            }
        }

        /// <summary>触发点派发转发:事实事件 → TriggerDispatcher.Dispatch(03 §3.8)。</summary>
        private void OnTriggerDispatch(in SimEvent ev)
        {
            _dispatcher.Dispatch(in ev, ref _passiveRng, _sink, _entityCore);
        }

        /// <summary>玩家死亡:清掉移动路径,避免尸体沿旧路径继续滑行(复活/掉落由 ItemCore 处理)。</summary>
        private void OnEntityDied(in SimEvent ev)
        {
            if (ev.Target.IsValid && ev.Target == Player) _worldCore.OnStopMove(Player);
        }

        /// <summary>C1 命令路由(01 §1.5 命令类型表;非法命令由域模块校验丢弃)。</summary>
        private void DrainCommands()
        {
            for (int i = 0; i < _commands.Count; i++)
            {
                SimCommand cmd = _commands[i];
                if (RouteMovement(cmd)) continue;
                if (RouteWorldItem(cmd)) continue;
                if (RouteDecor(cmd)) continue;
                if (RouteInteract(cmd)) continue;
                if (RouteFarm(cmd)) continue;
                if (RouteQuestSquad(cmd)) continue;
                if (RouteMachine(cmd)) continue;
                SimLog.Debug($"未实现命令:cmd{cmd.Type}({cmd.Actor})");
            }
            _commands.Clear();
        }

        private bool RouteMovement(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.MoveTo:
                    _worldCore.OnMoveTo(cmd.Actor, new Cell(cmd.A, cmd.B));
                    return true;
                case CommandIds.StopMove:
                    _worldCore.OnStopMove(cmd.Actor);
                    return true;
                case CommandIds.CastSkill:
                    _combatCore.OnCastSkillCommand(cmd.Actor, cmd.A, cmd.B);
                    return true;
                case CommandIds.BasicAttack:
                    _combatCore.OnBasicAttackCommand(cmd.Actor, new EntityId((uint)cmd.A));
                    return true;
                case CommandIds.BasicAttackNow:
                    _combatCore.OnBasicAttackNowCommand(cmd.Actor, new EntityId((uint)cmd.A));
                    return true;
                case CommandIds.StopAttack:
                    _combatCore.OnStopAttackCommand(cmd.Actor);
                    return true;
                case CommandIds.DodgeRoll:
                    RouteDodge(cmd);
                    return true;
                default:
                    return false;
            }
        }

        private bool RouteWorldItem(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.PlaceBlock: RoutePlaceBlock(cmd); return true;
                case CommandIds.RemoveBlock: RouteRemoveBlock(cmd); return true;
                case CommandIds.UseItem: RouteUseItem(cmd); return true;
                case CommandIds.DropItem: RouteDropItem(cmd); return true;
                case CommandIds.Equip: RouteEquip(cmd); return true;
                case CommandIds.Unequip: RouteUnequip(cmd); return true;
                case CommandIds.Craft: RouteCraft(cmd); return true;
                default: return false;
            }
        }

        private bool RouteInteract(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.BreedRequest: RouteBreed(cmd); return true;
                case CommandIds.TameAttempt: RouteTame(cmd); return true;
                case CommandIds.TalkTo: RouteTalkTo(cmd); return true;
                case CommandIds.TradeAction: RouteTrade(cmd); return true;
                case CommandIds.TradeAtTown: RouteTradeAtTown(cmd); return true;
                case CommandIds.TradeAtTownQuality: RouteTradeAtTownQuality(cmd); return true;
                case CommandIds.EatDrink: RouteEatDrink(cmd); return true;
                case CommandIds.Gather: RouteGather(cmd); return true;
                default: return false;
            }
        }

        private bool RouteFarm(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.Plant: RoutePlant(cmd); return true;
                case CommandIds.Harvest: RouteHarvest(cmd); return true;
                case CommandIds.Water: RouteWater(cmd); return true;
                case CommandIds.CropCross: RouteCropCross(cmd); return true;
                case CommandIds.Fertilize: RouteFertilize(cmd); return true;
                case CommandIds.Pesticide: RoutePesticide(cmd); return true;
                default: return false;
            }
        }

        private bool RouteQuestSquad(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.QuestChoice: RouteQuestChoice(cmd); return true;
                case CommandIds.QuestAccept: RouteQuestAccept(cmd); return true;
                case CommandIds.SquadOrder: RouteSquadOrder(cmd); return true;
                case CommandIds.SquadOrderCell: RouteSquadOrderCell(cmd); return true;
                default: return false;
            }
        }

        private bool RouteMachine(in SimCommand cmd)
        {
            switch (cmd.Type)
            {
                case CommandIds.MachinePlace: RouteMachinePlace(cmd); return true;
                case CommandIds.MachineRemove: RouteMachineRemove(cmd); return true;
                case CommandIds.MachineInsert: RouteMachineIo(cmd, EventIds.MachineInsertRequest); return true;
                case CommandIds.MachineExtract: RouteMachineIo(cmd, EventIds.MachineExtractRequest); return true;
                case CommandIds.MachineConnect: RouteMachineConnect(cmd); return true;
                case CommandIds.MachineToggle: RouteMachineToggle(cmd); return true;
                case CommandIds.AssignTask: RouteAssignTask(cmd); return true;
                default: return false;
            }
        }

        // ==================== 命令路由辅助(意图 → 事件请求,01 §1.5 编码) ====================

        private void RoutePlaceBlock(in SimCommand cmd)
        {
            var payload = new DomainWorld.BlockChangePayload(new Cell(cmd.A, cmd.B),
                (ushort)cmd.Payload, DomainWorld.BlockActions.Place, cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteRemoveBlock(in SimCommand cmd)
        {
            var cell = new Cell(cmd.A, cmd.B);
            ushort tool = (ushort)cmd.Payload;
            // 拆除玩家方块消耗所选工具耐久(仅覆盖格;与采集同一 0x16D 链路)。
            if (tool != 0 && _content.TryGetItem(tool, out ItemDto toolDto) && toolDto.Durability > 0
                && _worldCore.TryGetOverride(cell, out ushort over) && over != DomainWorld.BlockIds.Air)
            {
                var wear = new DurabilityWearPayload(tool, 1);
                uint wh = _arena.Alloc(wear);
                _bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, cmd.Actor, cmd.Actor,
                    Fp32.Zero, wh));
            }
            var payload = new DomainWorld.BlockChangePayload(cell,
                0, DomainWorld.BlockActions.Remove, cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteUseItem(in SimCommand cmd)
        {
            // 使用物品(M1):书本 → 0x163(book 途径);装备 → 0x162;消耗品 → 0x130
            ushort itemId = (ushort)cmd.A;
            if (!_content.TryGetItem(itemId, out ItemDto item))
            {
                SimLog.Debug($"cmd{CommandIds.UseItem}:物品 {itemId} 不存在");
                return;
            }

            // 书本:knowledge_req 指向要解锁的知识,且不是食物/药物
            if (item.KnowledgeReq != 0
                && (item.Tags & (ItemTags.Edible | ItemTags.Drinkable | ItemTags.Medicine)) == 0)
            {
                var knowledge = new DomainItem.KnowledgePayload(item.KnowledgeReq, DomainItem.KnowledgeSources.Book);
                uint kh = _arena.Alloc(knowledge);
                _bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, cmd.Actor, cmd.Actor, Fp32.Zero, kh));
                return;
            }

            if (item.MainCategory == ItemCategory.Equipment)
            {
                var equip = new DomainItem.EquipPayload(itemId, item.EquipSlot);
                uint eh = _arena.Alloc(equip);
                _bus.Publish(SimEvent.Directed(EventIds.EquipRequest, cmd.Actor, cmd.Actor, Fp32.Zero, eh));
                return;
            }

            byte kind = (item.Tags & ItemTags.Edible) != 0 ? DomainSurvival.ConsumeKinds.Food
                : (item.Tags & ItemTags.Drinkable) != 0 ? DomainSurvival.ConsumeKinds.Drink
                : (item.Tags & ItemTags.Medicine) != 0 ? DomainSurvival.ConsumeKinds.Medicine
                : (byte)0xFF;
            if (kind != 0xFF)
            {
                var payload = new DomainSurvival.ConsumePayload(itemId, kind);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Directed(EventIds.ConsumeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
                return;
            }
            SimLog.Debug($"cmd{CommandIds.UseItem}:物品 {itemId} 无使用语义");
        }

        private void RouteDropItem(in SimCommand cmd)
        {
            var payload = new DomainItem.TransferPayload(cmd.Actor, default, (ushort)cmd.A, cmd.B, DomainItem.TransferReasons.Drop);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteEquip(in SimCommand cmd)
        {
            ushort itemId = (ushort)cmd.A;
            if (!_content.TryGetItem(itemId, out ItemDto item))
            {
                SimLog.Debug($"cmd{CommandIds.Equip}:物品 {itemId} 不存在");
                return;
            }
            var payload = new DomainItem.EquipPayload(itemId, item.EquipSlot);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.EquipRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteCraft(in SimCommand cmd)
        {
            var payload = new DomainItem.CraftPayload((ushort)cmd.A, Math.Max(1, cmd.B));
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.CraftRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteBreed(in SimCommand cmd)
        {
            var payload = new DomainBreed.BreedPayload(new EntityId((uint)cmd.A), new EntityId((uint)cmd.B), cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.BreedRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteTame(in SimCommand cmd)
        {
            var payload = new DomainBreed.TamePayload(new EntityId((uint)cmd.A), (ushort)cmd.B);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TameAttemptRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteTrade(in SimCommand cmd)
        {
            // M2:A=物品,B=数量,payload=方向(0 买 / 1 卖);旧编码默认买
            byte kind = (byte)(cmd.Payload & 1);
            var payload = new DomainEconomy.TradePayload(1, (ushort)cmd.A, Math.Max(1, cmd.B), kind);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TradeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        /// <summary>C1 TradeAtTown(M4):指定城镇买卖;payload = 数量低 24 位 + 方向高 8 位。</summary>
        private void RouteTradeAtTown(in SimCommand cmd)
        {
            int qty = (int)(cmd.Payload & 0xFFFFFFu);
            if (qty <= 0) return;
            byte kind = (byte)(cmd.Payload >> 24);
            var payload = new DomainEconomy.TradePayload((uint)cmd.A, (ushort)cmd.B, qty, kind);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TradeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        /// <summary>C1 TradeAtTownQuality(种田 v2):数量低 20 位 + 方向 bit20 + 品质 bit24-25。</summary>
        private void RouteTradeAtTownQuality(in SimCommand cmd)
        {
            int qty = (int)(cmd.Payload & 0xFFFFFu);
            if (qty <= 0) return;
            byte kind = (byte)((cmd.Payload >> 20) & 1);
            byte quality = (byte)((cmd.Payload >> 24) & 3);
            var payload = new DomainEconomy.TradePayload((uint)cmd.A, (ushort)cmd.B, qty, kind, quality);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TradeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteMachinePlace(in SimCommand cmd)
        {
            ushort machineRef = (ushort)(cmd.Payload & 0xFFFF);
            byte rot = (byte)((cmd.Payload >> 16) & 3);
            var payload = new DomainAuto.MachinePlacePayload(machineRef, new Cell(cmd.A, cmd.B), rot);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.MachinePlaceRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteMachineRemove(in SimCommand cmd)
        {
            uint machineId = _autoCore.MachineIdAtCell(new Cell(cmd.A, cmd.B));
            if (machineId == 0) machineId = (uint)cmd.Payload;
            if (machineId == 0) return;
            var payload = new DomainAuto.MachineRemovePayload(machineId);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.MachineRemoveRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteMachineIo(in SimCommand cmd, ushort requestId)
        {
            var payload = new DomainAuto.MachineIoPayload((uint)cmd.A, (ushort)cmd.B, Math.Max(1, (int)cmd.Payload));
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(requestId, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteMachineConnect(in SimCommand cmd)
        {
            var payload = new DomainAuto.NetworkConnectPayload((uint)cmd.A, (uint)cmd.B, (byte)cmd.Payload);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.NetworkConnectRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteMachineToggle(in SimCommand cmd)
        {
            var payload = new DomainAuto.MachineTogglePayload((uint)cmd.A);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.MachineToggleRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteAssignTask(in SimCommand cmd)
        {
            // B2b-1:显式派令优先级延后到 B2b-1c——当前玩家指令与自主采集同优先级。
            var payload = new DomainAi.TaskAssignPayload((ushort)cmd.B, new EntityId(cmd.Payload),
                cmd.Actor);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.TaskAssignRequest, new EntityId((uint)cmd.A), cmd.Actor, Fp32.Zero, h));
        }

        private void RouteSquadOrder(in SimCommand cmd)
        {
            var payload = new DomainAi.SquadOrderPayload((byte)cmd.A, new EntityId((uint)cmd.B));
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.SquadOrderRequest, new EntityId((uint)cmd.Payload), cmd.Actor, Fp32.Zero, h));
        }

        /// <summary>C1 SquadOrderCell(M4):移动到任意目标格(无需目标实体)。</summary>
        private void RouteSquadOrderCell(in SimCommand cmd)
        {
            var payload = new DomainAi.SquadOrderPayload(3, default,
                new Cell(cmd.A, cmd.B), hasTargetCell: true);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.SquadOrderRequest,
                new EntityId((uint)cmd.Payload), cmd.Actor, Fp32.Zero, h));
        }

    }
}
