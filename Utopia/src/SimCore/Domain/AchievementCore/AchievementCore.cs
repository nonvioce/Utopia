using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AchievementCore
{
    /// <summary>
    /// 成就(M5):每档独立记录,持久累计;达成后发 0x105 经验奖励。
    /// 目标复用任务的 6 种类型;reach 目标引用群系句柄(每 tick 检查玩家所在群系)。
    /// 开关默认关(单元测试世界不变),SimHost 开档前打开。
    /// </summary>
    public sealed class AchievementCore : ISaveSource
    {
        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainEntity.IEntityQuery _entities;

        private EntityId _player;
        private int[] _counts = Array.Empty<int>();
        private bool[] _unlocked = Array.Empty<bool>();
        private int _stride = 1;
        private readonly List<(ushort Handle, ushort Ref, byte Category, int Exp)> _pendingUnlocks =
            new List<(ushort, ushort, byte, int)>();

        public bool Enabled { get; set; }
        public int UnlockedCount { get; private set; }

        public AchievementCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainWorld.IWorldQuery worldQuery, DomainEntity.IEntityQuery entities)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _worldQuery = worldQuery;
            _entities = entities;
            ResetState();
        }

        public void SetPlayer(EntityId player) => _player = player;

        /// <summary>装配期订阅(事实 → 成就推进;SimEngine.Create 调用一次)。</summary>
        public void Subscribe(EventBus bus)
        {
            bus.Subscribe(EventIds.Kill, OnKill);
            bus.Subscribe(EventIds.ItemTransferred, OnItemTransferred);
            bus.Subscribe(EventIds.Gathered, OnGathered);
            bus.Subscribe(EventIds.DialogueStarted, OnDialogueStarted);
            bus.Subscribe(EventIds.BlockChanged, OnBlockChanged);
        }

        /// <summary>句柄数组长度(1 起;0 = 无效)。</summary>
        public int Count => _content.AchievementCount;

        public bool IsUnlocked(ushort id)
            => id >= 1 && id <= _unlocked.Length && _unlocked[id - 1];

        public int ProgressOf(ushort id, int objectiveIndex)
        {
            if (id < 1 || id > _counts.Length / _stride || objectiveIndex < 0 || objectiveIndex >= _stride)
                return 0;
            return _counts[(id - 1) * _stride + objectiveIndex];
        }

        // ==================== 事实订阅 ====================

        /// <summary>0x12A 击杀 → kill(按死者种族匹配目标;目标 0 = 任意)。</summary>
        public void OnKill(in SimEvent ev)
        {
            if (ev.Source != _player) return;
            var info = _arena.GetRef<AchievementKillPayload>(ev.Payload);
            if (info.Killer != _player || !info.Victim.IsValid) return;
            ushort race = _entities.RaceOf(info.Victim);
            Advance(QuestObjectiveType.Kill, race, 1);
        }

        /// <summary>0x168 物品转移 → collect(入包为正;合成/交易/收获/拾取都走这里)。</summary>
        public void OnItemTransferred(in SimEvent ev)
        {
            var info = _arena.GetRef<AchievementTransferPayload>(ev.Payload);
            if (info.To != _player || info.Qty <= 0) return;
            Advance(QuestObjectiveType.Collect, info.ItemId, info.Qty);
        }

        /// <summary>0x1C8 采集 → gather。</summary>
        public void OnGathered(in SimEvent ev)
        {
            var info = _arena.GetRef<AchievementGatherPayload>(ev.Payload);
            if (info.Actor != _player) return;
            Advance(QuestObjectiveType.Gather, info.GatherableId, info.Qty);
        }

        /// <summary>0x199 对话 → talk。</summary>
        public void OnDialogueStarted(in SimEvent ev)
        {
            if (ev.Source != _player) return;
            Advance(QuestObjectiveType.Talk, 0, 1);
        }

        /// <summary>0x119 方块变更 → build 目标(只计放置/替换,拆除不计)。</summary>
        public void OnBlockChanged(in SimEvent ev)
        {
            var info = _arena.GetRef<AchievementBlockPayload>(ev.Payload);
            if (info.Actor != _player || info.NewId == 0) return;
            Advance(QuestObjectiveType.Build, info.NewId, 1);
        }

        /// <summary>每 tick:reach 目标(玩家所在群系);并把深层事件里排队的解锁在安全点广播。</summary>
        public void Tick()
        {
            if (!Enabled) return;
            FlushUnlocks();
            if (!_player.IsValid || !_world.Exists(_player)) return;
            if (!_world.Has<CompPosition>(_player)) return;
            Cell cell = _world.Get<CompPosition>(_player).Cell;
            ushort biome = _worldQuery.SampleClimate(cell).BiomeRef;
            if (biome != 0) Advance(QuestObjectiveType.Reach, biome, 1, oncePerAchievement: true);
            FlushUnlocks();
        }

        /// <summary>
        /// 解锁事实延后到 AchievementCore tick(顺位 12)广播:采集/战斗链路可能嵌套 >3 层,
        /// 立即 Publish 会被 EventBus 递归守卫丢弃,表现层就收不到成就横幅/音效。
        /// </summary>
        private void FlushUnlocks()
        {
            for (int i = 0; i < _pendingUnlocks.Count; i++)
            {
                (ushort handle, ushort achRef, byte category, int exp) = _pendingUnlocks[i];
                if (exp > 0)
                {
                    var payload = new AchievementExpPayload(exp, 0);
                    uint ph = _arena.Alloc(payload);
                    _bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, _player, _player,
                        Fp32.Zero, ph));
                }
                var fact = new AchievementUnlockedPayload(handle, achRef, category);
                uint fh = _arena.Alloc(fact);
                _bus.Publish(SimEvent.Broadcast(EventIds.AchievementUnlocked, _player, default,
                    Fp32.FromInt(handle), fh));
            }
            _pendingUnlocks.Clear();
        }

        // ==================== 推进与解锁 ====================

        private void Advance(QuestObjectiveType type, ushort targetRef, int value, bool oncePerAchievement = false)
        {
            if (!Enabled || !_player.IsValid) return;
            int n = _content.AchievementCount;
            for (ushort h = 1; h <= n; h++)
            {
                if (h <= _unlocked.Length && _unlocked[h - 1]) continue;
                if (!_content.TryGetAchievement(h, out AchievementDto dto) || dto.Id == 0) continue;
                bool touched = false;
                for (int i = 0; i < dto.Objectives.Length && i < _stride; i++)
                {
                    QuestObjectiveSpec obj = dto.Objectives[i];
                    if (obj.Type != type) continue;
                    if (obj.TargetRef != 0 && obj.TargetRef != targetRef) continue;
                    if (oncePerAchievement && _counts[(h - 1) * _stride + i] >= obj.Count) continue;
                    _counts[(h - 1) * _stride + i] = Math.Min(obj.Count,
                        _counts[(h - 1) * _stride + i] + value);
                    touched = true;
                }
                if (touched) CheckUnlock(h, dto);
            }
        }

        private void CheckUnlock(ushort h, in AchievementDto dto)
        {
            for (int i = 0; i < dto.Objectives.Length; i++)
                if (_counts[(h - 1) * _stride + i] < dto.Objectives[i].Count) return;

            _unlocked[h - 1] = true;
            UnlockedCount++;

            // 奖励/事实延后到 tick 安全点广播,避免深层事件链被递归守卫丢弃。
            _pendingUnlocks.Add((h, dto.Id, (byte)dto.Category, dto.Reward.Exp));
        }

        // ==================== 存档 ====================

        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("achievements");
            var counts = new JsonArray();
            for (int i = 0; i < _counts.Length; i++) counts.Add(_counts[i]);
            s["counts"] = counts;
            var unlocked = new JsonArray();
            for (int i = 0; i < _unlocked.Length; i++)
                if (_unlocked[i]) unlocked.Add(i + 1);
            s["unlocked"] = unlocked;
        }

        public void LoadSave(SaveReader r)
        {
            ResetState();
            JsonObject? s = r.Section("achievements");
            if (s == null) return;
            if (s["counts"] is JsonArray counts)
            {
                for (int i = 0; i < counts.Count && i < _counts.Length; i++)
                    _counts[i] = counts[i]!.GetValue<int>();
            }
            if (s["unlocked"] is JsonArray unlocked)
            {
                UnlockedCount = 0;
                foreach (JsonNode? node in unlocked)
                {
                    int id = node!.GetValue<int>();
                    if (id < 1 || id > _unlocked.Length) continue;
                    if (_unlocked[id - 1]) continue;
                    _unlocked[id - 1] = true;
                    UnlockedCount++;
                }
            }
        }

        private void ResetState()
        {
            int n = Math.Max(0, _content.AchievementCount);
            int stride = 1;
            for (ushort h = 1; h <= n; h++)
            {
                if (_content.TryGetAchievement(h, out AchievementDto dto) && dto.Id != 0)
                    stride = Math.Max(stride, dto.Objectives.Length);
            }
            _stride = stride;
            _counts = new int[n * stride];
            _unlocked = new bool[n];
            _pendingUnlocks.Clear(); // 读档前残留的待解锁不能带入新档
            UnlockedCount = 0;
        }
    }

    /// <summary>0x12A 载荷镜像(与 CombatCore.KillInfoPayload 同布局;成就 kill 用)。</summary>
    public readonly struct AchievementKillPayload
    {
        public readonly EntityId Victim;
        public readonly EntityId Killer;
        public readonly ushort SkillRef;

        public AchievementKillPayload(EntityId victim, EntityId killer, ushort skillRef)
        {
            Victim = victim;
            Killer = killer;
            SkillRef = skillRef;
        }
    }

    /// <summary>0x168 载荷镜像(与 ItemCore.TransferInfoPayload 同布局;域间不互相引用)。</summary>
    public readonly struct AchievementTransferPayload
    {
        public readonly EntityId From;
        public readonly EntityId To;
        public readonly ushort ItemId;
        public readonly int Qty;
        public readonly byte Reason;

        public AchievementTransferPayload(EntityId from, EntityId to, ushort itemId, int qty, byte reason)
        {
            From = from;
            To = to;
            ItemId = itemId;
            Qty = qty;
            Reason = reason;
        }
    }

    /// <summary>0x1C8 载荷镜像(与 QuestCore.GatherResultPayloadForQuest 同布局)。</summary>
    public readonly struct AchievementGatherPayload
    {
        public readonly Cell Cell;
        public readonly ushort GatherableId;
        public readonly ushort ItemId;
        public readonly int Qty;
        public readonly EntityId Actor;

        public AchievementGatherPayload(Cell cell, ushort gatherableId, ushort itemId, int qty, EntityId actor)
        {
            Cell = cell;
            GatherableId = gatherableId;
            ItemId = itemId;
            Qty = qty;
            Actor = actor;
        }
    }

    /// <summary>0x119 载荷镜像(与 WorldCore.BlockDiffPayload 同布局;成就 build 用)。</summary>
    public readonly struct AchievementBlockPayload
    {
        public readonly Cell Cell;
        public readonly ushort OldId;
        public readonly ushort NewId;
        public readonly EntityId Actor;

        public AchievementBlockPayload(Cell cell, ushort oldId, ushort newId, EntityId actor)
        {
            Cell = cell;
            OldId = oldId;
            NewId = newId;
            Actor = actor;
        }
    }

    /// <summary>0x105 载荷镜像(与 EntityCore.ExpGrantPayload 同布局)。</summary>
    public readonly struct AchievementExpPayload
    {
        public readonly int Exp;
        public readonly ushort ProficiencyStatKey;

        public AchievementExpPayload(int exp, ushort proficiencyStatKey)
        {
            Exp = exp;
            ProficiencyStatKey = proficiencyStatKey;
        }
    }

    /// <summary>0x1D1 AchievementUnlocked 载荷(表现层 toast 用)。</summary>
    public readonly struct AchievementUnlockedPayload
    {
        public readonly ushort Handle;
        public readonly ushort AchievementRef;
        public readonly byte Category;

        public AchievementUnlockedPayload(ushort handle, ushort achievementRef, byte category)
        {
            Handle = handle;
            AchievementRef = achievementRef;
            Category = category;
        }
    }
}
