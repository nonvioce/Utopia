using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 道具详情浮层：只读道具定义与持有数，文案全部来自 ItemDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class ItemDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Item";

    internal void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
