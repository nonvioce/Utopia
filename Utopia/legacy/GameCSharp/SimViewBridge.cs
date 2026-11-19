using System;
using System.Collections.Generic;
using System.IO;
using GameCore;
using Godot;
using SimCore.Components;
using SimCore.Domain.CombatCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using DomainItem = SimCore.Domain.ItemCore;

namespace Utopia.Presentation
{
    /// <summary>
    /// C2 快照双缓冲(prev/curr)供渲染插值;行序与 SimSnapshot 一致。
    /// </summary>
    public sealed class SnapshotFrame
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

        public int IndexOf(int entityId)
        {
            for (int i = 0; i < Count; i++)
                if (Ids[i] == entityId) return i;
            return -1;
        }

        /// <summary>帧对帧拷贝(上一次快照 → 插值 prev 缓冲)。</summary>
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

    /// <summary>
    /// SimViewBridge(技术设计 07 §7.2):SimCore 宿主。主循环驱动 30Hz 固定步长、
    /// 快照双缓冲、C3 事件拷贝、命令入队、存档与 M0 刷怪。
    /// </summary>
    public partial class SimViewBridge : Node
    {
        public const float SimStep = 1f / 30f;

        /// <summary>模拟引擎(可能为 null:数据表校验失败时)。</summary>
        public SimEngine? Engine { get; private set; }

        /// <summary>启动/运行错误(非 null 时 HUD 显示)。</summary>
        public string? FatalError { get; private set; }

        public SnapshotFrame Previous { get; } = new SnapshotFrame();
        public SnapshotFrame Current { get; } = new SnapshotFrame();

        /// <summary>渲染插值系数(0..1)。</summary>
        public float Alpha { get; private set; }

        // 开发统计(M0 自检:HUD/debug 显示;不参与模拟)。
        public int HitCount { get; private set; }
        public int KillCount { get; private set; }
        public int LootCount { get; private set; }
        public int GatherCount { get; private set; }
        public int TransferCount { get; private set; }
        public int BlockChangeCount { get; private set; }

        public ulong TickCount => Engine?.TickCount ?? 0;
        public EntityId PlayerId => Engine?.Player ?? default;
        public int PlayerIdInt => (int)PlayerId.Value;
        public bool PlayerAlive => Engine != null && Engine.Entities.IsAlive(Engine.Player);

        public IReadOnlyList<PresentationEvent> Events => _events;
        private readonly List<PresentationEvent> _events = new List<PresentationEvent>(64);

        /// <summary>世界重建(开新档/读档):视图层清空区块与实体缓存。</summary>
        public event Action? WorldReset;

        /// <summary>系统提示(存档/读档/错误;HUD 以 toast 显示,不受帧内事件清空影响)。</summary>
        public event Action<string>? Toast;

        public string DataDir { get; private set; } = string.Empty;
        private string _saveRoot = string.Empty;
        private float _acc;
        private ulong _seed = 20261023;
        private ulong _nextWaveTick;
        private ulong _seenAutoSaveTick;
        private int _waves;
        private readonly List<EntityId> _monsters = new List<EntityId>(8);

        public override void _EnterTree()
        {
            ProcessPriority = -100; // 快照先于视图/UI 更新
        }

        public override void _Ready()
        {
            DataDir = ProjectSettings.GlobalizePath("res://data");
            _saveRoot = ProjectSettings.GlobalizePath("user://saves");
            try
            {
                Directory.CreateDirectory(_saveRoot);
            }
            catch (Exception ex)
            {
                GD.PushWarning("创建存档目录失败: " + ex.Message);
            }

            try
            {
                CreateEngine(_seed);
            }
            catch (Exception ex)
            {
                FatalError = ex.Message;
                GD.PushError("SimCore 启动失败: " + ex);
            }
        }

        private void CreateEngine(ulong seed)
        {
            Engine = SimEngine.Create(DataDir, seed, _saveRoot);
            Engine.EnableAutoSave(2, SimClock.TicksPerDay / 2); // M1:每 10 现实分钟(半游戏日)自动存档到槽 2
            SubscribeAll();
            StartNewGame();
        }

        /// <summary>开新档(玩家 + 初始物资 + 第一只哥布林 + 刷怪计时)。</summary>
        public void StartNewGame()
        {
            if (Engine == null) return;
            Engine.StartNewGame(new Cell(0, 0), new Cell(8, 0));
            GrantStarterItems();

            _monsters.Clear();
            if (Engine.Monster.IsValid) _monsters.Add(Engine.Monster);
            _waves = 0;
            _nextWaveTick = Engine.TickCount + 30UL * 12UL;
            HitCount = KillCount = LootCount = GatherCount = TransferCount = BlockChangeCount = 0;

            CopySnapshot(true);
            _events.Clear();
            WorldReset?.Invoke();
            GD.Print($"[Utopia] 开档 seed={_seed} 玩家={Engine.Player.Value} 出生格={PlayerCell} 怪物={Engine.Monster.Value}");
        }

        /// <summary>重开(死亡后/玩家主动):换一个世界种子重建引擎。</summary>
        public void Restart()
        {
            _seed += 1;
            try
            {
                CreateEngine(_seed);
            }
            catch (Exception ex)
            {
                FatalError = ex.Message;
                GD.PushError("重开失败: " + ex);
                return;
            }
            FatalError = null;
            WorldReset?.Invoke();
        }

        private void GrantStarterItems()
        {
            if (Engine == null) return;
            EntityId p = Engine.Player;
            Grant("item:stone_pickaxe", 1);
            Grant("item:berry", 3);
            Grant("item:capture_net", 3);
            Grant("item:wood_floor", 20);
            Grant("item:wood", 5);
            Grant("item:stone_ore", 5);
            Grant("item:bandage", 2);
            Grant("item:spring_water", 2);

            void Grant(string id, int count)
            {
                ushort item = Engine!.Content.ItemIdOf(id);
                if (item != 0) Engine.GrantItem(p, item, count);
            }
        }

        /// <summary>C1:命令入队(不校验,消费时由域模块校验)。</summary>
        public void EnqueueCommand(in SimCommand cmd) => Engine?.EnqueueCommand(in cmd);

        public void MoveTo(Cell cell) => EnqueueCommand(new SimCommand(CommandIds.MoveTo, PlayerId, cell.X, cell.Y));
        public void StopMove() => EnqueueCommand(new SimCommand(CommandIds.StopMove, PlayerId, 0, 0));
        public void BasicAttack(EntityId target) => EnqueueCommand(new SimCommand(CommandIds.BasicAttack, PlayerId, (int)target.Value, 0));
        public void CastSkill(int slot, int dir8) => EnqueueCommand(new SimCommand(CommandIds.CastSkill, PlayerId, slot, dir8));
        public void Gather(Cell cell, ushort toolRef) =>
            EnqueueCommand(new SimCommand(CommandIds.Gather, PlayerId, cell.X, cell.Y, toolRef));
        public void PlaceBlock(Cell cell, ushort blockId) =>
            EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, PlayerId, cell.X, cell.Y, blockId));
        public void RemoveBlock(Cell cell) => EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, PlayerId, cell.X, cell.Y));
        public void UseItem(ushort itemId) => EnqueueCommand(new SimCommand(CommandIds.UseItem, PlayerId, itemId, 0));
        public void EatDrink(ushort itemId) => EnqueueCommand(new SimCommand(CommandIds.EatDrink, PlayerId, itemId, 0));

        public Cell PlayerCell
        {
            get
            {
                if (Engine == null) return default;
                EntityId p = Engine.Player;
                if (p.IsValid && Engine.World.Exists(p) && Engine.World.Has<CompPosition>(p))
                    return Engine.World.Get<CompPosition>(p).Cell;
                return default;
            }
        }

        public int FacingDir8
        {
            get
            {
                if (Engine == null) return 4;
                EntityId p = Engine.Player;
                if (p.IsValid && Engine.World.Exists(p) && Engine.World.Has<CompPosition>(p))
                    return Engine.World.Get<CompPosition>(p).Facing & 7;
                return 4;
            }
        }

        // ==================== M1 生存 / 装备 / 知识 / 天气查询 ====================

        /// <summary>玩家需求百分比快照(0..1;无引擎 = 满值)。</summary>
        public readonly struct NeedsView
        {
            public readonly float Hunger, Thirst, BodyTempC, Disease;
            public NeedsView(float hunger, float thirst, float bodyTempC, float disease)
            {
                Hunger = hunger; Thirst = thirst; BodyTempC = bodyTempC; Disease = disease;
            }
        }

        public NeedsView PlayerNeeds
        {
            get
            {
                if (Engine == null || !Engine.World.Has<CompNeeds>(Engine.Player))
                    return new NeedsView(1f, 1f, 20f, 0f);
                ref CompNeeds n = ref Engine.World.Get<CompNeeds>(Engine.Player);
                return new NeedsView(n.Hunger.Raw / (float)Fp32.OneRaw, n.Thirst.Raw / (float)Fp32.OneRaw,
                    n.BodyTemp.Raw / (float)Fp32.OneRaw, n.Disease.Raw / (float)Fp32.OneRaw);
            }
        }

        /// <summary>玩家体感温度(℃,含衣物/篝火)。</summary>
        public float PlayerAmbientTemp
        {
            get
            {
                if (Engine == null) return 20f;
                return Engine.Survival.AmbientTemperature(Engine.Player).Raw / (float)Fp32.OneRaw;
            }
        }

        public int WeatherKind => Engine?.WorldCore.Weather.Weather ?? 0;
        public int Season => Engine == null ? 0 : SimCore.Infra.Calendar.SeasonOfTick(Engine.TickCount);
        public bool PlayerSick => Engine != null && Engine.World.Has<CompNeeds>(Engine.Player)
            && Engine.World.Get<CompNeeds>(Engine.Player).Disease.Raw > 0;

        /// <summary>装备槽物品(1 武器 / 2 护甲 / 3 饰品;0 = 空)。</summary>
        public ushort Equipped(byte slot) => Engine?.Items.GetEquipped(Engine.Player, slot) ?? 0;

        /// <summary>玩家已解锁知识。</summary>
        public bool HasKnowledge(string knowledgeId)
        {
            if (Engine == null) return false;
            ushort id = Engine.Content.KnowledgeIdOf(knowledgeId);
            return id != 0 && Engine.Items.HasKnowledge(Engine.Player, id);
        }

        /// <summary>实体是否已驯服(表现层标记)。</summary>
        public bool IsTamed(EntityId id) => Engine != null && Engine.World.Has<CompTaming>(id);

        public bool IsGatherableBlock(ushort block) => Engine?.Content.GatherableOfTerrain(block) != 0;

        public string WeatherName => WeatherKind switch
        {
            1 => "雨",
            2 => "雪",
            3 => "风暴",
            _ => "晴",
        };

        public string SeasonName => Season switch
        {
            0 => "春",
            1 => "夏",
            2 => "秋",
            _ => "冬",
        };

        // ==================== M1 命令 ====================

        public void Craft(ushort recipeRef, int count = 1) =>
            EnqueueCommand(new SimCommand(CommandIds.Craft, PlayerId, recipeRef, count));
        public void Equip(ushort itemId) =>
            EnqueueCommand(new SimCommand(CommandIds.Equip, PlayerId, itemId, 0));
        public void Unequip(byte slot) =>
            EnqueueCommand(new SimCommand(CommandIds.Unequip, PlayerId, slot, 0));
        public void Tame(EntityId target, ushort toolRef) =>
            EnqueueCommand(new SimCommand(CommandIds.TameAttempt, PlayerId, (int)target.Value, toolRef));
        public void Use(ushort itemId) =>
            EnqueueCommand(new SimCommand(CommandIds.UseItem, PlayerId, itemId, 0));
        public void Drop(ushort itemId, int count) =>
            EnqueueCommand(new SimCommand(CommandIds.DropItem, PlayerId, itemId, count));

        public ushort GetBlock(Cell cell) => Engine?.WorldCore.GetBlock(cell) ?? 0;
        public bool IsCellLoaded(Cell cell) => Engine?.WorldCore.IsCellLoaded(cell) ?? false;
        public bool TryGetOverride(Cell cell, out ushort blockId)
        {
            if (Engine != null) return Engine.WorldCore.TryGetOverride(cell, out blockId);
            blockId = 0;
            return false;
        }

        public byte MaxToolTier()
        {
            return Engine?.Items.MaxToolTier(Engine.Player) ?? 0;
        }

        public int CountItem(ushort itemId) => Engine?.Items.Count(Engine.Player, itemId) ?? 0;

        public int CopyInventory(Span<DomainItem.ItemStackView> buffer)
        {
            return Engine?.Items.CopyInventory(Engine.Player, buffer) ?? 0;
        }

        public SimEngine EngineOrThrow => Engine ?? throw new InvalidOperationException("SimCore 未启动");

        public override void _Process(double delta)
        {
            if (Engine == null) return;

            _events.Clear();
            int ticks = PresentationMath.ConsumeSimTicks(ref _acc, (float)delta, SimStep, 5, out _);
            for (int i = 0; i < ticks; i++)
            {
                Previous.CopyFromFrame(Current);
                Engine.Tick();
                Current.CopyFrom(Engine.Snapshot);
            }
            Alpha = PresentationMath.InterpolationAlpha(_acc, SimStep);

            PruneMonsters();
            MaybeSpawnWave();
            MaybeToastAutoSave();
        }

        /// <summary>自动存档提示(M1;引擎每游戏日写入槽 2)。</summary>
        private void MaybeToastAutoSave()
        {
            if (Engine == null) return;
            ulong auto = Engine.LastAutoSaveTick;
            if (auto != 0 && auto != _seenAutoSaveTick)
            {
                _seenAutoSaveTick = auto;
                Toast?.Invoke($"自动存档完成(槽 2,tick {auto})");
            }
        }

        private void CopySnapshot(bool both)
        {
            if (Engine == null) return;
            Current.CopyFrom(Engine.Snapshot);
            if (both) Previous.CopyFrom(Engine.Snapshot);
        }

        private void PruneMonsters()
        {
            if (Engine == null) return;
            for (int i = _monsters.Count - 1; i >= 0; i--)
                if (!Engine.Entities.IsAlive(_monsters[i])) _monsters.RemoveAt(i);
        }

        /// <summary>M0 刷怪:每 12 秒最多补到 4 只,固定环形偏移(确定性)。</summary>
        private void MaybeSpawnWave()
        {
            if (Engine == null || !PlayerAlive) return;
            if (Engine.TickCount < _nextWaveTick) return;
            _nextWaveTick = Engine.TickCount + 30UL * 12UL;
            if (_monsters.Count >= 4) return;

            Cell p = PlayerCell;
            int wave = _waves++;
            (int dx, int dy) = (wave % 8) switch
            {
                0 => (8, 0),
                1 => (-8, 0),
                2 => (0, 8),
                3 => (0, -8),
                4 => (6, 6),
                5 => (-6, -6),
                6 => (6, -6),
                _ => (-6, 6),
            };
            EntityId id = Engine.SpawnMonster(new Cell(p.X + dx, p.Y + dy));
            if (id.IsValid)
            {
                _monsters.Add(id);
                GD.Print($"[Utopia] 刷怪 wave={wave} id={id} cell={CellOf(id)} 存活={_monsters.Count}");
            }
        }

        // ==================== 事件拷贝(C3 → 主线程) ====================

        private void SubscribeAll()
        {
            if (Engine == null) return;
            EventBus bus = Engine.Bus;
            bus.Subscribe(EventIds.Hit, OnHit);
            bus.Subscribe(EventIds.EntityDied, OnDied);
            bus.Subscribe(EventIds.EntitySpawned, OnSpawned);
            bus.Subscribe(EventIds.LevelUp, OnLevelUp);
            bus.Subscribe(EventIds.SkillCast, OnSkillCast);
            bus.Subscribe(EventIds.LootDropped, OnLoot);
            bus.Subscribe(EventIds.ItemTransferred, OnItemTransferred);
            bus.Subscribe(EventIds.Gathered, OnGathered);
            bus.Subscribe(EventIds.TerrainChanged, OnTerrainChanged);
            bus.Subscribe(EventIds.BlockChanged, OnBlockChanged);
            bus.Subscribe(EventIds.TimeOfDayChanged, OnPhaseChanged);
            bus.Subscribe(EventIds.ProjectileHit, OnProjectileHit);
            bus.Subscribe(EventIds.SeasonChanged, OnSeasonChanged);
            bus.Subscribe(EventIds.WeatherChanged, OnWeatherChanged);
            bus.Subscribe(EventIds.Tamed, OnTamed);
            bus.Subscribe(EventIds.KnowledgeUnlocked, OnKnowledgeUnlocked);
            bus.Subscribe(EventIds.Crafted, OnCrafted);
            bus.Subscribe(EventIds.Equipped, OnEquipped);
            bus.Subscribe(EventIds.NeedCritical, OnNeedCritical);
        }

        private void OnSeasonChanged(in SimEvent ev)
            => Toast?.Invoke($"季节更替:{SeasonName}");

        private void OnWeatherChanged(in SimEvent ev)
            => Toast?.Invoke($"天气变化:{WeatherName}");

        private void OnTamed(in SimEvent ev)
            => Toast?.Invoke("抓捕成功:它现在是你的伙伴(W 跟随)");

        private void OnKnowledgeUnlocked(in SimEvent ev)
        {
            var info = Engine!.Arena.GetRef<SimCore.Domain.ItemCore.KnowledgeInfoPayload>(ev.Payload);
            Toast?.Invoke($"解锁知识 #{info.KnowledgeId}");
        }

        private void OnCrafted(in SimEvent ev)
        {
            var info = Engine!.Arena.GetRef<SimCore.Domain.ItemCore.CraftInfoPayload>(ev.Payload);
            Toast?.Invoke($"合成完成:{GameText.ItemName(Engine.Content, info.OutputItemId)} ×{info.Count}");
        }

        private void OnEquipped(in SimEvent ev)
        {
            var info = Engine!.Arena.GetRef<SimCore.Domain.ItemCore.EquipInfoPayload>(ev.Payload);
            Toast?.Invoke(info.ItemRef == 0 ? "已卸下装备" : $"已装备:{GameText.ItemName(Engine.Content, info.ItemRef)}");
        }

        private void OnNeedCritical(in SimEvent ev)
        {
            var info = Engine!.Arena.GetRef<SimCore.Domain.SurvivalCore.NeedChangedPayload>(ev.Payload);
            string what = info.NeedKind switch
            {
                SimCore.Domain.SurvivalCore.NeedKinds.Hunger => "饥饿",
                SimCore.Domain.SurvivalCore.NeedKinds.Thirst => "脱水",
                SimCore.Domain.SurvivalCore.NeedKinds.Cold => "失温",
                SimCore.Domain.SurvivalCore.NeedKinds.Heat => "中暑",
                _ => "需求告急",
            };
            Toast?.Invoke($"警告:{what}!(进食/饮水/取暖)");
        }

        private void OnHit(in SimEvent ev)
        {
            HitCount++;
            HitInfoPayload p = Engine!.Arena.GetRef<HitInfoPayload>(ev.Payload);
            Cell c = CellOf(p.Target);
            _events.Add(new PresentationEvent(PresentationEventKind.Hit, ev.Source, p.Target,
                c.X, c.Y, value: ev.Value.ToIntRounded(), crit: p.Crit != 0));
        }

        private void OnDied(in SimEvent ev)
        {
            KillCount++;
            DeathPayload p = Engine!.Arena.GetRef<DeathPayload>(ev.Payload);
            Cell c = CellOf(p.Victim);
            _events.Add(new PresentationEvent(PresentationEventKind.Death, p.Killer, p.Victim, c.X, c.Y));
        }

        private void OnSpawned(in SimEvent ev)
        {
            SpawnPayload p = Engine!.Arena.GetRef<SpawnPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.Spawn, default, ev.Target,
                p.Cell.X, p.Cell.Y, value: p.RaceRef));
        }

        private void OnLevelUp(in SimEvent ev)
        {
            LevelPayload p = Engine!.Arena.GetRef<LevelPayload>(ev.Payload);
            Cell c = CellOf(ev.Target);
            _events.Add(new PresentationEvent(PresentationEventKind.LevelUp, default, ev.Target, c.X, c.Y, value: p.New));
        }

        private void OnSkillCast(in SimEvent ev)
        {
            CastInfoPayload p = Engine!.Arena.GetRef<CastInfoPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.SkillCast, ev.Source, p.Target,
                p.Cell.X, p.Cell.Y, value: (int)ev.Value.ToIntRounded()));
        }

        private void OnLoot(in SimEvent ev)
        {
            LootCount++;
            DropListPayload p = Engine!.Arena.GetRef<DropListPayload>(ev.Payload);
            for (int i = 0; i < p.Count; i++)
            {
                DropItem d = p.Items[i];
                _events.Add(new PresentationEvent(PresentationEventKind.LootDropped, ev.Target, ev.Source,
                    itemId: d.ItemId, qty: d.Qty));
            }
        }

        private void OnItemTransferred(in SimEvent ev)
        {
            TransferCount++;
            TransferInfoPayload p = Engine!.Arena.GetRef<TransferInfoPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.ItemTransferred, p.From, p.To,
                itemId: p.ItemId, qty: p.Qty, extra: p.Reason));
        }

        private void OnGathered(in SimEvent ev)
        {
            GatherCount++;
            GatherResultPayload p = Engine!.Arena.GetRef<GatherResultPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.Gathered, p.Actor, default,
                p.Cell.X, p.Cell.Y, p.ItemId, p.Qty, value: p.GatherableId));
        }

        private void OnTerrainChanged(in SimEvent ev)
        {
            ChunkDiffPayload p = Engine!.Arena.GetRef<ChunkDiffPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.TerrainChanged, default, default,
                p.Chunk.X, p.Chunk.Y));
        }

        private void OnBlockChanged(in SimEvent ev)
        {
            BlockChangeCount++;
            BlockDiffPayload p = Engine!.Arena.GetRef<BlockDiffPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.BlockChanged, p.Actor, default,
                p.Cell.X, p.Cell.Y, value: p.NewId, extra: (byte)Math.Min(255, (int)p.OldId)));
        }

        private void OnPhaseChanged(in SimEvent ev)
        {
            _events.Add(new PresentationEvent(PresentationEventKind.PhaseChanged, value: ev.Value.ToIntRounded()));
        }

        private void OnProjectileHit(in SimEvent ev)
        {
            ProjHitPayload p = Engine!.Arena.GetRef<ProjHitPayload>(ev.Payload);
            _events.Add(new PresentationEvent(PresentationEventKind.ProjectileHit, ev.Source, p.Hit, p.Cell.X, p.Cell.Y));
        }

        private Cell CellOf(EntityId id)
        {
            if (Engine != null && id.IsValid && Engine.World.Exists(id) && Engine.World.Has<CompPosition>(id))
                return Engine.World.Get<CompPosition>(id).Cell;
            return default;
        }

        // ==================== 存档 ====================

        public bool SaveSlot(int slot)
        {
            bool ok = Engine?.SaveGame(slot) ?? false;
            GD.Print($"[Save] slot={slot} ok={ok} tick={TickCount}");
            Toast?.Invoke(ok ? $"已存档到槽位 {slot}" : $"存档失败(槽位 {slot})");
            return ok;
        }

        public bool LoadSlot(int slot)
        {
            if (Engine == null) return false;

            // 存档世界种子与当前引擎不同(例如 F10 重开后):用存档种子重建引擎再载入,
            // 避免把存档位置/改造套到不同地形上。
            if (Engine.TryGetSaveSeed(slot, out ulong savedSeed) && savedSeed != _seed)
            {
                GD.Print($"[Load] slot={slot} 种子切换 {_seed} -> {savedSeed}");
                _seed = savedSeed;
                try
                {
                    CreateEngine(savedSeed);
                }
                catch (Exception ex)
                {
                    FatalError = ex.Message;
                    GD.PushError("按存档种子重建引擎失败: " + ex);
                    return false;
                }
                FatalError = null;
            }

            bool ok = Engine.LoadGame(slot);
            GD.Print($"[Load] slot={slot} ok={ok} tick={Engine.TickCount} player={Engine.Player} cell={PlayerCell}");
            if (ok)
            {
                _monsters.Clear();
                _seenAutoSaveTick = Engine!.LastAutoSaveTick; // 读档不触发"自动存档完成"提示
                _nextWaveTick = Engine.TickCount + 30UL * 12UL;
                _waves = 0;
                CopySnapshot(true);
                WorldReset?.Invoke();
                Toast?.Invoke($"已读取槽位 {slot}");
            }
            else Toast?.Invoke($"读档失败(槽位 {slot}):{Engine.LastLoadError ?? "未知原因"}");
            return ok;
        }

        public override void _ExitTree()
        {
            Engine = null;
        }
    }
}
