using System;
using SimCore.Content;
using SimCore.Infra;
using System.Text.Json.Nodes;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AutoCore
{
    /// <summary>
    /// B4-e 有状态信号元件:侦测器(变化脉冲)与计数器(阈值计数)。
    ///
    /// <para><b>求值位置</b>:两者都是信号节点,但输出不参与同 tick 组合固定点迭代的
    /// 重复推导——<see cref="UpdateStatefulSources"/> 在 <c>EvaluateSignals</c> 之前把
    /// 本 tick 输出锁存成常量源;<see cref="CaptureCounterInputs"/> 在固定点收敛之后
    /// 只采样一次稳定输入并检测上升沿。因此既不改变既有求值顺序,也不需要第二套传播。</para>
    ///
    /// <para><b>边界</b>:侦测器每 tick 只读面前一格(仓廪读物品总件数,其他方块读
    /// 方块 ID);跨机器格/方块格的经营动作仍由 SimEngine 走调度刻,本类只读。</para>
    /// </summary>
    public sealed partial class AutoCore
    {
        /// <summary>
        /// 固定点求值前的状态锁存:计数器把上一 tick 末端产生的阈值脉冲发布到本 tick;
        /// 侦测器采样面前一格并与上一 tick 比较,变化时本 tick 输出 1(下一 tick 自动回落)。
        /// 遍历 <c>_signalIds</c>(已按 machineId 升序),不依赖字典顺序。
        /// </summary>
        private void UpdateStatefulSources()
        {
            uint[] ids = _signalIds;
            for (int i = 0; i < ids.Length; i++)
            {
                MachineInstance m = _machines[ids[i]];
                if (!TryGetDto(m, out MachineDto dto)) continue;
                if (dto.LogicRole == LogicRole.Counter)
                {
                    // 阈值脉冲只在下一 tick 可见,持续 1 tick。
                    m.CounterOut = m.CounterPending;
                    m.CounterPending = false;
                }
                else if (dto.LogicRole == LogicRole.Detector)
                {
                    UpdateDetector(m);
                }
            }
        }

        /// <summary>
        /// 采样侦测器面前一格:仓廪 = 物品总件数,其他方块 = 方块 ID。
        /// 首次采样只建立基线不输出;之后任一值变化 → 本 tick 脉冲。
        /// 区块未加载时保持上一状态并熄灯,避免把「未加载」误判成变化。
        /// </summary>
        private void UpdateDetector(MachineInstance m)
        {
            m.DetectorOut = false;
            if (!InSimDistance(m.Cell)) return;
            Cell front = FrontCell(m);
            if (!_worldQuery.IsCellLoaded(front)) return;
            ushort block = _worldQuery.GetBlock(front);
            int count = block == DomainWorld.BlockIds.Storage ? _itemQuery.StorageItemCount(front) : -1;
            if (m.DetectorLastBlock >= 0
                && (block != m.DetectorLastBlock || count != m.DetectorLastCount))
                m.DetectorOut = true;
            m.DetectorLastBlock = block;
            m.DetectorLastCount = count;
        }

        /// <summary>
        /// 固定点收敛后采样计数器输入:上升沿计 1 次;累计到阈值时登记下一 tick 的
        /// 1 tick 输出并把本轮计数清零(后续脉冲从 0 重新累计)。
        /// </summary>
        private void CaptureCounterInputs()
        {
            uint[] ids = _signalIds;
            for (int i = 0; i < ids.Length; i++)
            {
                MachineInstance m = _machines[ids[i]];
                if (!TryGetDto(m, out MachineDto dto) || dto.LogicRole != LogicRole.Counter) continue;
                if (!InSimDistance(m.Cell))
                {
                    m.CounterLastInput = false;
                    continue;
                }
                bool input = AnyInput(m);
                if (input && !m.CounterLastInput) CountCounterPulse(m);
                m.CounterLastInput = input;
            }
        }

        /// <summary>计 1 个上升沿;达到阈值 → 清零并登记下一 tick 的脉冲。</summary>
        private static void CountCounterPulse(MachineInstance m)
        {
            m.CounterCount++;
            int threshold = m.CounterThreshold > 0 ? m.CounterThreshold : 3;
            if (m.CounterCount < threshold) return;
            m.CounterCount = 0;
            m.CounterPending = true;
        }

        /// <summary>计数器当前累计值(测试/表现层只读;机器不存在 = -1)。</summary>
        public int CounterCountOf(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) ? m.CounterCount : -1;

        /// <summary>
        /// B4-e 存档读取:侦测器基线/脉冲与计数器累计值。
        /// 旧档缺字段 = 侦测器未采样(-1)/计数器 0,不抛异常。
        /// </summary>
        private static void ApplyStatefulSave(JsonObject o, MachineInstance m)
        {
            m.DetectorLastBlock = o["det_block"]?.GetValue<int>() ?? -1;
            m.DetectorLastCount = o["det_count"]?.GetValue<int>() ?? -1;
            m.DetectorOut = o["det_out"]?.GetValue<bool>() ?? false;
            m.CounterCount = Math.Max(0, o["ctr_count"]?.GetValue<int>() ?? 0);
            m.CounterLastInput = o["ctr_last_in"]?.GetValue<bool>() ?? false;
            m.CounterOut = o["ctr_out"]?.GetValue<bool>() ?? false;
            m.CounterPending = o["ctr_pending"]?.GetValue<bool>() ?? false;
        }
    }
}
