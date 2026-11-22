using SimCore.Content;

namespace SimCore.Domain.AutoCore
{
    public sealed partial class AutoCore
    {
        /// <summary>
        /// B4-c1 信号颜色规则:只有同色才导通。0 是默认色,也是独立通道
        /// (0 与 0 连通,0 与有色不连通)。
        /// </summary>
        private static bool SameSignalColor(MachineInstance a, MachineInstance b)
            => a.WireColor == b.WireColor;

        /// <summary>
        /// 设置信号节点(线缆/逻辑机/活塞)颜色。颜色 ID 来自
        /// <c>data/rules/automation.json</c> 的 <c>wire_colors</c>(0 = 默认色)。
        /// </summary>
        public bool SetSignalColor(uint machineId, byte colorId)
        {
            if (!_machines.TryGetValue(machineId, out MachineInstance? machine)) return false;
            if (!machine.SignalNode) return false;
            if (!_content.Automation.HasWireColor(colorId)) return false;
            if (machine.WireColor == colorId) return true; // 未变色,无需重建
            machine.WireColor = colorId;
            // 连通关系按颜色过滤 → 改色等同改接线,必须重算边表(含显式边保留规则)。
            RebuildAllEdges();
            return true;
        }

        /// <summary>信号节点颜色(0 = 默认色;机器不存在也返回 0)。</summary>
        public byte SignalColorOf(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? machine) ? machine.WireColor : (byte)0;
    }
}
