using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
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
        /// <summary>预算超时(无进展超时,或非安全点抢占连续被拒;B2b-1c §4.2 R4)。</summary>
        public const byte Timeout = 4;
        /// <summary>缺工具(目标要求工具,执行者/工作区都没有)。</summary>
        public const byte NoTool = 5;
        /// <summary>工具等级不足(有同类型但等级不够)。</summary>
        public const byte ToolTier = 6;
    }

    /// <summary>
    /// 显式派令调度参数(B2b-1c §5)。本轮只留注入接缝:默认值与常量一致,
    /// S3 由 <c>data/npc_info/ai_schedule.json</c> 解析后经
    /// <see cref="AICore.ConfigureExplicitTask"/> 注入,不得在实现里硬编码新阈值。
    /// </summary>
    public readonly struct ExplicitTaskRules
    {
        /// <summary>每 N 个决策机会让位 farm 一次(R1;1 = 每槽都让位)。</summary>
        public readonly int YieldPeriod;
        /// <summary>连续失败尝试上限(达到即放弃派令)。</summary>
        public readonly int MaxAttempts;
        /// <summary>无进展超时(tick)。</summary>
        public readonly int IdleTimeoutTicks;
        /// <summary>R3 显式补偿阈值:连续多少槽被 farm 拿走后退还一槽给显式。</summary>
        public readonly int StarvationThreshold;
        /// <summary>R4 非安全点抢占连续被拒上限;达限按 <see cref="ExplicitDropReasons.Timeout"/> 终止。</summary>
        public readonly int SafePointBlockLimit;

        public ExplicitTaskRules(int yieldPeriod, int maxAttempts, int idleTimeoutTicks,
            int starvationThreshold, int safePointBlockLimit)
        {
            YieldPeriod = Math.Clamp(yieldPeriod, 1, 20);
            MaxAttempts = Math.Clamp(maxAttempts, 1, 32);
            IdleTimeoutTicks = Math.Clamp(idleTimeoutTicks, 30, 3600);
            StarvationThreshold = Math.Clamp(starvationThreshold, 1, 20);
            SafePointBlockLimit = Math.Clamp(safePointBlockLimit, 1, 20);
        }

        /// <summary>默认参数(与 <see cref="AICore"/> 的 Default* 常量一致)。</summary>
        public static ExplicitTaskRules Default => new ExplicitTaskRules(
            AICore.DefaultYieldPeriod, AICore.DefaultMaxExplicitAttempts,
            AICore.DefaultExplicitTaskBudgetTicks, AICore.DefaultStarvationThreshold,
            AICore.DefaultSafePointBlockLimit);

        /// <summary>由内容表 DTO 构造(S3:data/npc_info/ai_schedule.json → SimEngine 注入)。</summary>
        public static ExplicitTaskRules FromContent(in AiScheduleDto dto)
            => new ExplicitTaskRules(dto.ExplicitYieldPeriod, dto.MaxExplicitAttempts,
                dto.ExplicitTaskBudgetTicks, dto.StarvationThreshold, dto.SafePointBlockLimit);
    }

    /// <summary>
    /// B2b-1c 显式派令调度:玩家派令(优先级 &gt; 0)优先执行,按 R1 相位每
    /// <see cref="ExplicitTaskRules.YieldPeriod"/> 个决策让位农活一次;失败尝试数 /
    /// 无进展时长双预算兜底终止。§4 的防饿死规则:
    /// <list type="bullet">
    /// <item>R2 农活连投:让位槽执行了农活但未产出生产事件 → 下一决策点再给 farm 一次(上限 2);
    /// 连投严格紧邻同一条农活动作链(任何调度选择显式槽即清零),且同样受安全点约束。</item>
    /// <item>R3 显式补偿:自上次显式任务取得进展以来被 farm 累计拿走 N 槽 → 强制一次显式槽并清零
    /// (累计口径,不要求连续;默认 N=5)。</item>
    /// <item>R4 安全点约束:R1/R2/R3 的抢占只在 <see cref="IsSafePoint"/> 为真时生效;非安全点计数,
    /// 达限按 <see cref="ExplicitDropReasons.Timeout"/> 终止当前派令。</item>
    /// </list>
    /// 三个计数(<see cref="ScheduleFairness"/>)全部瞬态,不进存档。
    ///
    /// <para>预算判定在 <see cref="DropExhaustedExplicitTask"/> 中完成,必须先于 <c>TickNpc</c>
    /// 的小队/下班早退执行。</para>
    /// </summary>
    public sealed partial class AICore
    {
        /// <summary>玩家 assign_task 写入的优先级(自动任务保持 0)。</summary>
        public const byte ExplicitTaskPriority = 1;

        /// <summary>默认让位周期(每 N 个决策机会让位 farm 一次)。</summary>
        public const int DefaultYieldPeriod = AiScheduleDto.DefaultExplicitYieldPeriod;

        /// <summary>默认连续失败尝试上限。</summary>
        public const int DefaultMaxExplicitAttempts = AiScheduleDto.DefaultMaxExplicitAttempts;

        /// <summary>默认无进展超时(≈20s @30Hz)。</summary>
        public const int DefaultExplicitTaskBudgetTicks = AiScheduleDto.DefaultExplicitTaskBudgetTicks;

        /// <summary>默认 R3 显式补偿阈值。</summary>
        public const int DefaultStarvationThreshold = AiScheduleDto.DefaultStarvationThreshold;

        /// <summary>默认 R4 非安全点抢占被拒上限。</summary>
        public const int DefaultSafePointBlockLimit = AiScheduleDto.DefaultSafePointBlockLimit;

        /// <summary>R2 农活连投上限:一次无产出的让位槽之后最多再连投 1 次。</summary>
        public const int FarmContinuationLimit = 2;

        /// <summary>
        /// 显式任务瞬态预算(队首 ref 变化即重置;成功生产动作清零尝试并刷新
        /// <see cref="LastProgressTick"/>)。<see cref="LastFailReason"/> 记录**最近一次**
        /// 失败原因,冷却等待不覆盖它(等待是上一次失败的延续,不是新失败)。
        /// </summary>
        private struct ExplicitBudget
        {
            public uint HeadRef;
            public int Attempts;
            public ulong LastProgressTick;
            public byte LastFailReason;
        }

        /// <summary>
        /// §4.2 防饿死瞬态计数(每实体;读档/队首变化清零,不进存档)。
        /// </summary>
        private struct ScheduleFairness
        {
            /// <summary>连续「给了 farm 槽但没产出生产动作」的次数(R2;上限 2)。</summary>
            public byte FarmNoProgressStreak;
            /// <summary>
            /// R3 累计口径:自上次显式任务取得进展(或 R3 补偿执行显式槽)以来,
            /// 被 farm 拿走的槽位数。与「连续」无关,跨显式槽累计。
            /// </summary>
            public byte ExplicitSkippedStreak;
            /// <summary>因非安全点而无法抢占的次数(R4)。</summary>
            public byte BlockedPreemptCount;
        }

        /// <summary>实体 → 当前队首显式任务的预算(瞬态;读档清空)。</summary>
        private readonly Dictionary<EntityId, ExplicitBudget> _explicitBudget
            = new Dictionary<EntityId, ExplicitBudget>();

        /// <summary>实体 → 防饿死计数(瞬态;读档清空)。</summary>
        private readonly Dictionary<EntityId, ScheduleFairness> _fairness
            = new Dictionary<EntityId, ScheduleFairness>();

        /// <summary>实体 → 当前显式任务目标格(§4.3 ③:移动目标是否属于显式任务)。</summary>
        private readonly Dictionary<EntityId, Cell> _explicitTargetCell
            = new Dictionary<EntityId, Cell>();

        /// <summary>实体 → 最近一次显式动作提交 tick(§4.3 ④:本 tick 动作未结算)。</summary>
        private readonly Dictionary<EntityId, ulong> _explicitActionTick
            = new Dictionary<EntityId, ulong>();

        /// <summary>显式派令调度参数(默认值;S3 由内容表注入)。</summary>
        private ExplicitTaskRules _explicitRules = ExplicitTaskRules.Default;

        /// <summary>当前调度参数(只读)。</summary>
        public ExplicitTaskRules ExplicitRules => _explicitRules;

        /// <summary>
        /// 注入调度参数(B2b-1c S2 接缝;S3 由 <c>data/npc_info/ai_schedule.json</c> 调用)。
        /// 只影响之后的决策,不重置在途预算。
        /// <para>非法入参(<c>default(ExplicitTaskRules)</c> 等全零规则,或任一阈值 &lt;= 0)
        /// 一律回落到 <see cref="ExplicitTaskRules.Default"/>,避免 <c>% 0</c> 打崩 tick。</para>
        /// </summary>
        public void ConfigureExplicitTask(in ExplicitTaskRules rules)
        {
            if (rules.YieldPeriod <= 0 || rules.MaxAttempts <= 0 || rules.IdleTimeoutTicks <= 0
                || rules.StarvationThreshold <= 0 || rules.SafePointBlockLimit <= 0)
            {
                _explicitRules = ExplicitTaskRules.Default;
                return;
            }
            _explicitRules = rules;
        }

        /// <summary>诊断:当前派令连续失败尝试数(无条目 = 0)。</summary>
        public int ExplicitAttemptsOf(EntityId id)
            => _explicitBudget.TryGetValue(id, out ExplicitBudget budget) ? budget.Attempts : 0;

        /// <summary>诊断:R2 农活无产出连投计数。</summary>
        public int FarmNoProgressStreakOf(EntityId id)
            => _fairness.TryGetValue(id, out ScheduleFairness f) ? f.FarmNoProgressStreak : 0;

        /// <summary>诊断:R3 连续被 farm 拿走槽位的计数。</summary>
        public int ExplicitSkippedStreakOf(EntityId id)
            => _fairness.TryGetValue(id, out ScheduleFairness f) ? f.ExplicitSkippedStreak : 0;

        /// <summary>诊断:R4 非安全点抢占被拒计数。</summary>
        public int BlockedPreemptCountOf(EntityId id)
            => _fairness.TryGetValue(id, out ScheduleFairness f) ? f.BlockedPreemptCount : 0;

        /// <summary>任务队列队首优先级(无队列/空队列 = 0;显式派令 = &gt;0)。</summary>
        public byte QueueHeadPriority(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return 0;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            return queue.Count == 0 ? (byte)0 : queue.Priorities[0];
        }

        /// <summary>
        /// §4.3 安全点(只读,无副作用):决策槽开始时可否切换槽位归属。
        /// 不在以下任一中间态才安全:
        /// ① 已预留格子未结算;② 持有任务产物未入库;③ 移动目标是当前显式任务目标且未到达;
        /// ④ 本 tick 已提交动作未结算。
        /// </summary>
        public bool IsSafePoint(EntityId id)
        {
            // ① 已预留格子未结算(代码库的 CompReservation 等价物:_reservedCell + 租约)。
            //    只有「预留 + 仍在走向目标」才算未结算;到位并结算过生产动作后,预留只是
            //    多段采集/多块农田的目标锁(防止他人抢格),不是可打断的中间态。
            if (_reservedCell.ContainsKey(id) && _moveWatch.ContainsKey(id)) return false;
            // ② 持有任务产物未入库:本代码库的采集/农活产出经 0x160 同步入包,不存在
            //    「持有未 deposit」缓冲,因此该中间态结构上不成立;保留独立判定位,
            //    后续引入「拾取 → 搬运 → 入库」任务链时在此补状态。
            if (HasHeldTaskProduct(id)) return false;
            // ③ 移动目标是当前显式任务的目标格且未到达。
            if (_explicitTargetCell.TryGetValue(id, out Cell target)
                && _worldCore.HasPath(id, out Cell goal) && goal == target) return false;
            // ④ 本 tick 已提交动作未结算。
            if (_explicitActionTick.TryGetValue(id, out ulong actionTick) && actionTick == _tick) return false;
            return true;
        }

        /// <summary>② 判定位:当前无「持有未入库」任务链,恒安全。</summary>
        private bool HasHeldTaskProduct(EntityId id) => false;

        /// <summary>
        /// 决策入口的预算判定(B2b-1c §2.3):必须位于 <c>TickNpc</c> 所有早退(下班归家、
        /// 小队指令)之前。否则被小队占用/已下班的队友永远进不到
        /// <see cref="TickExplicitTask"/>,派令队列永久滞留。
        /// 命中终止条件时丢弃队首并广播带原因的 0x198;本 tick 随后照常走后续分支。
        /// </summary>
        private void DropExhaustedExplicitTask(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            if (queue.Count == 0 || queue.Priorities[0] == 0) return;
            TouchExplicitBudget(id, ref queue);
            if (!ExplicitBudgetExhausted(id, out byte reason)) return;
            ushort type = (ushort)(queue.TaskRefs[0] >> 24);
            ReleaseCell(id);
            DropTask(id, ref queue, type, success: false, reason);
        }

        /// <summary>
        /// 显式派令执行(入口已完成预算判定与终止):R1 相位 + R2 连投 + R3 补偿 + R4 安全点。
        /// 返回 true = 本 tick 已接管。
        /// </summary>
        private bool TickExplicitTask(EntityId id)
        {
            ScheduleFairness f = FairnessOf(id);
            bool yieldSlot = (_tick / (ulong)UtilityInterval + id.Value)
                % (ulong)_explicitRules.YieldPeriod == 0;

            // R4:本槽在安全点完成了槽位归属判定即清零拒绝计数,与农活是否找到活无关。
            // (旧实现只在 TickFarmer 成功后清,导致「安全点但无农活/石头工作区」时计数永不清零。)
            bool safePoint = IsSafePoint(id);
            if (safePoint && f.BlockedPreemptCount != 0)
            {
                f.BlockedPreemptCount = 0;
                _fairness[id] = f;
            }

            // R3 先于 R2:显式侧债务优先补偿,否则 R2 连投会把显式饿死。
            bool explicitDebt = f.ExplicitSkippedStreak >= _explicitRules.StarvationThreshold;
            bool continuation = !explicitDebt && f.FarmNoProgressStreak > 0
                && f.FarmNoProgressStreak < FarmContinuationLimit;
            bool wantFarm = continuation || (!explicitDebt && yieldSlot);

            if (wantFarm && !safePoint)
            {
                // R4:R1 让位与 R2 连投都不得在非安全点抢占在途动作;
                // 连续被拒达上限 = 卡在不可打断状态 → Timeout。
                return BlockPreemption(id, ref f, fallbackFarm: false);
            }

            if (wantFarm)
            {
                if (RunFarmSlot(id, ref f)) return true;
                // 区里没有农活:落回显式,连投债务清除。
                f.FarmNoProgressStreak = 0;
                _fairness[id] = f;
            }
            else
            {
                // 调度选择显式槽:连投债务在此终止(严格紧邻同一条农活动作链)。
                f.FarmNoProgressStreak = 0;
                if (explicitDebt)
                {
                    if (!safePoint) return BlockPreemption(id, ref f, fallbackFarm: true);
                    f.ExplicitSkippedStreak = 0; // R3 已补偿
                    f.BlockedPreemptCount = 0;   // 抢占成功,拒绝计数清零
                }
                _fairness[id] = f;
            }

            return RunExplicitSlot(id);
        }

        /// <summary>
        /// 执行一个 farm 槽。返回 false = 区内没有农活(调用方落回显式)。
        /// 每次 farm 拿走一个槽位都累加 R3 债务(累计口径,跨显式槽累计)。
        /// </summary>
        private bool RunFarmSlot(EntityId id, ref ScheduleFairness f)
        {
            if (!TickFarmer(id, out bool produced)) return false;
            f.ExplicitSkippedStreak = (byte)Math.Min(f.ExplicitSkippedStreak + 1, (byte)255);
            f.FarmNoProgressStreak = produced
                ? (byte)0
                : (byte)Math.Min(f.FarmNoProgressStreak + 1, (byte)FarmContinuationLimit);
            _fairness[id] = f;
            MarkExplicitAction(id);
            return true;
        }

        /// <summary>
        /// 执行一个显式槽:显式动作优先;任务已结束(返回 false)时按原行为回农活。
        /// 显式槽一经选中(含 <see cref="BlockPreemption"/> 的非安全点回落)即清 R2 连投债务:
        /// 连投严格紧邻同一条农活动作链,中间隔了一次显式决策就不再算连投。
        /// 否则「一次无产出 farm 槽 + 持续非安全点」会让 continuation 永真,
        /// <see cref="ScheduleFairness.BlockedPreemptCount"/> 每个决策 +1,正常行走的
        /// 显式任务会被 R4 以 Timeout 误终止。
        /// R3 债务只在显式任务**取得进展**时清零(见 <see cref="ClearExplicitAttempts"/>),
        /// 单纯执行一次尝试不重置累计口径,否则默认阈值下永远触发不到。
        /// </summary>
        private bool RunExplicitSlot(EntityId id)
        {
            if (_fairness.TryGetValue(id, out ScheduleFairness f) && f.FarmNoProgressStreak != 0)
            {
                f.FarmNoProgressStreak = 0;
                _fairness[id] = f;
            }
            if (!TickTask(id)) return TickFarmer(id);
            MarkExplicitAction(id);
            return true;
        }

        /// <summary>
        /// R4:抢占被安全点拒绝。累计到上限按 <see cref="ExplicitDropReasons.Timeout"/>
        /// 终止派令;否则本槽仍归当前主人(<paramref name="fallbackFarm"/> 决定继续 farm
        /// 还是落回显式)。
        /// </summary>
        private bool BlockPreemption(EntityId id, ref ScheduleFairness f, bool fallbackFarm)
        {
            f.BlockedPreemptCount++;
            if (f.BlockedPreemptCount >= _explicitRules.SafePointBlockLimit)
            {
                _fairness[id] = f;
                SettleExplicitTask(id, ExplicitDropReasons.Timeout);
                return true;
            }
            _fairness[id] = f;
            if (fallbackFarm && RunFarmSlot(id, ref f)) return true;
            return RunExplicitSlot(id);
        }

        /// <summary>按原因终止当前队首显式任务(释放占用 → 0x198 → 清瞬态)。</summary>
        private void SettleExplicitTask(EntityId id, byte reason)
        {
            if (!_world.Has<CompTaskQueue>(id)) return;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            if (queue.Count == 0 || queue.Priorities[0] == 0) return;
            ushort type = (ushort)(queue.TaskRefs[0] >> 24);
            ReleaseCell(id);
            DropTask(id, ref queue, type, success: false, reason);
        }

        /// <summary>记录本决策已提交动作(§4.3 ④;下一个决策点自然过期)。</summary>
        private void MarkExplicitAction(EntityId id) => _explicitActionTick[id] = _tick;

        private ScheduleFairness FairnessOf(EntityId id)
            => _fairness.TryGetValue(id, out ScheduleFairness f) ? f : default;

        /// <summary>确保预算条目对应当前队首(队首 ref 变化 = 新任务,重置尝试/计时/轮转)。</summary>
        private void TouchExplicitBudget(EntityId id, ref CompTaskQueue queue)
        {
            uint headRef = queue.TaskRefs[0];
            if (_explicitBudget.TryGetValue(id, out ExplicitBudget budget)
                && budget.HeadRef == headRef) return;
            if (budget.HeadRef != 0) ResetFairness(id); // 队首换了 = 新派令
            _explicitBudget[id] = new ExplicitBudget
            {
                HeadRef = headRef,
                LastProgressTick = _tick,
                LastFailReason = ExplicitDropReasons.None,
            };
        }

        /// <summary>清掉该实体的防饿死计数与目标追踪(新派令 / 任务结束)。</summary>
        private void ResetFairness(EntityId id)
        {
            _fairness.Remove(id);
            _explicitTargetCell.Remove(id);
            _explicitActionTick.Remove(id);
        }

        /// <summary>读档重建前清空全部防饿死瞬态(§4.2:三个计数不进存档)。</summary>
        private void ResetFairnessForAll()
        {
            _fairness.Clear();
            _explicitTargetCell.Clear();
            _explicitActionTick.Clear();
        }

        /// <summary>
        /// 双阈值判定(尝试次数优先,其次「距最后进展」计时);命中时移除预算并给出原因。
        /// 原因取**最近一次**失败(<see cref="ExplicitBudget.LastFailReason"/>);由超时触发时
        /// 固定为 <see cref="ExplicitDropReasons.Timeout"/>。
        /// </summary>
        private bool ExplicitBudgetExhausted(EntityId id, out byte reason)
        {
            reason = ExplicitDropReasons.None;
            if (!_explicitBudget.TryGetValue(id, out ExplicitBudget budget)) return false;
            if (budget.Attempts >= _explicitRules.MaxAttempts)
            {
                reason = budget.LastFailReason != ExplicitDropReasons.None
                    ? budget.LastFailReason : ExplicitDropReasons.NoTarget;
            }
            else if (_tick - budget.LastProgressTick >= (ulong)_explicitRules.IdleTimeoutTicks)
            {
                reason = ExplicitDropReasons.Timeout;
            }
            else
            {
                return false;
            }
            _explicitBudget.Remove(id);
            ResetFairness(id);
            return true;
        }

        /// <summary>
        /// 记录一次显式任务尝试(仅队首优先级 &gt; 0 时生效;自动任务不计数)。
        /// <paramref name="reason"/> = <see cref="ExplicitDropReasons.None"/> 表示「冷却等待」:
        /// 只消耗尝试次数,不覆盖最近一次真实失败原因。
        /// </summary>
        private void NoteExplicitAttempt(EntityId id, byte reason)
        {
            if (!_world.Has<CompTaskQueue>(id)) return;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            if (queue.Count == 0 || queue.Priorities[0] == 0) return;
            uint headRef = queue.TaskRefs[0];
            if (!_explicitBudget.TryGetValue(id, out ExplicitBudget budget)
                || budget.HeadRef != headRef)
                budget = new ExplicitBudget { HeadRef = headRef, LastProgressTick = _tick };
            budget.Attempts++;
            if (reason != ExplicitDropReasons.None) budget.LastFailReason = reason;
            _explicitBudget[id] = budget;
        }

        /// <summary>
        /// 成功生产动作:清零尝试与原因并刷新进展 tick(§3.3;总时长不设上限)。
        /// 只对「该生产动作所归属的任务」生效——<paramref name="explicitAction"/> 由动作
        /// 发起方声明:让位槽里的自主农活(以及自主/大脑采集)不得清零/刷新显式任务预算,
        /// 否则被卡的显式派令永远攒不到尝试上限、无进展计时被反复刷新,
        /// 「≤600 tick 必然丢弃」失效。
        /// </summary>
        private void ClearExplicitAttempts(EntityId id, bool explicitAction)
        {
            if (!explicitAction) return;
            if (_explicitBudget.TryGetValue(id, out ExplicitBudget budget))
            {
                budget.Attempts = 0;
                budget.LastFailReason = ExplicitDropReasons.None;
                budget.LastProgressTick = _tick;
                _explicitBudget[id] = budget;
            }
            // R3 累计口径的起点:显式任务真正取得进展才清零饥饿债务。
            if (_fairness.TryGetValue(id, out ScheduleFairness f) && f.ExplicitSkippedStreak != 0)
            {
                f.ExplicitSkippedStreak = 0;
                _fairness[id] = f;
            }
        }

        /// <summary>记下显式任务的当前目标格(§4.3 ③;自动任务不参与安全点判定)。</summary>
        private void NoteExplicitTarget(EntityId id, Cell cell, bool explicitTask)
        {
            if (explicitTask) _explicitTargetCell[id] = cell;
            else _explicitTargetCell.Remove(id);
        }

        /// <summary>每 tick 清掉死亡/空队列实体的预算与防饿死计数(读档由 ResetForLoad 清空)。</summary>
        private void PruneExplicitBudget()
        {
            if (_explicitBudget.Count > 0) PruneExplicitMap(_explicitBudget);
            if (_fairness.Count > 0) PruneExplicitMap(_fairness);
            if (_explicitTargetCell.Count > 0) PruneExplicitMap(_explicitTargetCell);
            if (_explicitActionTick.Count > 0) PruneExplicitMap(_explicitActionTick);
        }

        private void PruneExplicitMap<T>(Dictionary<EntityId, T> map)
        {
            List<EntityId>? stale = null;
            foreach (KeyValuePair<EntityId, T> kv in map)
            {
                bool gone = !_entityQuery.IsAlive(kv.Key) || !_world.Has<CompTaskQueue>(kv.Key)
                    || _world.Get<CompTaskQueue>(kv.Key).Count == 0;
                if (gone) (stale ??= new List<EntityId>(4)).Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) map.Remove(stale[i]);
        }
    }
}
