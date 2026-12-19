using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 动物详情浮层：只读动物定义与状态，文案全部来自 AnimalDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class AnimalDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Animal";

    public void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
