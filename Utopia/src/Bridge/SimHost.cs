using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameCore.World;
using Godot;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.Domain.AutoCore;
using SimCore.Domain.BreedCore;
using SimCore.Domain.CombatCore;
using SimCore.Domain.EconomyCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.MoralityCore;
using SimCore.Domain.QuestCore;
using SimCore.Domain.SurvivalCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.Save;
using SimCore.Save.Sqlite;
using SimCore.World;

namespace Utopia.Bridge
{
    /// <summary>
    /// C#↔GDScript 宿主桥(技术设计 07 §7.2):表现层是 GDScript,只有 SimCore 宿主与
    /// SDF 工作线程留在 C#。所有 API 以 snake_case 暴露给 GDScript,只使用 Godot 可封送类型
    /// (int/float/Vector2I/PackedInt32Array/PackedByteArray/Dictionary/JSON 字符串)。
    ///
    /// 职责:引擎生命周期、30Hz 累积器、快照双缓冲、C3 事件 JSON、只读查询、C1 命令、
    /// 存档(含种子重建)、SDF 任务提交/回投。表现状态(HUD/相机/特效/音频)全部在 GDScript。
    /// </summary>
    public partial class SimHost : Node
    {
        // ==================== 常量 ====================

        public const int EventHit = 0;
        public const int EventDeath = 1;
        public const int EventSpawn = 2;
        public const int EventLevelUp = 3;
        public const int EventSkillCast = 4;
        public const int EventLootDropped = 5;
        public const int EventItemTransferred = 6;
        public const int EventGathered = 7;
        public const int EventTerrainChanged = 8;
        public const int EventBlockChanged = 9;
        public const int EventPhaseChanged = 10;
        public const int EventProjectileHit = 11;
        public const int EventNeedCritical = 12;
        public const int EventSeasonChanged = 13;
        public const int EventWeatherChanged = 14;
        public const int EventTamed = 15;
        public const int EventKnowledgeUnlocked = 16;
        public const int EventCrafted = 17;
        public const int EventEquipped = 18;
        // M2:农业/繁殖/任务/道德/经济
        public const int EventCropPlanted = 19;
        public const int EventCropGrown = 20;
        public const int EventCropHarvested = 21;
        public const int EventCropPest = 22;
        public const int EventCropCrossed = 23;
        public const int EventEggLaid = 24;
        public const int EventEggHatched = 25;
        public const int EventQuestAccepted = 26;
        public const int EventQuestProgressed = 27;
        public const int EventQuestCompleted = 28;
        public const int EventRewardGranted = 29;
        public const int EventQuestBoardUpdated = 30;
        public const int EventMoralityChanged = 31;
        public const int EventTradeCompleted = 32;
        // M3:自动化/小队
        public const int EventMachineState = 33;
        public const int EventMachineRemoved = 34;
        public const int EventItemThroughPipe = 35;
        public const int EventTaskCompleted = 36;
        public const int EventNetworkChanged = 37;
        // M4
        public const int EventMutationCured = 38;
        public const int EventFertilized = 39;
        public const int EventPesticideApplied = 40;
        // M5:成就解锁(0x1D1)
        public const int EventAchievementUnlocked = 41;
        // 种田 v2
        public const int EventCropWithered = 42;
        public const int EventCropRegrown = 43;
        // B2b:队友生产失败(0x19A;缺工具/等级不足/走不到)
        public const int EventWorkFailed = 44;

        public const int TransferPickup = 0;
        public const int TransferConsume = 1;
        public const int TransferDrop = 2;
        public const int TransferTrade = 3;
        public const int TransferCraft = 4;
        public const int TransferReward = 5;
        public const int TransferGather = 6;
        public const int TransferMachine = 7;

        private const float SimStep = 1f / 30f;
        private const int MaxCatchUp = 5;
        /// <summary>睡眠快进:每帧最多推进的 tick 数(36000 tick/日 → 约 1.5 秒跑完一夜)。</summary>
        private const int SleepTicksPerFrame = 600;

        // ==================== 状态 ====================

        private SimEngine? _engine;
        private SdfJobSystem? _sdf;
        private string _dataDir = string.Empty;
        private string _saveRoot = string.Empty;
        private ulong _seed = 20261023;
        private int _worldVersion;
        private string _worldReason = string.Empty;
        private string _fatalError = string.Empty;
        private string _eventsJson = "[]";

        private float _acc;
        private double _alpha;
        private bool _simPaused;
        private bool _sleepFast;

        /// <summary>当前档难度句柄(0 = 尚未开档;开档/读档成功后写入,restart 沿用)。</summary>
        private int _difficultyRef;

        private readonly List<Ev> _events = new List<Ev>(64);
        private readonly SnapshotFrame _prev = new SnapshotFrame();
        private readonly SnapshotFrame _cur = new SnapshotFrame();

        private readonly struct Ev
        {
            public readonly int Kind;
            public readonly uint S;
            public readonly uint T;
            public readonly int X;
            public readonly int Y;
            public readonly int Item;
            public readonly int Qty;
            public readonly int Value;
            public readonly bool Crit;
            public readonly int Extra;

            public Ev(int kind, uint s, uint t, int x, int y, int item, int qty, int value, bool crit, int extra)
            {
                Kind = kind; S = s; T = t; X = x; Y = y;
                Item = item; Qty = qty; Value = value; Crit = crit; Extra = extra;
            }
        }

        private sealed class SnapshotFrame
        {
            public int Count;
            public int[] Ids = Array.Empty<int>();
            public int[] Pos = Array.Empty<int>();
            public int[] HpMp = Array.Empty<int>();
            public int[] StatHash = Array.Empty<int>();
            public int[] Flags = Array.Empty<int>();
            public int[] Anim = Array.Empty<int>();

            public void CopyFrom(SimSnapshot snap)
            {
                Count = snap.Count;
                Ensure(Count);
                if (Count == 0) return;
                Array.Copy(snap.Ids, Ids, Count);
                Array.Copy(snap.Pos, Pos, Count * 2);
                Array.Copy(snap.HpMp, HpMp, Count * 2);
                Array.Copy(snap.StatHash, StatHash, Count);
                Array.Copy(snap.Flags, Flags, Count);
                Array.Copy(snap.Anim, Anim, Count);
            }

            public void CopyFromFrame(SnapshotFrame other)
            {
                Count = other.Count;
                Ensure(Count);
                if (Count == 0) return;
                Array.Copy(other.Ids, Ids, Count);
                Array.Copy(other.Pos, Pos, Count * 2);
                Array.Copy(other.HpMp, HpMp, Count * 2);
                Array.Copy(other.StatHash, StatHash, Count);
                Array.Copy(other.Flags, Flags, Count);
                Array.Copy(other.Anim, Anim, Count);
            }

            public int IndexOf(int id)
            {
                for (int i = 0; i < Count; i++)
                    if (Ids[i] == id) return i;
                return -1;
            }

            private void Ensure(int count)
            {
                if (Ids.Length >= count) return;
                int next = Math.Max(count, Math.Max(8, Ids.Length * 2));
                Ids = new int[next];
                Pos = new int[next * 2];
                HpMp = new int[next * 2];
                StatHash = new int[next];
                Flags = new int[next];
                Anim = new int[next];
            }
        }

        // ==================== 生命周期 ====================

        public override void _EnterTree() => ProcessPriority = -100;

        public override void _Ready()
        {
            _dataDir = ProjectSettings.GlobalizePath("res://data");
            _saveRoot = ProjectSettings.GlobalizePath("user://saves");
            try { Directory.CreateDirectory(_saveRoot); }
            catch (Exception ex) { GD.PushWarning("创建存档目录失败: " + ex.Message); }
        }

        /// <summary>创建引擎(GDScript Main 在 AddChild 后调用)。返回是否成功。</summary>
        public bool create(int seed)
        {
            _seed = (ulong)(long)seed;
            return CreateEngine(_seed, out _);
        }

        private bool CreateEngine(ulong seed, out string error)
        {
            error = string.Empty;
            _fatalError = string.Empty; // 成功重试后不能继续返回上一次的过期致命错误
            try
            {
                _sdf?.Dispose();
                _sdf = new SdfJobSystem();
                var backend = new CompositeSaveBackend(
                    new SqliteSaveBackend(_saveRoot), new JsonFileBackend(_saveRoot));
                _engine = SimEngine.Create(_dataDir, seed, _saveRoot, backend);
                _engine.SetNaturalSpawnsEnabled(true);
                _engine.WorldContentEnabled = true; // M5:城镇建筑/NPC/Boss 巢穴
                _engine.AchievementsEnabled = true;  // M5:成就
                _engine.EnableAutoSave(2, SimClock.TicksPerDay / 2);
                SubscribeAll();
                _events.Clear();
                _eventsJson = "[]";
                return true;
            }
            catch (Exception ex)
            {
                _fatalError = ex.Message;
                error = ex.Message;
                // 保留旧 _engine:调用方(create/restart/load)决定是否回滚,不能在这里直接丢弃。
                return false;
            }
        }

        /// <summary>开新档(默认 human + farmer;初始物资由 GDScript 发放)。</summary>
        public bool start_new_game() => start_new_game_with(0, 0);

        /// <summary>
        /// 开新档并采用主菜单选择的种族/职业(句柄 0 = 默认)。
        /// 数据里 player_selectable=false 的种族/职业不允许玩家开局选择,回退默认。
        /// difficultyRef 0 = 默认困难;若难度限制出身且 race/class = 0,选第一个合法项;
        /// 显式传入但被难度禁止的出身返回 false(_fatalError)。
        /// </summary>
        public bool start_new_game_with(int raceRef, int classRef, int spriteRef = 0,
            int passiveA = 0, int passiveB = 0, int difficultyRef = 0)
        {
            if (_engine == null) return false;
            _fatalError = string.Empty;

            ushort diffHandle = difficultyRef != 0
                ? (ushort)difficultyRef : _engine.Content.DefaultDifficultyId;
            if (!_engine.Content.TryGetDifficulty(diffHandle, out DifficultyDto diff))
            {
                _fatalError = $"难度句柄 {difficultyRef} 不存在";
                return false;
            }

            // 出身解析与难度门槛(经 DifficultyGate 统一判断)。
            if (!ResolveRace(raceRef, diff, out ushort race)) return false;
            if (!ResolveClass(classRef, diff, out ushort cls)) return false;

            try
            {
                // 测试怪物放到出生保护区块之外,出生区块保持无怪。
                _engine.StartNewGame(new Cell(0, 0), new Cell(36, 0), race, cls, (ushort)spriteRef, diffHandle);
            }
            catch (Exception ex)
            {
                _fatalError = ex.Message;
                GD.PushError("开档失败: " + ex.Message);
                return false;
            }
            // 开档额外被动(主菜单"随机 10 选 2"):走 0x103,已持有会被静默去重
            GrantChosenPassive((uint)passiveA);
            GrantChosenPassive((uint)passiveB);

            _difficultyRef = diffHandle;

            // 城镇 NPC/Boss 已由 SimEngine.StartNewGame 按数据生成;这里不再重复刷 Boss。
            _prev.CopyFrom(_engine.Snapshot);
            _cur.CopyFrom(_engine.Snapshot);
            _worldVersion++;
            _worldReason = "new";
            _events.Clear();
            return true;
        }

        /// <summary>开档额外被动:句柄不存在/为 0 时忽略(去重由 EntityCore 负责)。</summary>
        private void GrantChosenPassive(uint passiveRef)
        {
            if (_engine == null || passiveRef == 0) return;
            if (!_engine.Content.TryGetPassive(passiveRef, out _)) return;
            _engine.GrantPassive(_engine.Player, passiveRef);
        }

        /// <summary>重开:种子 +1,重建引擎(可带主菜单选择)。</summary>
        public bool restart() => restart_with(0, 0);

        /// <summary>重开并采用所选种族/职业/额外被动;difficultyRef 0 时沿用上次难度。</summary>
        public bool restart_with(int raceRef, int classRef, int spriteRef = 0,
            int passiveA = 0, int passiveB = 0, int difficultyRef = 0)
        {
            SimEngine? oldEngine = _engine;
            ulong oldSeed = _seed;
            _seed++;
            if (!CreateEngine(_seed, out _))
            {
                _seed = oldSeed;
                if (oldEngine != null) RestoreAfterFailedCrossSeedLoad(oldEngine, oldSeed);
                return false;
            }
            int diff = difficultyRef != 0 ? difficultyRef : _difficultyRef; // 0 优先沿用,避免噩梦档被悄悄重置
            if (!start_new_game_with(raceRef, classRef, spriteRef, passiveA, passiveB, diff))
            {
                _seed = oldSeed;
                if (oldEngine != null) RestoreAfterFailedCrossSeedLoad(oldEngine, oldSeed);
                return false;
            }
            _worldReason = "restart";
            return true;
        }

        /// <summary>
        /// 跨种子读档失败时恢复旧引擎:CreateEngine 只替换 _engine,旧引擎对象仍完整;
        /// 旧事件总线订阅仍在,无需重新 SubscribeAll。避免损坏槽把当前进度直接吞掉。
        /// </summary>
        private void RestoreAfterFailedCrossSeedLoad(SimEngine oldEngine, ulong oldSeed)
        {
            _seed = oldSeed;
            _engine = oldEngine;
            _sdf?.Dispose();
            _sdf = new SdfJobSystem();
            _events.Clear();
            _eventsJson = "[]";
            _difficultyRef = oldEngine.DifficultyId;
            _prev.CopyFrom(oldEngine.Snapshot);
            _cur.CopyFrom(oldEngine.Snapshot);
            _worldVersion++;
            _worldReason = "load_failed_restore";
            GD.PushWarning("跨种子读档失败,已恢复读档前的世界(当前进度未丢失)");
        }

        /// <summary>玩家复活（死亡后 Enter）：回复活点并回满状态，不改种子/不重开世界。</summary>
        public bool respawn_player()
        {
            if (_engine == null) return false;
            if (!_engine.RespawnPlayer()) return false;
            _prev.CopyFrom(_engine.Snapshot);
            _cur.CopyFrom(_engine.Snapshot);
            _worldVersion++;
            _worldReason = "respawn";
            _events.Clear();
            return true;
        }

        /// <summary>读档(含跨种子重建引擎)。</summary>
        public bool load_slot(int slot)
        {
            if (_engine == null) return false;
            bool seedChanged = _engine.TryGetSaveSeed(slot, out ulong savedSeed) && savedSeed != _seed;
            SimEngine? oldEngine = seedChanged ? _engine : null;
            ulong oldSeed = _seed;
            if (seedChanged)
            {
                GD.Print($"[Load] slot={slot} 种子切换 {_seed} -> {savedSeed}");
                _seed = savedSeed;
                if (!CreateEngine(_seed, out _))
                {
                    GD.PushError("按存档种子重建引擎失败");
                    RestoreAfterFailedCrossSeedLoad(oldEngine!, oldSeed);
                    return false;
                }
            }

            bool ok = _engine.LoadGame(slot);
            if (!ok && seedChanged)
            {
                RestoreAfterFailedCrossSeedLoad(oldEngine!, oldSeed);
                return false;
            }
            // M5:读档保留存档中的城镇 NPC(含库存/装备/知识);仅在缺失时补生成。
            if (ok) _engine.EnsureTownNpcs();
            GD.Print($"[Load] slot={slot} ok={ok} tick={_engine.TickCount} player={_engine.Player} cell={PlayerCell}");
            if (ok)
            {
                _difficultyRef = _engine.DifficultyId;
                _prev.CopyFrom(_engine.Snapshot);
                _cur.CopyFrom(_engine.Snapshot);
                _worldVersion++;
                _worldReason = "load";
                _events.Clear();
            }
            return ok;
        }

        public bool save_slot(int slot)
        {
            if (_engine == null) return false;
            bool ok = _engine.SaveGame(slot);
            GD.Print($"[Save] slot={slot} ok={ok} tick={_engine.TickCount}");
            return ok;
        }

        public bool save_exists(int slot) => _engine?.SaveExists(slot) ?? false;

        /// <summary>删除存档槽(保留备份)。</summary>
        public bool delete_slot(int slot)
        {
            if (_engine == null) return false;
            bool ok = _engine.DeleteSave(slot);
            GD.Print($"[Save] delete slot={slot} ok={ok}");
            return ok;
        }

        /// <summary>5 个存档槽摘要(存档界面用):slot/exists/valid/seed/tick/day/version/auto。</summary>
        public string get_save_slots_json()
        {
            var arr = new JsonArray();
            for (int slot = 1; slot <= 5; slot++)
            {
                SimCore.Save.SaveSlotInfo info = _engine?.GetSaveInfo(slot) ?? default;
                arr.Add(new JsonObject
                {
                    ["slot"] = slot,
                    ["exists"] = info.Exists,
                    ["valid"] = info.Valid,
                    ["seed"] = (long)info.Seed,
                    ["tick"] = (long)info.Tick,
                    ["day"] = (long)(info.Tick / (ulong)SimClock.TicksPerDay) + 1,
                    ["version"] = info.Version,
                    ["difficulty_name"] = DifficultyNameOf(info.Difficulty),
                    ["auto"] = slot == 2,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>暂停/恢复模拟推进(主菜单与暂停菜单用);快照与输入状态保持不变。</summary>
        public void set_sim_paused(bool paused)
        {
            _simPaused = paused;
            if (paused)
            {
                _acc = 0f;
                // 暂停后事件批不再更新;清空避免表现层每帧重复消费同一批事件。
                _events.Clear();
                _eventsJson = "[]";
            }
        }

        public bool is_sim_paused() => _simPaused;

        /// <summary>床:夜晚睡到天亮(表现层右键床调用;白天/暂停/噩梦禁睡时无效),并把床设为复活点。</summary>
        public bool sleep_until_dawn(int x, int y)
        {
            if (_engine == null || _simPaused) return false;
            if (!_engine.CurrentDifficulty.SleepAllowed) return false;
            if (!Calendar.IsNight(_engine.TickCount)) return false;
            _engine.SetRespawnCell(new Cell(x, y));
            _sleepFast = true;
            return true;
        }
        public string get_last_load_error() => _engine?.LastLoadError ?? string.Empty;
        public string get_fatal_error() => _fatalError;
        public bool is_ready() => _engine != null;
        public int get_world_version() => _worldVersion;
        public string get_last_world_reason() => _worldReason;
        public long get_last_auto_save_tick() => (long)(_engine?.LastAutoSaveTick ?? 0);
        public int get_seed() => (int)(long)_seed;

        public override void _ExitTree()
        {
            _sdf?.Dispose();
            _sdf = null;
            _engine = null;
        }

    }
}
