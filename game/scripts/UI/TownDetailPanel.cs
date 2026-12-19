using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 城镇场所 / 投资详情浮层：只读 PlaceDef / InvestmentDef 与规则查询结果，
/// 文案全部来自 TownDetailText；面板只负责节点重建与换行显示，不改模拟状态。
/// </summary>
public partial class TownDetailPanel : DetailOverlayPanel
{
    protected override string NodePrefix => "Town";

    protected override bool WrapFirstRow => true;

    public void ShowPlace(
        PlaceDef definition,
        string conditionText,
        bool opened,
        bool conditionsMet) =>
        ShowDetail(
            definition.Name ?? string.Empty,
            TownDetailText.PlaceKindText,
            TownDetailText.PlaceRows(definition, conditionText, opened, conditionsMet));

    public void ShowInvestment(
        InvestmentDef definition,
        int shares,
        long currentCost,
        long currentDividend) =>
        ShowDetail(
            definition.Name ?? string.Empty,
            TownDetailText.InvestmentKindText,
            TownDetailText.InvestmentRows(definition, shares, currentCost, currentDividend));
}
