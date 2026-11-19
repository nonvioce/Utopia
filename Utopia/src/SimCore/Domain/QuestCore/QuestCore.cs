using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.QuestCore
{
    /// <summary>任务查询接口(04 §4.13):任务状态只读视图。</summary>
    public interface IQuestQuery
    {
        /// <summary>任务状态(0 未接 / 1 进行中 / 2 已完成)。</summary>
        byte State(EntityId owner, ushort questRef);

        /// <summary>目标进度。</summary>
        int Objective(EntityId owner, ushort questRef, byte index);

        /// <summary>是否已完成。</summary>
        bool IsCompleted(EntityId owner, ushort questRef);
    }

    /// <summary>动态任务板条目只读视图(M2)。</summary>
    public readonly struct QuestBoardView
    {
        public readonly int Index;
        public readonly ushort QuestRef;
        public readonly QuestObjectiveType Type;
        public readonly ushort TargetRef;
        public readonly int Count;
        public readonly ushort RewardItem;
        public readonly int RewardExp;
        public readonly bool Taken;

        public QuestBoardView(int index, ushort questRef, QuestObjectiveType type, ushort targetRef,
            int count, ushort rewardItem, int rewardExp, bool taken)
        {
            Index = index;
            QuestRef = questRef;
            Type = type;
            TargetRef = targetRef;
            Count = count;
            RewardItem = rewardItem;
            RewardExp = rewardExp;
            Taken = taken;
        }
    }

    /// <summary>任务实例只读视图(M2:当前阶段首个目标,UI 展示用)。</summary>
    public readonly struct QuestInstanceView
    {
        public readonly ushort QuestRef;
        public readonly byte Stage;
        public readonly bool Completed;
        public readonly QuestObjectiveType Type;
        public readonly ushort TargetRef;
        public readonly int Current;
        public readonly int Target;

        public QuestInstanceView(ushort questRef, byte stage, bool completed,
            QuestObjectiveType type, ushort targetRef, int current, int target)
        {
            QuestRef = questRef;
            Stage = stage;
            Completed = completed;
            Type = type;
            TargetRef = targetRef;
            Current = current;
            Target = target;
        }
    }

    /// <summary>
    /// QuestCore(04 §4.13):任务状态机、目标推进、奖励发放;主线纯引导无强制(v0.3),
    /// 动态任务模板生成(公告板每游戏日抽参数刷新)。
    ///
    /// <para><b>顺位 11</b>(最后):完成判定/奖励发放按 questRef 升序批量执行;目标推进由订阅
    /// 事实在发布点即时计数。订阅:0x12A 击杀、0x168 收集、0x199 对话、0x119 建造、
    /// 0x14A 收获、0x1C8 采集(v0.3)、0x178 交易。</para>
    ///
    /// <para><b>奖励三通道</b>:经验 0x105、物品 0x160、Boss 天赋被动 0x103(主线天赋途径,
    /// 内容设计 4.5);全部成功才发 0x1BB。</para>
    /// </summary>
    public sealed partial class QuestCore : IQuestQuery, ISaveSource
    {
        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;

        /// <summary>道德查询(M2:通缉状态不再发放任务;构造序在 QuestCore 之后注入)。</summary>
        private DomainMorality.IMoralityQuery? _morality;

        /// <summary>任务实例:持有者 → (任务句柄 → 实例)。</summary>
        private readonly Dictionary<EntityId, Dictionary<ushort, QuestInstance>> _quests =
            new Dictionary<EntityId, Dictionary<ushort, QuestInstance>>();

        /// <summary>动态任务板(最多 3 条,每游戏日刷新)。</summary>
        private readonly List<BoardOffer> _board = new List<BoardOffer>(3);

        /// <summary>任务板随机流(Fork(QuestBoard))。</summary>
        private RngStream _boardRng;

        private ulong _tick;

        private sealed class QuestInstance
        {
            public ushort QuestRef;
            public byte Stage;               // 当前阶段(0 起)
            public int[] Counts = null!;     // 当前阶段各目标计数(构造时必赋值)
            public bool Completed;
            // 动态任务实例参数(0 = 用模板值)
            public ushort DynamicTarget;
            public int DynamicCount;
            public ushort DynamicRewardItem;
            public int DynamicRewardExp;
        }

        private sealed class BoardOffer
        {
            public ushort QuestRef;
            public QuestObjectiveType Type;
            public ushort TargetRef;
            public int Count;
            public ushort RewardItem;
            public int RewardExp;
            public bool Taken;
        }

        public QuestCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _boardRng = RngStream.Create(worldSeed).Fork(RngSalts.QuestBoard);
        }

        /// <summary>注入道德查询(M2)。</summary>
        public void SetMoralityQuery(DomainMorality.IMoralityQuery morality) => _morality = morality;

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        /// <summary>顺位 11 槽位:完成判定由事件驱动即时结算;每游戏日刷新动态任务板。</summary>
        public void Tick()
        {
            if (_tick != 0 && _tick % (ulong)SimClock.TicksPerDay == 0)
                RefreshBoard();
        }

        /// <summary>开档初始化任务板(SimEngine.StartNewGame 调用)。</summary>
        public void EnsureBoard()
        {
            if (_board.Count == 0) RefreshBoard();
        }

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>0x1B0 QuestAcceptRequest:前置完成/未接取 → 建状态 → 0x1B8。主线无强制(v0.3:无时限无惩罚)。</summary>
        public void OnQuestAcceptRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<QuestAcceptPayload>(ev.Payload);

            // 道德后果(M2):敌视/通缉后不再发放任务
            if (_morality != null && _morality.State(actor) >= DomainMorality.MoralityState.Hostile)
            {
                SimLog.Debug($"0x1B0 拒绝:{actor} 道德状态禁止接取任务");
                return;
            }

            if (!TryResolveBoardOffer(in payload, out BoardOffer? offer, out ushort questRef)) return;

            if (!_content.TryGetQuest(questRef, out QuestDto dto) || dto.Stages.Length == 0)
            {
                SimLog.Debug($"0x1B0 拒绝:任务句柄 {questRef} 不存在或无阶段");
                return;
            }
            byte state = State(actor, questRef);
            if (state == 1)
            {
                SimLog.Debug($"0x1B0 拒绝:{actor} 任务 {questRef} 已接取");
                return;
            }
            // 动态委托可重复接取(完成记录在接取时重置);手写支线/主线仅一次
            if (state == 2 && dto.Chain != QuestChain.Dynamic)
            {
                SimLog.Debug($"0x1B0 拒绝:{actor} 任务 {questRef} 已完成");
                return;
            }
            if (!PrerequisitesMet(actor, in dto)) return;

            if (!_quests.TryGetValue(actor, out Dictionary<ushort, QuestInstance>? owned))
            {
                owned = new Dictionary<ushort, QuestInstance>();
                _quests.Add(actor, owned);
            }
            var instance = new QuestInstance
            {
                QuestRef = questRef,
                Stage = 0,
                Counts = new int[dto.Stages[0].Objectives.Length],
                Completed = false,
            };
            if (state == 2) owned.Remove(questRef); // 动态委托重接:覆盖旧完成记录
            if (offer != null)
            {
                instance.DynamicTarget = offer.TargetRef;
                instance.DynamicCount = offer.Count;
                instance.DynamicRewardItem = offer.RewardItem;
                instance.DynamicRewardExp = offer.RewardExp;
                offer.Taken = true;
            }
            owned.Add(questRef, instance);

            var accepted = new QuestInfoPayload(questRef, payload.Giver);
            uint h = _arena.Alloc(accepted);
            _bus.Publish(SimEvent.Broadcast(EventIds.QuestAccepted, actor, ev.Source, Fp32.FromInt(questRef), h));
        }

        /// <summary>
        /// 原 OnQuestAcceptRequest 任务板段:解析 BoardIndex(0xFF = 直接指定句柄)。
        /// **不取走条目**:本方法只读 `_board` 并回填 <paramref name="offer"/>,
        /// `offer.Taken = true` 由调用方在后续全部校验(句柄/状态/前置)通过后才设置,
        /// 被拒绝的接取不会消耗任务板条目。
        /// </summary>
        private bool TryResolveBoardOffer(in QuestAcceptPayload payload, out BoardOffer? offer, out ushort questRef)
        {
            offer = null;
            questRef = payload.QuestRef;
            if (payload.BoardIndex != 0xFF)
            {
                if (payload.BoardIndex >= _board.Count)
                {
                    SimLog.Debug($"0x1B0 拒绝:任务板条目 {payload.BoardIndex} 不存在");
                    return false;
                }
                offer = _board[payload.BoardIndex];
                if (offer.Taken)
                {
                    SimLog.Debug($"0x1B0 拒绝:任务板条目 {payload.BoardIndex} 已被接取");
                    return false;
                }
                questRef = offer.QuestRef;
            }
            return true;
        }

        /// <summary>原 OnQuestAcceptRequest 前置检查段:全部前置任务已完成(0 = 占位跳过)。</summary>
        private bool PrerequisitesMet(EntityId actor, in QuestDto dto)
        {
            for (int i = 0; i < dto.Prerequisites.Length; i++)
            {
                ushort prereq = dto.Prerequisites[i];
                if (prereq != 0 && !IsCompleted(actor, prereq))
                {
                    SimLog.Debug($"0x1B0 拒绝:前置任务 {prereq} 未完成");
                    return false;
                }
            }
            return true;
        }

        /// <summary>0x1B1 QuestProgressRequest:对话选项推进(目标索引 0xFF = 推进阶段)。</summary>
        public void OnQuestProgressRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<QuestProgressPayload>(ev.Payload);
            if (!_quests.TryGetValue(actor, out Dictionary<ushort, QuestInstance>? owned)
                || !owned.TryGetValue(payload.QuestRef, out QuestInstance? instance)
                || instance.Completed)
                return;

            if (payload.ObjectiveIndex == 0xFF)
            {
                AdvanceStage(actor, instance); // 对话推进阶段
                return;
            }
            if (payload.Value <= 0) return; // 负进度/零进度不改变任务状态
            if (payload.ObjectiveIndex < instance.Counts.Length)
            {
                long sum = (long)instance.Counts[payload.ObjectiveIndex] + payload.Value;
                instance.Counts[payload.ObjectiveIndex] = (int)Math.Min(sum, int.MaxValue);
            }

            var info = new ProgressInfoPayload(payload.QuestRef, payload.ObjectiveIndex,
                payload.ObjectiveIndex < instance.Counts.Length ? instance.Counts[payload.ObjectiveIndex] : 0, 0);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.QuestProgressed, actor, ev.Source, Fp32.Zero, h));
        }

        // ==================== 事实订阅(目标推进,发布点即时计数) ====================

        /// <summary>0x12A 击杀 → kill 目标。</summary>
        public void OnKill(in SimEvent ev)
        {
            if (!ev.Source.IsValid) return;
            AdvanceObjective(ev.Source, QuestObjectiveType.Kill, 1, 0, 1);
        }

        /// <summary>0x168 物品转移 → collect 目标(入包为正)。</summary>
        public void OnItemTransferred(in SimEvent ev)
        {
            var info = _arena.GetRef<DomainItem.TransferInfoPayload>(ev.Payload);
            if (!info.To.IsValid || info.Qty <= 0) return;
            AdvanceObjective(info.To, QuestObjectiveType.Collect, info.ItemId, info.Qty, 1);
        }

        /// <summary>0x199 对话 → talk 目标(M4;目标为空 = 任意 NPC)。</summary>
        public void OnDialogueStarted(in SimEvent ev)
        {
            if (!ev.Source.IsValid) return;
            AdvanceObjective(ev.Source, QuestObjectiveType.Talk, 0, 1, 1);
        }

        /// <summary>0x1C8 采集 → gather 目标(v0.3)。</summary>
        public void OnGathered(in SimEvent ev)
        {
            var info = _arena.GetRef<GatherResultPayloadForQuest>(ev.Payload);
            if (!info.Actor.IsValid) return;
            AdvanceObjective(info.Actor, QuestObjectiveType.Gather, info.GatherableId, info.Qty, 1);
        }

        /// <summary>0x119 建造 → build 目标。</summary>
        public void OnBlockChanged(in SimEvent ev)
        {
            var diff = _arena.GetRef<BlockDiffForQuest>(ev.Payload);
            if (!diff.Actor.IsValid) return;
            AdvanceObjective(diff.Actor, QuestObjectiveType.Build, diff.NewId, 1, 1);
        }

        /// <summary>0x14A 收获 → harvest 目标(第一版:并入 collect 语义)。</summary>
        public void OnCropHarvested(in SimEvent ev)
        {
            var info = _arena.GetRef<HarvestedForQuest>(ev.Payload);
            if (!info.Actor.IsValid) return;
            AdvanceObjective(info.Actor, QuestObjectiveType.Collect, info.CropId, info.Yield, 1);
        }

        /// <summary>0x178 交易 → trade 目标(第一版:并入 collect 语义)。</summary>
        public void OnTradeCompleted(in SimEvent ev)
        {
            var info = _arena.GetRef<TradeInfoForQuest>(ev.Payload);
            if (!info.Actor.IsValid) return;
            AdvanceObjective(info.Actor, QuestObjectiveType.Collect, info.ItemId, info.Qty, 1);
        }

        /// <summary>目标推进:该持有者全部进行中任务的匹配目标 +value;阶段完成 → 下一阶段/完成。</summary>
        private void AdvanceObjective(EntityId owner, QuestObjectiveType type, ushort targetRef, int value, byte source)
        {
            if (value <= 0) return; // 负值/零值不推进(防止外部事件回退任务进度)
            if (!_quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned)) return;
            foreach (KeyValuePair<ushort, QuestInstance> kv in owned)
            {
                QuestInstance instance = kv.Value;
                if (instance.Completed) continue;
                if (!_content.TryGetQuest(instance.QuestRef, out QuestDto dto)) continue;
                QuestStageSpec stage = dto.Stages[instance.Stage];
                for (int i = 0; i < stage.Objectives.Length; i++)
                {
                    QuestObjectiveSpec obj = stage.Objectives[i];
                    if (obj.Type != type) continue;
                    ushort expected = EffectiveTarget(instance, stage, i);
                    if (expected != 0 && expected != targetRef) continue; // 0 = 任意目标
                    int needed = EffectiveCount(instance, stage, i);
                    int old = instance.Counts[i];
                    instance.Counts[i] = (int)Math.Min((long)old + value, needed);
                    if (instance.Counts[i] != old)
                    {
                        var info = new ProgressInfoPayload(instance.QuestRef, (byte)i, instance.Counts[i], needed);
                        uint h = _arena.Alloc(info);
                        _bus.Publish(SimEvent.Broadcast(EventIds.QuestProgressed, owner, default, Fp32.Zero, h));
                    }
                }
                CheckStageComplete(owner, instance, dto);
            }
        }

        /// <summary>阶段完成判定:全部目标达标 → 发阶段奖励 → 下一阶段或 0x1BA。</summary>
        private void CheckStageComplete(EntityId owner, QuestInstance instance, in QuestDto dto)
        {
            QuestStageSpec stage = dto.Stages[instance.Stage];
            for (int i = 0; i < stage.Objectives.Length; i++)
                if (instance.Counts[i] < EffectiveCount(instance, stage, i)) return;

            GrantReward(owner, instance, dto, stage.Reward, instance.Stage);
            instance.Stage++;
            if (instance.Stage >= dto.Stages.Length)
            {
                instance.Completed = true;
                var complete = new QuestCompletePayload(instance.QuestRef, owner);
                uint h = _arena.Alloc(complete);
                _bus.Publish(SimEvent.Broadcast(EventIds.QuestCompleted, owner, default, Fp32.FromInt(instance.QuestRef), h));

                // 完成任务 = 帮助 NPC(M2 道德正向来源)
                var act = new ActReportPayload(ActTypes.Help, default, instance.QuestRef);
                uint ah = _arena.Alloc(act);
                _bus.Publish(SimEvent.Directed(EventIds.ActReportRequest, owner, owner, Fp32.Zero, ah));
            }
            else
            {
                instance.Counts = new int[dto.Stages[instance.Stage].Objectives.Length];
            }
        }

        /// <summary>目标有效引用(动态实例覆盖第 0 目标)。</summary>
        private static ushort EffectiveTarget(QuestInstance instance, in QuestStageSpec stage, int index)
        {
            if (index == 0 && instance.DynamicTarget != 0) return instance.DynamicTarget;
            return stage.Objectives[index].TargetRef;
        }

        /// <summary>目标有效数量(动态实例覆盖第 0 目标)。</summary>
        private static int EffectiveCount(QuestInstance instance, in QuestStageSpec stage, int index)
        {
            if (index == 0 && instance.DynamicCount > 0) return instance.DynamicCount;
            return stage.Objectives[index].Count;
        }

        private void AdvanceStage(EntityId owner, QuestInstance instance)
        {
            if (!_content.TryGetQuest(instance.QuestRef, out QuestDto dto)) return;
            CheckStageComplete(owner, instance, dto); // 对话推进 = 视为当前阶段目标全部达成(教学链用)
        }

        /// <summary>奖励三通道:经验 0x105、物品 0x160、Boss 天赋被动 0x103 → 0x1BB。</summary>
        private void GrantReward(EntityId owner, QuestInstance instance, in QuestDto dto,
            in QuestRewardSpec reward, int stageIndex)
        {
            int exp = stageIndex == 0 && instance.DynamicRewardExp > 0
                ? instance.DynamicRewardExp : reward.Exp;
            if (exp > 0)
            {
                var grant = new DomainEntity.ExpGrantPayload(exp, 0);
                uint eh = _arena.Alloc(grant);
                _bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, owner, default, Fp32.FromInt(exp), eh));
            }

            if (stageIndex == 0 && instance.DynamicRewardItem != 0)
            {
                var transfer = new DomainItem.TransferPayload(default, owner, instance.DynamicRewardItem, 1,
                    DomainItem.TransferReasons.Reward);
                uint th = _arena.Alloc(transfer);
                _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, owner, default, Fp32.Zero, th));
            }
            else
            {
                for (int i = 0; i < reward.Items.Length; i++)
                {
                    var transfer = new DomainItem.TransferPayload(default, owner, reward.Items[i], 1,
                        DomainItem.TransferReasons.Reward);
                    uint th = _arena.Alloc(transfer);
                    _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, owner, default, Fp32.Zero, th));
                }
            }
            if (reward.PassiveId != 0)
            {
                var passive = new DomainEntity.PassiveChangePayload(reward.PassiveId, 0, (byte)PassiveSourceKind.Talent);
                uint ph = _arena.Alloc(passive);
                _bus.Publish(SimEvent.Directed(EventIds.PassiveChangeRequest, owner, default, Fp32.Zero, ph));
            }

            var info = new RewardPayload(instance.QuestRef, exp, reward.PassiveId);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.RewardGranted, owner, default, Fp32.FromInt(exp), h));
        }

        // ==================== IQuestQuery 实现 ====================

        public byte State(EntityId owner, ushort questRef)
        {
            if (!_quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned)
                || !owned.TryGetValue(questRef, out QuestInstance? instance))
                return 0;
            return instance.Completed ? (byte)2 : (byte)1;
        }

        public int Objective(EntityId owner, ushort questRef, byte index)
        {
            if (!_quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned)
                || !owned.TryGetValue(questRef, out QuestInstance? instance)
                || index >= instance.Counts.Length)
                return 0;
            return instance.Counts[index];
        }

        public bool IsCompleted(EntityId owner, ushort questRef) => State(owner, questRef) == 2;

        // ==================== 表现层只读视图(M2) ====================

        /// <summary>任务板条目数。</summary>
        public int BoardCount => _board.Count;

        /// <summary>任务板条目(0 &lt;= index &lt; BoardCount)。</summary>
        public QuestBoardView BoardAt(int index)
        {
            if (index < 0 || index >= _board.Count) return default;
            BoardOffer offer = _board[index];
            return new QuestBoardView(index, offer.QuestRef, offer.Type, offer.TargetRef,
                offer.Count, offer.RewardItem, offer.RewardExp, offer.Taken);
        }

        /// <summary>持有者的任务实例数(含已完成;按 questRef 升序枚举)。</summary>
        public int InstanceCount(EntityId owner)
            => _quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned) ? owned.Count : 0;

        /// <summary>按 questRef 升序取第 index 个任务句柄(0 = 越界)。</summary>
        public ushort InstanceQuestAt(EntityId owner, int index)
        {
            if (!_quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned)) return 0;
            if (index < 0 || index >= owned.Count) return 0;
            var refs = new List<ushort>(owned.Keys);
            refs.Sort();
            return refs[index];
        }

        /// <summary>任务实例视图(当前阶段首个目标;完成 = 空目标)。</summary>
        public bool TryGetInstance(EntityId owner, ushort questRef, out QuestInstanceView view)
        {
            view = default;
            if (!_quests.TryGetValue(owner, out Dictionary<ushort, QuestInstance>? owned)
                || !owned.TryGetValue(questRef, out QuestInstance? instance)
                || !_content.TryGetQuest(questRef, out QuestDto dto))
                return false;

            if (instance.Completed || instance.Stage >= dto.Stages.Length)
            {
                view = new QuestInstanceView(questRef, instance.Stage, true, QuestObjectiveType.Collect, 0, 0, 0);
                return true;
            }
            QuestStageSpec stage = dto.Stages[instance.Stage];
            if (stage.Objectives.Length == 0)
            {
                view = new QuestInstanceView(questRef, instance.Stage, false, QuestObjectiveType.Collect, 0, 0, 0);
                return true;
            }
            view = new QuestInstanceView(questRef, instance.Stage, false, stage.Objectives[0].Type,
                EffectiveTarget(instance, stage, 0), instance.Counts.Length > 0 ? instance.Counts[0] : 0,
                EffectiveCount(instance, stage, 0));
            return true;
        }

        // ==================== ISaveSource(06 §6.9:任务实例) ====================

        /// <summary>写出:任务实例(owner → 任务 → 阶段/计数/完成)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("quests");
            var owners = new JsonObject();
            foreach (KeyValuePair<EntityId, Dictionary<ushort, QuestInstance>> kv in _quests)
            {
                var list = new JsonArray();
                foreach (KeyValuePair<ushort, QuestInstance> q in kv.Value)
                {
                    var counts = new JsonArray();
                    for (int i = 0; i < q.Value.Counts.Length; i++) counts.Add(q.Value.Counts[i]);
                    list.Add(new JsonObject
                    {
                        ["ref"] = (int)q.Key, ["stage"] = (int)q.Value.Stage, ["counts"] = counts,
                        ["done"] = q.Value.Completed,
                        ["dt"] = (int)q.Value.DynamicTarget, ["dc"] = q.Value.DynamicCount,
                        ["dri"] = (int)q.Value.DynamicRewardItem, ["dre"] = q.Value.DynamicRewardExp,
                    });
                }
                owners[kv.Key.Value.ToString()] = list;
            }
            s["owners"] = owners;

            var board = new JsonArray();
            for (int i = 0; i < _board.Count; i++)
            {
                BoardOffer offer = _board[i];
                board.Add(new JsonObject
                {
                    ["q"] = (int)offer.QuestRef, ["type"] = (int)offer.Type,
                    ["target"] = (int)offer.TargetRef, ["count"] = offer.Count,
                    ["reward"] = (int)offer.RewardItem, ["exp"] = offer.RewardExp,
                    ["taken"] = offer.Taken,
                });
            }
            s["board"] = board;
            (ulong b0, ulong b1) = _boardRng.State;
            s["board_rng"] = new JsonObject { ["s0"] = b0, ["s1"] = b1 };
        }

    }

    /// <summary>0x1B0 QuestAcceptRequest 载荷(04 §4.13;M2 增任务板索引)。</summary>
    public readonly struct QuestAcceptPayload
    {
        public readonly ushort QuestRef;
        public readonly EntityId Giver;
        /// <summary>任务板条目索引(0xFF = 直接接取 questRef)。</summary>
        public readonly byte BoardIndex;

        public QuestAcceptPayload(ushort questRef, EntityId giver, byte boardIndex = 0xFF)
        {
            QuestRef = questRef;
            Giver = giver;
            BoardIndex = boardIndex;
        }
    }

    /// <summary>0x1BC QuestBoardUpdated 载荷(M2)。</summary>
    public readonly struct QuestBoardPayload
    {
        public readonly byte Count;

        public QuestBoardPayload(byte count) { Count = count; }
    }

    /// <summary>0x1B1 QuestProgressRequest 载荷(04 §4.13)。</summary>
    public readonly struct QuestProgressPayload
    {
        public readonly ushort QuestRef;
        public readonly byte ObjectiveIndex; // 0xFF = 对话推进阶段
        public readonly int Value;

        public QuestProgressPayload(ushort questRef, byte objectiveIndex, int value)
        {
            QuestRef = questRef;
            ObjectiveIndex = objectiveIndex;
            Value = value;
        }
    }

    /// <summary>0x1B8 QuestAccepted 载荷。</summary>
    public readonly struct QuestInfoPayload
    {
        public readonly ushort QuestRef;
        public readonly EntityId Giver;

        public QuestInfoPayload(ushort questRef, EntityId giver)
        {
            QuestRef = questRef;
            Giver = giver;
        }
    }

    /// <summary>0x1B9 QuestProgressed 载荷。</summary>
    public readonly struct ProgressInfoPayload
    {
        public readonly ushort QuestRef;
        public readonly byte ObjectiveIndex;
        public readonly int Current;
        public readonly int Target;

        public ProgressInfoPayload(ushort questRef, byte objectiveIndex, int current, int target)
        {
            QuestRef = questRef;
            ObjectiveIndex = objectiveIndex;
            Current = current;
            Target = target;
        }
    }

    /// <summary>0x1BA QuestCompleted 载荷。</summary>
    public readonly struct QuestCompletePayload
    {
        public readonly ushort QuestRef;
        public readonly EntityId Owner;

        public QuestCompletePayload(ushort questRef, EntityId owner)
        {
            QuestRef = questRef;
            Owner = owner;
        }
    }

    /// <summary>0x1BB RewardGranted 载荷(物品奖励已经 0x160 落地,不重复承载)。</summary>
    public readonly struct RewardPayload
    {
        public readonly ushort QuestRef;
        public readonly int Exp;
        public readonly uint PassiveId;

        public RewardPayload(ushort questRef, int exp, uint passiveId)
        {
            QuestRef = questRef;
            Exp = exp;
            PassiveId = passiveId;
        }
    }

    // ---- 跨域载荷读取桥(QuestCore 订阅外部事实;载荷类型引用 Infra/各域中立定义,这里用兼容视图)----

    /// <summary>0x1C8 Gathered 载荷读取视图(与 GatheringCore.GatherResultPayload 布局一致)。</summary>
    public readonly struct GatherResultPayloadForQuest
    {
        public readonly Cell Cell;
        public readonly ushort GatherableId;
        public readonly ushort ItemId;
        public readonly int Qty;
        public readonly EntityId Actor;

        public GatherResultPayloadForQuest(Cell cell, ushort gatherableId, ushort itemId, int qty, EntityId actor)
        {
            Cell = cell;
            GatherableId = gatherableId;
            ItemId = itemId;
            Qty = qty;
            Actor = actor;
        }
    }

    /// <summary>0x119 BlockChanged 载荷读取视图(与 WorldCore.BlockDiffPayload 布局一致)。</summary>
    public readonly struct BlockDiffForQuest
    {
        public readonly Cell Cell;
        public readonly ushort OldId;
        public readonly ushort NewId;
        public readonly EntityId Actor;

        public BlockDiffForQuest(Cell cell, ushort oldId, ushort newId, EntityId actor)
        {
            Cell = cell;
            OldId = oldId;
            NewId = newId;
            Actor = actor;
        }
    }

    /// <summary>0x14A CropHarvested 载荷读取视图(与 FarmCore.HarvestedPayload 布局一致)。</summary>
    public readonly struct HarvestedForQuest
    {
        public readonly int PlotId;
        public readonly ushort CropId;
        public readonly int Yield;
        public readonly EntityId Actor;

        public HarvestedForQuest(int plotId, ushort cropId, int yield, EntityId actor)
        {
            PlotId = plotId;
            CropId = cropId;
            Yield = yield;
            Actor = actor;
        }
    }

    /// <summary>0x178 TradeCompleted 载荷读取视图(与 EconomyCore.TradeInfoPayload 布局一致)。</summary>
    public readonly struct TradeInfoForQuest
    {
        public readonly EntityId Actor;
        public readonly uint TownId;
        public readonly ushort ItemId;
        public readonly int Qty;
        public readonly Fp32 UnitPrice;
        public readonly byte Kind;

        public TradeInfoForQuest(EntityId actor, uint townId, ushort itemId, int qty, Fp32 unitPrice, byte kind)
        {
            Actor = actor;
            TownId = townId;
            ItemId = itemId;
            Qty = qty;
            UnitPrice = unitPrice;
            Kind = kind;
        }
    }
}
