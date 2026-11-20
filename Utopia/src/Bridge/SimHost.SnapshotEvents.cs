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
using SimCore.Domain.AchievementCore;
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
    public partial class SimHost : Node
    {
        // ==================== 主循环 ====================

        public override void _Process(double delta)
        {
            if (_engine == null || _simPaused) return;

            _events.Clear();
            float frameDelta = (float)delta;
            if (frameDelta < 0f) frameDelta = 0f;
            _acc += frameDelta;
            int ticks = 0;
            while (_acc >= SimStep && ticks < MaxCatchUp)
            {
                _acc -= SimStep;
                ticks++;
            }
            if (_acc >= SimStep) _acc = 0f; // 追赶超限:跳变

            for (int i = 0; i < ticks; i++)
            {
                _prev.CopyFromFrame(_cur);
                _engine.Tick();
                _cur.CopyFrom(_engine.Snapshot);
            }
            // 睡觉快进:逐帧多推 SleepTicksPerFrame 个 tick 直到天亮,避免一帧卡死整夜。
            if (_sleepFast)
            {
                int fast = 0;
                while (fast < SleepTicksPerFrame && Calendar.IsNight(_engine.TickCount))
                {
                    _prev.CopyFromFrame(_cur);
                    _engine.Tick();
                    _cur.CopyFrom(_engine.Snapshot);
                    fast++;
                }
                if (!Calendar.IsNight(_engine.TickCount)) _sleepFast = false;
            }
            _alpha = SimStep > 0f ? Math.Clamp(_acc / SimStep, 0f, 1f) : 1f;
            _eventsJson = BuildEventsJson();
        }

        // ==================== 快照 ====================

        /// <summary>一帧快照:count/alpha + cur_*/prev_* PackedInt32Array。</summary>
        public Godot.Collections.Dictionary get_snapshot()
        {
            var d = new Godot.Collections.Dictionary
            {
                ["count"] = _cur.Count,
                ["alpha"] = _alpha,
                ["cur_ids"] = Pack(_cur.Ids, _cur.Count),
                ["cur_pos"] = Pack(_cur.Pos, _cur.Count * 2),
                ["cur_hpmp"] = Pack(_cur.HpMp, _cur.Count * 2),
                ["cur_stat_hash"] = Pack(_cur.StatHash, _cur.Count),
                ["cur_flags"] = Pack(_cur.Flags, _cur.Count),
                ["cur_anim"] = Pack(_cur.Anim, _cur.Count),
                ["prev_ids"] = Pack(_prev.Ids, _prev.Count),
                ["prev_pos"] = Pack(_prev.Pos, _prev.Count * 2),
                ["prev_hpmp"] = Pack(_prev.HpMp, _prev.Count * 2),
                ["prev_stat_hash"] = Pack(_prev.StatHash, _prev.Count),
                ["prev_flags"] = Pack(_prev.Flags, _prev.Count),
                ["prev_anim"] = Pack(_prev.Anim, _prev.Count),
            };
            return d;
        }

        private static int[] Pack(int[] source, int count)
        {
            if (count <= 0) return Array.Empty<int>();
            var copy = new int[count];
            Array.Copy(source, copy, count);
            return copy;
        }

        public int get_snapshot_count() => _cur.Count;
        public double get_snapshot_alpha() => _alpha;

        public int get_player_id() => (int)(_engine?.Player.Value ?? 0);
        public int get_monster_id() => (int)(_engine?.Monster.Value ?? 0);

        /// <summary>野生 AI 实体数(自然刷怪配额;HUD/自检用)。</summary>
        public int get_wild_monster_count() => _engine?.WildMonsterCount ?? 0;

        /// <summary>
        /// NPC 对话树(M4 数据驱动):按 NPC 角色取 data/dialogues;无数据返回 "{}"(表现层回退旧行为)。
        /// 结构:{id, role, start, nodes:[{id,text_key,text,options:[{text_key,text,action,quest,next}]}]}
        /// </summary>
        public string get_dialogue_json(int npc)
        {
            if (_engine == null) return "{}";
            int role = get_npc_role(npc);
            if (!_engine.Content.TryGetDialogueByRole((byte)role, out SimCore.Content.DialogueDto d))
                return "{}";
            var nodes = new JsonArray();
            for (int i = 0; i < d.Nodes.Length; i++)
            {
                SimCore.Content.DialogueNodeDto node = d.Nodes[i];
                var options = new JsonArray();
                for (int j = 0; j < node.Options.Length; j++)
                {
                    SimCore.Content.DialogueOptionDto o = node.Options[j];
                    options.Add(new JsonObject
                    {
                        ["text_key"] = o.TextKey,
                        ["text"] = o.Text,
                        ["action"] = (int)o.Action,
                        ["quest"] = (int)o.QuestRef,
                        ["next"] = o.Next,
                    });
                }
                nodes.Add(new JsonObject
                {
                    ["id"] = node.Id,
                    ["text_key"] = node.TextKey,
                    ["text"] = node.Text,
                    ["options"] = options,
                });
            }
            var root = new JsonObject
            {
                ["id"] = (int)d.Id,
                ["role"] = role,
                ["start"] = d.Start,
                ["nodes"] = nodes,
            };
            return root.ToJsonString();
        }
        public bool is_player_alive() => _engine != null && _engine.Entities.IsAlive(_engine.Player);
        public Vector2I get_player_cell()
        {
            if (_engine == null) return Vector2I.Zero;
            Cell c = PlayerCell;
            return new Vector2I(c.X, c.Y);
        }
        public Vector2I get_entity_cell(int id)
        {
            if (_engine == null) return Vector2I.Zero;
            var eid = new EntityId((uint)id);
            if (!_engine.World.Exists(eid) || !_engine.World.Has<CompPosition>(eid)) return Vector2I.Zero;
            Cell c = _engine.World.Get<CompPosition>(eid).Cell;
            return new Vector2I(c.X, c.Y);
        }
        public int get_player_facing() => _engine != null && _engine.World.Has<CompPosition>(_engine.Player)
            ? _engine.World.Get<CompPosition>(_engine.Player).Facing & 7 : 4;

        private Cell PlayerCell
        {
            get
            {
                if (_engine == null || !_engine.World.Exists(_engine.Player)
                    || !_engine.World.Has<CompPosition>(_engine.Player)) return default;
                return _engine.World.Get<CompPosition>(_engine.Player).Cell;
            }
        }

        // ==================== 事件(C3) ====================

        public string get_events_json() => _eventsJson;

        private void SubscribeAll()
        {
            if (_engine == null) return;
            EventBus bus = _engine.Bus;
            bus.Subscribe(EventIds.Hit, OnHit);
            bus.Subscribe(EventIds.EntityDied, OnDied);
            bus.Subscribe(EventIds.EntitySpawned, OnSpawned);
            bus.Subscribe(EventIds.LevelUp, OnLevelUp);
            bus.Subscribe(EventIds.SkillCast, OnSkillCast);
            bus.Subscribe(EventIds.ItemTransferred, OnItemTransferred);
            bus.Subscribe(EventIds.Gathered, OnGathered);
            bus.Subscribe(EventIds.TerrainChanged, OnTerrainChanged);
            bus.Subscribe(EventIds.BlockChanged, OnBlockChanged);
            bus.Subscribe(EventIds.TimeOfDayChanged, OnPhaseChanged);
            bus.Subscribe(EventIds.ProjectileHit, OnProjectileHit);
            bus.Subscribe(EventIds.NeedCritical, OnNeedCritical);
            bus.Subscribe(EventIds.SeasonChanged, OnSeasonChanged);
            bus.Subscribe(EventIds.WeatherChanged, OnWeatherChanged);
            bus.Subscribe(EventIds.Tamed, OnTamed);
            bus.Subscribe(EventIds.KnowledgeUnlocked, OnKnowledgeUnlocked);
            bus.Subscribe(EventIds.Crafted, OnCrafted);
            bus.Subscribe(EventIds.Equipped, OnEquipped);
            // M2
            bus.Subscribe(EventIds.CropPlanted, OnCropPlanted);
            bus.Subscribe(EventIds.CropGrown, OnCropGrown);
            bus.Subscribe(EventIds.CropHarvested, OnCropHarvested);
            bus.Subscribe(EventIds.CropPest, OnCropPest);
            bus.Subscribe(EventIds.CropWithered, OnCropWithered);
            bus.Subscribe(EventIds.CropRegrown, OnCropRegrown);
            bus.Subscribe(EventIds.CropCrossed, OnCropCrossed);
            bus.Subscribe(EventIds.Fertilized, OnFertilized);
            bus.Subscribe(EventIds.PesticideApplied, OnPesticideApplied);
            bus.Subscribe(EventIds.EggLaid, OnEggLaid);
            bus.Subscribe(EventIds.OffspringBorn, OnEggHatched);
            bus.Subscribe(EventIds.QuestAccepted, OnQuestAccepted);
            bus.Subscribe(EventIds.QuestProgressed, OnQuestProgressed);
            bus.Subscribe(EventIds.QuestCompleted, OnQuestCompleted);
            bus.Subscribe(EventIds.RewardGranted, OnRewardGranted);
            bus.Subscribe(EventIds.QuestBoardUpdated, OnQuestBoardUpdated);
            bus.Subscribe(EventIds.MoralityChanged, OnMoralityChanged);
            bus.Subscribe(EventIds.TradeCompleted, OnTradeCompleted);
            // M3
            bus.Subscribe(EventIds.MachineStateChanged, OnMachineStateChanged);
            bus.Subscribe(EventIds.MachineRemoved, OnMachineRemoved);
            bus.Subscribe(EventIds.ItemThroughPipe, OnItemThroughPipe);
            bus.Subscribe(EventIds.TaskCompleted, OnTaskCompleted);
            bus.Subscribe(EventIds.NetworkChanged, OnNetworkChanged);
            bus.Subscribe(EventIds.MutationCured, OnMutationCured);
            // M5
            bus.Subscribe(EventIds.AchievementUnlocked, OnAchievementUnlocked);
            // B2b
            bus.Subscribe(EventIds.WorkFailed, OnWorkFailed);
        }

        private void OnWorkFailed(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<WorkFailedPayload>(ev.Payload);
            Add(EventWorkFailed, p.Worker.Value, 0, p.Cell.X, p.Cell.Y, p.TaskKind, p.Reason, 0, false, 0);
        }

        private void OnAchievementUnlocked(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<AchievementUnlockedPayload>(ev.Payload);
            Add(EventAchievementUnlocked, ev.Target.Value, 0, 0, 0, p.Handle, p.AchievementRef,
                p.Category, false, 0);
        }

        private void OnMutationCured(in SimEvent ev)
        {
            Cell c = CellOf(ev.Target);
            Add(EventMutationCured, 0, ev.Target.Value, c.X, c.Y, 0, 0, ev.Value.ToIntRounded(), false, 0);
        }

        private void OnHit(in SimEvent ev)
        {
            HitInfoPayload p = _engine!.Arena.GetRef<HitInfoPayload>(ev.Payload);
            Cell c = CellOf(p.Target);
            Add(EventHit, ev.Source.Value, p.Target.Value, c.X, c.Y, 0, 0, ev.Value.ToIntRounded(), p.Crit != 0, 0);
        }

        private void OnDied(in SimEvent ev)
        {
            DeathPayload p = _engine!.Arena.GetRef<DeathPayload>(ev.Payload);
            Cell c = CellOf(p.Victim);
            Add(EventDeath, p.Killer.Value, p.Victim.Value, c.X, c.Y, 0, 0, 0, false, 0);
        }

        private void OnSpawned(in SimEvent ev)
        {
            SpawnPayload p = _engine!.Arena.GetRef<SpawnPayload>(ev.Payload);
            Add(EventSpawn, 0, ev.Target.Value, p.Cell.X, p.Cell.Y, 0, 0, p.RaceRef, false, 0);
        }

        private void OnLevelUp(in SimEvent ev)
        {
            LevelPayload p = _engine!.Arena.GetRef<LevelPayload>(ev.Payload);
            Cell c = CellOf(ev.Target);
            Add(EventLevelUp, 0, ev.Target.Value, c.X, c.Y, 0, 0, p.New, false, 0);
        }

        private void OnSkillCast(in SimEvent ev)
        {
            CastInfoPayload p = _engine!.Arena.GetRef<CastInfoPayload>(ev.Payload);
            Add(EventSkillCast, ev.Source.Value, p.Target.Value, p.Cell.X, p.Cell.Y, 0, 0, ev.Value.ToIntRounded(), false, 0);
        }

        private void OnItemTransferred(in SimEvent ev)
        {
            TransferInfoPayload p = _engine!.Arena.GetRef<TransferInfoPayload>(ev.Payload);
            Add(EventItemTransferred, p.From.Value, p.To.Value, 0, 0, p.ItemId, p.Qty, 0, false, p.Reason);
        }

        private void OnGathered(in SimEvent ev)
        {
            GatherResultPayload p = _engine!.Arena.GetRef<GatherResultPayload>(ev.Payload);
            Add(EventGathered, p.Actor.Value, 0, p.Cell.X, p.Cell.Y, p.ItemId, p.Qty, p.GatherableId, false, 0);
        }

        private void OnTerrainChanged(in SimEvent ev)
        {
            ChunkDiffPayload p = _engine!.Arena.GetRef<ChunkDiffPayload>(ev.Payload);
            Add(EventTerrainChanged, 0, 0, p.Chunk.X, p.Chunk.Y, 0, 0, 0, false, 0);
        }

        private void OnBlockChanged(in SimEvent ev)
        {
            BlockDiffPayload p = _engine!.Arena.GetRef<BlockDiffPayload>(ev.Payload);
            Add(EventBlockChanged, p.Actor.Value, 0, p.Cell.X, p.Cell.Y, 0, 0, p.NewId, false, p.OldId);
        }

        private void OnPhaseChanged(in SimEvent ev)
            => Add(EventPhaseChanged, 0, 0, 0, 0, 0, 0, ev.Value.ToIntRounded(), false, 0);

        private void OnProjectileHit(in SimEvent ev)
        {
            ProjHitPayload p = _engine!.Arena.GetRef<ProjHitPayload>(ev.Payload);
            Add(EventProjectileHit, ev.Source.Value, p.Hit.Value, p.Cell.X, p.Cell.Y, 0, 0, 0, false, 0);
        }

        private void OnNeedCritical(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<NeedChangedPayload>(ev.Payload);
            Add(EventNeedCritical, 0, ev.Target.Value, 0, 0, 0, 0, p.NeedKind, false, 0);
        }

        private void OnSeasonChanged(in SimEvent ev)
            => Add(EventSeasonChanged, 0, 0, 0, 0, 0, 0, ev.Value.ToIntRounded(), false, 0);

        private void OnWeatherChanged(in SimEvent ev)
            => Add(EventWeatherChanged, 0, 0, 0, 0, 0, 0, ev.Value.ToIntRounded(), false, 0);

        private void OnTamed(in SimEvent ev)
            => Add(EventTamed, ev.Source.Value, ev.Target.Value, 0, 0, 0, 0, ev.Value.ToIntRounded(), false, 0);

        private void OnKnowledgeUnlocked(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<KnowledgeInfoPayload>(ev.Payload);
            Add(EventKnowledgeUnlocked, ev.Source.Value, ev.Target.Value, 0, 0, p.KnowledgeId, p.Source, 0, false, 0);
        }

        private void OnCrafted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<CraftInfoPayload>(ev.Payload);
            Add(EventCrafted, ev.Source.Value, ev.Target.Value, 0, 0, p.OutputItemId, p.Count, p.RecipeRef, false, 0);
        }

        private void OnEquipped(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<EquipInfoPayload>(ev.Payload);
            Add(EventEquipped, ev.Source.Value, ev.Target.Value, 0, 0, p.ItemRef, p.Slot, p.Replaced, false, 0);
        }

        // ==================== M2 事件 ====================

        private void OnCropPlanted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<CropPlantedPayload>(ev.Payload);
            Add(EventCropPlanted, p.Owner.Value, 0, p.Cell.X, p.Cell.Y, p.CropId, 0, p.PlotId, false, 0);
        }

        private void OnCropGrown(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<CropGrowthPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventCropGrown, 0, 0, c.X, c.Y, p.CropId, p.Stage, p.PlotId, false, 0);
        }

        private void OnCropHarvested(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<HarvestedPayload>(ev.Payload);
            Cell c = CellOf(p.Actor);
            Add(EventCropHarvested, p.Actor.Value, 0, c.X, c.Y, p.CropId, p.Yield, p.PlotId,
                false, p.Flags != 0 ? 255 : p.Quality);
        }

        private void OnCropWithered(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<WitheredPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventCropWithered, 0, 0, c.X, c.Y, p.CropId, p.Reason, p.PlotId, false, 0);
        }

        private void OnCropRegrown(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<RegrownPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventCropRegrown, 0, 0, c.X, c.Y, p.CropId, 0, p.PlotId, false, 0);
        }

        private void OnCropPest(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<PestPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventCropPest, 0, 0, c.X, c.Y, 0, 0, p.PlotId, false, p.Severity.Raw);
        }

        private void OnFertilized(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<FertilizedPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventFertilized, ev.Source.Value, 0, c.X, c.Y, 0, 0, p.PlotId, false, p.Fertility.Raw);
        }

        private void OnPesticideApplied(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<PesticideAppliedPayload>(ev.Payload);
            Cell c = _engine.FarmPlots.GetPlot(p.PlotId).Cell;
            Add(EventPesticideApplied, ev.Source.Value, 0, c.X, c.Y, 0, 0, p.PlotId, false, p.Pest.Raw);
        }

        private void OnCropCrossed(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<CropCrossedPayload>(ev.Payload);
            Add(EventCropCrossed, ev.Source.Value, 0, 0, 0, p.CropId, 0,
                p.Yield.ToIntRounded(), false, 0);
        }

        private void OnEggLaid(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<EggPayload>(ev.Payload);
            Add(EventEggLaid, p.Owner.Value, p.Egg.Value, p.Cell.X, p.Cell.Y, p.RaceRef, 0,
                (int)Math.Min(int.MaxValue, p.HatchDueTick), false, 0);
        }

        private void OnEggHatched(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<OffspringPayload>(ev.Payload);
            Add(EventEggHatched, p.Owner.Value, 0, p.Cell.X, p.Cell.Y, p.RaceRef, 0, 0, false, 0);
        }

        private void OnQuestAccepted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<QuestInfoPayload>(ev.Payload);
            Add(EventQuestAccepted, ev.Target.Value, 0, 0, 0, p.QuestRef, 0, 0, false, 0);
        }

        private void OnQuestProgressed(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<ProgressInfoPayload>(ev.Payload);
            Add(EventQuestProgressed, ev.Target.Value, 0, 0, 0, p.QuestRef, p.Current, p.Target, false,
                p.ObjectiveIndex);
        }

        private void OnQuestCompleted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<QuestCompletePayload>(ev.Payload);
            Add(EventQuestCompleted, p.Owner.Value, 0, 0, 0, p.QuestRef, 0, 0, false, 0);
        }

        private void OnRewardGranted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<RewardPayload>(ev.Payload);
            Add(EventRewardGranted, ev.Target.Value, 0, 0, 0, p.QuestRef, 0, p.Exp, false, (int)p.PassiveId);
        }

        private void OnQuestBoardUpdated(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<QuestBoardPayload>(ev.Payload);
            Add(EventQuestBoardUpdated, 0, 0, 0, 0, 0, p.Count, 0, false, 0);
        }

        private void OnMoralityChanged(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<MoralityInfoPayload>(ev.Payload);
            Add(EventMoralityChanged, ev.Target.Value, 0, 0, 0, 0, 0, p.New, false, p.Old);
        }

        private void OnTradeCompleted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<TradeInfoPayload>(ev.Payload);
            Add(EventTradeCompleted, p.Actor.Value, 0, 0, 0, p.ItemId, p.Qty,
                p.UnitPrice.Raw, false, p.Kind);
        }

        // ==================== M3 事件 ====================

        private void OnMachineStateChanged(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<MachineStatePayload>(ev.Payload);
            Add(EventMachineState, 0, 0, 0, 0, (int)p.MachineId, (int)p.State, 0, false, 0);
        }

        private void OnMachineRemoved(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<MachineRemovedPayload>(ev.Payload);
            Add(EventMachineRemoved, 0, 0, p.Cell.X, p.Cell.Y, (int)p.MachineId, 0, 0, false, 0);
        }

        private void OnItemThroughPipe(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<PipeItemPayload>(ev.Payload);
            Add(EventItemThroughPipe, p.FromMachine, p.ToMachine, 0, 0, p.ItemId,
                ev.Value.ToIntRounded(), 0, false, p.Kind);
        }

        private void OnTaskCompleted(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<TaskResultPayload>(ev.Payload);
            Add(EventTaskCompleted, ev.Source.Value, p.Worker.Value, 0, 0, p.TaskType,
                p.Success ? 1 : 0, 0, false, 0);
        }

        private void OnNetworkChanged(in SimEvent ev)
        {
            var p = _engine!.Arena.GetRef<NetworkChangedPayload>(ev.Payload);
            Add(EventNetworkChanged, 0, 0, 0, 0, p.Kind, p.Added, p.Removed, false, 0);
        }

        private void Add(int kind, uint s, uint t, int x, int y, int item, int qty, int value, bool crit, int extra)
            => _events.Add(new Ev(kind, s, t, x, y, item, qty, value, crit, extra));

        private Cell CellOf(EntityId id)
        {
            if (_engine != null && id.IsValid && _engine.World.Exists(id) && _engine.World.Has<CompPosition>(id))
                return _engine.World.Get<CompPosition>(id).Cell;
            return default;
        }

        private string BuildEventsJson()
        {
            if (_events.Count == 0) return "[]";
            var sb = new StringBuilder(64 + _events.Count * 96);
            sb.Append('[');
            for (int i = 0; i < _events.Count; i++)
            {
                Ev e = _events[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"k\":").Append(e.Kind)
                  .Append(",\"s\":").Append(e.S)
                  .Append(",\"t\":").Append(e.T)
                  .Append(",\"x\":").Append(e.X)
                  .Append(",\"y\":").Append(e.Y)
                  .Append(",\"i\":").Append(e.Item)
                  .Append(",\"q\":").Append(e.Qty)
                  .Append(",\"v\":").Append(e.Value)
                  .Append(",\"c\":").Append(e.Crit ? "true" : "false")
                  .Append(",\"e\":").Append(e.Extra)
                  .Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        // ==================== C1 命令 ====================

        public void command(int type, int actor, int a, int b, int payload)
            => _engine?.EnqueueCommand(new SimCommand((ushort)type, new EntityId((uint)actor), a, b, (uint)payload));

        public void move_to(int x, int y) => Cmd(CommandIds.MoveTo, x, y);
        /// <summary>翻滚(dx/dy ∈ -1..1;0,0 = 当前朝向)。</summary>
        public void dodge(int dx, int dy) => Cmd(CommandIds.DodgeRoll, dx, dy);
        /// <summary>对 NPC 发起对话(模拟层 0x199 事实;对话内容由数据表提供)。</summary>
        public void talk_to(int npc) => Cmd(CommandIds.TalkTo, npc, 0);
        public void stop_move() => Cmd(CommandIds.StopMove, 0, 0);
        public void basic_attack(int target) => Cmd(CommandIds.BasicAttack, target, 0);
        /// <summary>单击立即打一下,再进入自动平 A 冷却。</summary>
        public void basic_attack_now(int target) => Cmd(CommandIds.BasicAttackNow, target, 0);
        public void cast_skill(int slot, int dir8) => Cmd(CommandIds.CastSkill, slot, dir8);
        public void gather(int x, int y, int tool) => Cmd(CommandIds.Gather, x, y, tool);
        public void place_block(int x, int y, int block) => Cmd(CommandIds.PlaceBlock, x, y, block);
        public void remove_block(int x, int y, int tool = 0)
            => Cmd(CommandIds.RemoveBlock, x, y, tool);
        public void use_item(int item) => Cmd(CommandIds.UseItem, item, 0);
        public void stop_attack() => Cmd(CommandIds.StopAttack, 0, 0);
        public void drop_item(int item, int qty) => Cmd(CommandIds.DropItem, item, qty);
        public void equip(int item) => Cmd(CommandIds.Equip, item, 0);
        public void unequip(int slot) => Cmd(CommandIds.Unequip, slot, 0);
        public void craft(int recipe, int count) => Cmd(CommandIds.Craft, recipe, count);
        public void tame(int target, int tool) => Cmd(CommandIds.TameAttempt, target, tool);
        public void breed(int a, int b) => Cmd(CommandIds.BreedRequest, a, b);
        public void trade(int item, int qty) => Cmd(CommandIds.TradeAction, item, qty, 0);
        public void trade_buy(int item, int qty) => Cmd(CommandIds.TradeAction, item, qty, 0);
        public void trade_sell(int item, int qty) => Cmd(CommandIds.TradeAction, item, qty, 1);
        public void trade_buy_at(int town, int item, int qty)
            => Cmd(CommandIds.TradeAtTown, town, item, PackQty(qty, 0));
        public void trade_sell_at(int town, int item, int qty)
            => Cmd(CommandIds.TradeAtTown, town, item, PackQty(qty, 1));
        public void trade_sell_at_quality(int town, int item, int qty, int quality)
            => Cmd(CommandIds.TradeAtTownQuality, town, item, PackQtyQuality(qty, 1, quality));
        private static int PackQty(int qty, int kind)
            => (Math.Clamp(qty, 1, 0xFFFFFF) & 0xFFFFFF) | ((kind & 0xFF) << 24);
        private static int PackQtyQuality(int qty, int kind, int quality)
            => (Math.Clamp(qty, 1, 0xFFFFF) & 0xFFFFF)
               | ((kind & 1) << 20)
               | ((Math.Clamp(quality, 0, 3) & 3) << 24);

        // M2 农业/任务
        public void plant(int x, int y, int seed) => Cmd(CommandIds.Plant, x, y, seed);
        public void harvest(int x, int y) => Cmd(CommandIds.Harvest, x, y);
        public void water(int x, int y) => Cmd(CommandIds.Water, x, y);
        public void fertilize(int x, int y) => Cmd(CommandIds.Fertilize, x, y);
        public void pesticide(int x, int y) => Cmd(CommandIds.Pesticide, x, y);
        public void cross_plots(int plotA, int plotB) => Cmd(CommandIds.CropCross, plotA, plotB);
        public void quest_accept_board(int index) => Cmd(CommandIds.QuestAccept, 0, index, 0);
        public void quest_accept_ref(int quest) => Cmd(CommandIds.QuestAccept, quest, 0xFFFF, 0);

        // M3 自动化 / 小队
        public void machine_place(int x, int y, int machineRef)
            => Cmd(CommandIds.MachinePlace, x, y, machineRef);

        /// <summary>放置机器并指定朝向(rot 0..3;高位编码进 payload)。</summary>
        public void machine_place_rot(int x, int y, int machineRef, int rot)
            => Cmd(CommandIds.MachinePlace, x, y, machineRef | ((rot & 3) << 16));
        public void machine_remove(int x, int y) => Cmd(CommandIds.MachineRemove, x, y, 0);
        public void machine_insert(int machineId, int item, int qty)
            => Cmd(CommandIds.MachineInsert, machineId, item, qty);
        public void machine_extract(int machineId, int item, int qty)
            => Cmd(CommandIds.MachineExtract, machineId, item, qty);
        public void machine_connect(int a, int b, int kind)
            => Cmd(CommandIds.MachineConnect, a, b, kind);
        public void machine_toggle(int machineId) => Cmd(CommandIds.MachineToggle, machineId, 0, 0);
        public void assign_task(int entity, int taskType, int target = 0)
            => Cmd(CommandIds.AssignTask, entity, taskType, target);
        public void squad_order_cell(int member, int x, int y)
            => Cmd(CommandIds.SquadOrderCell, x, y, member);
        public void squad_order(int member, int order, int target = 0)
            => Cmd(CommandIds.SquadOrder, order, target, member);

        private void Cmd(ushort type, int a, int b, int payload = 0)
        {
            if (_engine == null) return;
            _engine.EnqueueCommand(new SimCommand(type, _engine.Player, a, b, (uint)payload));
        }

    }
}
