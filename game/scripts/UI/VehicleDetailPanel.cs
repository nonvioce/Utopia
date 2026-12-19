using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 车辆详情浮层：只读 VehicleDef / Vehicle 组件 / Rules.Production，
/// 文案全部来自 VehicleDetailText；面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class VehicleDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Vehicle";

    public void Show(VehicleDef definition, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(definition.Name ?? string.Empty, VehicleDetailText.KindText, rows);
}
