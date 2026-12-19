using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 成长详情浮层：只读执照/研究定义，文案全部来自 GrowthDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class GrowthDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Growth";

    internal void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
