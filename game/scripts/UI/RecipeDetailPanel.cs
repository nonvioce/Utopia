using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 配方详情浮层：只读配方定义与只读状态，文案全部来自 RecipeDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class RecipeDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Recipe";

    public void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
