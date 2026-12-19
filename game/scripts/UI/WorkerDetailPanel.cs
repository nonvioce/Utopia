using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 工人详情浮层：只读工人定义与状态，文案全部来自 WorkerDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class WorkerDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Worker";

    public void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
