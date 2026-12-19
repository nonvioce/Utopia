using System.Collections.Generic;

namespace Funfun.Game.UI;

/// <summary>
/// 作物详情浮层：只读作物定义，文案全部来自 CropDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class CropDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Crop";

    internal void Show(string title, string kind, IReadOnlyList<DetailRow> rows) =>
        ShowDetail(title, kind, rows);
}
