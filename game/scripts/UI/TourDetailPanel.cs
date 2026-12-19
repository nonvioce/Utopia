using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 观光点详情浮层：只读 TourDef / Rules.Tours / TourState，
/// 文案全部来自 TourDetailText；面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class TourDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Tour";

    public void Show(TourDef definition, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(definition.Name ?? string.Empty, TourDetailText.KindText, rows);
}
