using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AICore
{
    /// <summary>
    /// 显式派令终止原因(0x198 TaskCompleted 载荷 <see cref="TaskResultPayload.Reason"/>,B2b-1c)。
    /// 0 保留为「未分类/成功」,新增原因只在末尾追加。
    /// </summary>
    public static class ExplicitDropReasons
    {
        /// <summary>未分类/成功。</summary>
        public const byte None = 0;
        /// <summary>工作区内已无可取用的生产目标。</summary>
        public const byte NoTarget = 1;
        /// <summary>目标被其他队友占用或处于失败冷却。</summary>
        public const byte TargetOccupied = 2;
        /// <summary>走不到(长时间无进展且无路径)。</summary>
        public const byte Unreachable = 3;
        /// <summary>预算超时(队首起超过 <see cref="AICore.ExplicitTaskBudgetTicks"/>)。</summary>
        public const byte Timeout = 4;
    }

    /// <summary>
    /// B2b-1c 显式派令调度:玩家派令(优先级 &gt; 0)优先执行,每
    /// <see cref="ExplicitYieldPeriod"/> 次决策让位给自主农活一次;尝试/时长双预算兜底终止,
    /// 避免「区内有目标但全被占用」时无限等待(旧行为)。
    ///
    /// <para><b>让位相位口径</b>:AICore 每实体每 <see cref="UtilityInterval"/> tick 才处理一次
    /// (id%10 分桶)。若直接用 <c>(tick + id) % 5</c>,同一实体的余数是常量
    /// (id%5==0 恒让位、否则永不让位),轮转不成立;因此按「本实体的第几次决策」对齐:
    /// <c>(tick / UtilityInterval + id) % ExplicitYieldPeriod</c> 每 5 个决策机会让位 1 次,
    /// 并按 id 错开相位——与 1/5 的设计比例一致。</para>
    ///
    /// <para>预算只作用于队首为显式任务(优先级 &gt; 0)的实体;瞬态字典,不进存档。</para>
    /// </summary>
    public sealed partial class AICore
    {
        /// <summary>玩家 assign_task 写入的优先级(自动任务保持 0)。</summary>
        public const byte ExplicitTaskPriority = 1;

        /// <summary>每 N 次决策让位一次给自主农活(1/N;按实体错开相位)。</summary>
        public const int ExplicitYieldPeriod = 5;

        /// <summary>显式任务累计「选目标失败/预留失败/走不到」上限,先到者终止。</summary>
        public const int MaxExplicitAttempts = 8;

        /// <summary>显式任务成为队首后的最长等待 tick(≈20s @30Hz),先到者终止。</summary>
        public const int ExplicitTaskBudgetTicks = 600;

        /// <summary>显式任务瞬态预算(队首 ref 变化即重置;成功生产动作清零尝试)。</summary>
        private struct ExplicitBudget
        {
            public uint HeadRef;
            public int Attempts;
            public ulong StartTick;
            public bool SawNoTarget;
            public bool SawTargetOccupied;
            public bool SawUnreachable;
        }

        /// <summary>实体 → 当前队首显式任务的预算(瞬态;读档清空)。</summary>
        private readonly Dictionary<EntityId, ExplicitBudget> _explicitBudget
            = new Dictionary<EntityId, ExplicitBudget>();

        /// <summary>任务队列队首优先级(无队列/空队列 = 0;显式派令 = &gt;0)。</summary>
        public byte QueueHeadPriority(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return 0;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            return queue.Count == 0 ? (byte)0 : queue.Priorities[0];
        }

        /// <summary>
        /// 显式派令执行:预算耗尽 → 丢弃队首并广播带原因的 0x198;否则按 1/5 决策轮转
        /// 在「显式任务」与「自主农活」之间切换。返回 true = 本 tick 已接管。
        /// </summary>
        private bool TickExplicitTask(EntityId id)
        {
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            TouchExplicitBudget(id, ref queue);
            SimLog.Warn($"DBG explicit id={id} t={_tick} count={queue.Count} prio={queue.Priorities[0]} " +
                $"start={_explicitBudget[id].StartTick} attempts={_explicitBudget[id].Attempts}");
            if (ExplicitBudgetExhausted(id, out byte reason))
            {
                ushort type = (ushort)(queue.TaskRefs[0] >> 24);
                ReleaseCell(id);
                DropTask(id, ref queue, type, success: false, reason);
                return false; // 本 tick 交回农活/常规顺序
            }
            bool yield = (_tick / (ulong)UtilityInterval + id.Value)
                % (ulong)ExplicitYieldPeriod == 0;
            if (yield)
            {
                if (TickFarmer(id)) return true;   // 让位 tick:农活优先
                if (TickTask(id)) return true;
                return false;
            }
            if (TickTask(id)) return true;         // 非让位 tick:显式任务优先
            return TickFarmer(id);                 // 显式活已终止则回农活
        }

        /// <summary>确保预算条目对应当前队首(队首 ref 变化 = 新任务,重置尝试与计时)。</summary>
        private void TouchExplicitBudget(EntityId id, ref CompTaskQueue queue)
        {
            uint headRef = queue.TaskRefs[0];
            if (_explicitBudget.TryGetValue(id, out ExplicitBudget budget)
                && budget.HeadRef == headRef) return;
            _explicitBudget[id] = new ExplicitBudget { HeadRef = headRef, StartTick = _tick };
        }

        /// <summary>双阈值判定(尝试次数优先,其次队首计时);命中时移除预算并给出原因。</summary>
        private bool ExplicitBudgetExhausted(EntityId id, out byte reason)
        {
            reason = ExplicitDropReasons.None;
            if (!_explicitBudget.TryGetValue(id, out ExplicitBudget budget)) return false;
            if (budget.Attempts >= MaxExplicitAttempts)
            {
                reason = budget.SawUnreachable ? ExplicitDropReasons.Unreachable
                    : budget.SawTargetOccupied ? ExplicitDropReasons.TargetOccupied
                    : ExplicitDropReasons.NoTarget;
            }
            else if (_tick - budget.StartTick >= (ulong)ExplicitTaskBudgetTicks)
            {
                reason = ExplicitDropReasons.Timeout;
            }
            else
            {
                return false;
            }
            _explicitBudget.Remove(id);
            return true;
        }

        /// <summary>记录一次显式任务尝试(仅队首优先级 &gt; 0 时生效;自动任务不计数)。</summary>
        private void NoteExplicitAttempt(EntityId id, byte reason)
        {
            if (!_world.Has<CompTaskQueue>(id)) return;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            if (queue.Count == 0 || queue.Priorities[0] == 0) return;
            uint headRef = queue.TaskRefs[0];
            if (!_explicitBudget.TryGetValue(id, out ExplicitBudget budget)
                || budget.HeadRef != headRef)
                budget = new ExplicitBudget { HeadRef = headRef, StartTick = _tick };
            budget.Attempts++;
            switch (reason)
            {
                case ExplicitDropReasons.NoTarget: budget.SawNoTarget = true; break;
                case ExplicitDropReasons.TargetOccupied: budget.SawTargetOccupied = true; break;
                case ExplicitDropReasons.Unreachable: budget.SawUnreachable = true; break;
            }
            _explicitBudget[id] = budget;
        }

        /// <summary>成功生产动作:清零尝试与原因标记(保留队首计时,总时长仍受预算约束)。</summary>
        private void ClearExplicitAttempts(EntityId id)
        {
            if (!_explicitBudget.TryGetValue(id, out ExplicitBudget budget)) return;
            budget.Attempts = 0;
            budget.SawNoTarget = false;
            budget.SawTargetOccupied = false;
            budget.SawUnreachable = false;
            _explicitBudget[id] = budget;
        }

        /// <summary>每 tick 清掉死亡/空队列实体的预算(读档由 ResetWorkState 清空)。</summary>
        private void PruneExplicitBudget()
        {
            if (_explicitBudget.Count == 0) return;
            List<EntityId>? stale = null;
            foreach (KeyValuePair<EntityId, ExplicitBudget> kv in _explicitBudget)
            {
                bool gone = !_entityQuery.IsAlive(kv.Key) || !_world.Has<CompTaskQueue>(kv.Key)
                    || _world.Get<CompTaskQueue>(kv.Key).Count == 0;
                if (gone) (stale ??= new List<EntityId>(4)).Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) _explicitBudget.Remove(stale[i]);
        }
    }
}
