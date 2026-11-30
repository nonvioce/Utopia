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
    /// <para><b>边界</b>:侦测器每 tick 只读四邻(固定方向序 N/E/S/W;仓廪读物品
    /// 总件数,其他方块读方块 ID);跨机器格/方块格的经营动作仍由 SimEngine 走调度刻,
    /// 本类只读。</para>
    /// </summary>
    public sealed partial class AutoCore
    {
        /// <summary>
        /// 固定点求值前的锁存:侦测器采样四邻并与上一 tick 比较,变化时本 tick 输出 1
        /// (下一 tick 自动回落)。计数器输出是持久锁存,无需在此搬运。
        /// 遍历 <c>_signalIds</c>(已按 machineId 升序),不依赖字典顺序。
        /// </summary>
        private void UpdateStatefulSources()
        {
            uint[] ids = _signalIds;
            for (int i = 0; i < ids.Length; i++)
            {
                MachineInstance m = _machines[ids[i]];
                if (!TryGetDto(m, out MachineDto dto) || dto.LogicRole != LogicRole.Detector) continue;
                UpdateDetector(m);
            }
        }

        /// <summary>
        /// 采样侦测器四邻(固定方向序 N/E/S/W,保证确定性):仓廪 = 物品总件数,
        /// 其他方块 = 方块 ID。每个方向首次采样只建立基线不输出;之后任一值变化 →
        /// 本 tick 脉冲。区块未加载的方向保持上次基线,避免把「未加载」误判成变化。
        /// </summary>
        private void UpdateDetector(MachineInstance m)
        {
            m.DetectorOut = false;
            if (!InSimDistance(m.Cell)) return;
            for (int dir = 0; dir < 4; dir++)
            {
                Cell cell = Neighbor(m.Cell, dir);
                if (!_worldQuery.IsCellLoaded(cell)) continue;
                ushort block = _worldQuery.GetBlock(cell);
                int count = block == DomainWorld.BlockIds.Storage ? _itemQuery.StorageItemCount(cell) : -1;
                if (m.DetectorLastBlock[dir] >= 0
                    && (block != m.DetectorLastBlock[dir] || count != m.DetectorLastCount[dir]))
                    m.DetectorOut = true;
                m.DetectorLastBlock[dir] = block;
                m.DetectorLastCount[dir] = count;
            }
        }

        /// <summary>
        /// 固定点收敛后采样计数器输入:只认上升沿,高电平持续不会重复计。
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
                if (input && !m.CounterLastInput) AdvanceCounter(m);
                m.CounterLastInput = input;
            }
        }

        /// <summary>
        /// 计 1 个上升沿。契约:累积到阈值才输出;达阈值后 <c>CounterOut</c> 保持为真,
        /// 直到下一个上升沿到来时计数清零并回到假。
        /// </summary>
        private static void AdvanceCounter(MachineInstance m)
        {
            if (m.CounterOut)
            {
                m.CounterOut = false;
                m.CounterCount = 0;
                return;
            }
            m.CounterCount++;
            int threshold = m.CounterThreshold > 0 ? m.CounterThreshold : 3;
            if (m.CounterCount < threshold) return;
            m.CounterCount = threshold;
            m.CounterOut = true;
        }

        /// <summary>计数器当前累计值(测试/表现层只读;机器不存在 = -1)。</summary>
        public int CounterCountOf(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) ? m.CounterCount : -1;

        /// <summary>
        /// B4-e 存档读取:侦测器四邻基线/脉冲与计数器累计值。
        /// 旧档缺字段 = 侦测器未采样(-1)/计数器 0,不抛异常;旧档单格基线
        /// (<c>det_block</c>/<c>det_count</c>)恢复到朝向格,其余方向为未采样。
        /// </summary>
        private static void ApplyStatefulSave(JsonObject o, MachineInstance m)
        {
            ReadDetectorSnapshot(o, m);
            m.DetectorOut = o["det_out"]?.GetValue<bool>() ?? false;
            m.CounterCount = Math.Max(0, o["ctr_count"]?.GetValue<int>() ?? 0);
            m.CounterLastInput = o["ctr_last_in"]?.GetValue<bool>() ?? false;
            m.CounterOut = o["ctr_out"]?.GetValue<bool>() ?? false;
        }

        private static JsonArray IntArrayOf(int[] values)
        {
            var arr = new JsonArray();
            for (int i = 0; i < values.Length; i++) arr.Add(values[i]);
            return arr;
        }

        private static void ReadDetectorSnapshot(JsonObject o, MachineInstance m)
        {
            if (o["det_blocks"] is JsonArray blocks && o["det_counts"] is JsonArray counts)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    m.DetectorLastBlock[dir] = dir < blocks.Count ? blocks[dir]!.GetValue<int>() : -1;
                    m.DetectorLastCount[dir] = dir < counts.Count ? counts[dir]!.GetValue<int>() : -1;
                }
                return;
            }
            m.DetectorLastBlock[m.Rot] = o["det_block"]?.GetValue<int>() ?? -1;
            m.DetectorLastCount[m.Rot] = o["det_count"]?.GetValue<int>() ?? -1;
        }
    }
}
