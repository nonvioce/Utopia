using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 采集点详情浮层：只读 GatheringNodeDef / ValidateGather / Rules.Production，
/// 文案全部来自 GatherDetailText；面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class GatherDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Gather";

    public void Show(GatheringNodeDef definition, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(definition.Name ?? string.Empty, GatherDetailText.KindText, rows);
}
