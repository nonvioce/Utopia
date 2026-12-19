using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 委托详情浮层：只读委托定义与只读校验结果，文案全部来自 RequestDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class RequestDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Request";

    public void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
