using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 评鉴详情浮层：只读评鉴定义与只读校验结果，文案全部来自 ContestDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class ContestDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Contest";

    public void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
