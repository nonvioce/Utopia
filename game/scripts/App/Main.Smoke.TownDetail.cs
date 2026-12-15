using System;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 城镇场所/投资详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与规则同源、入股刷新、三条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunTownDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "towndetail[smoke] places=0 investments=0"
                + " close=False back=False dim=True ok=False\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int places = sim.Content.Places.Count;
        int investments = sim.Content.Investments.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("TownDetailOverlay");
        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
            _hud.CloseTownDetail();
            _hud.CloseTown();
            _hud.CloseSystemPanel();
            _hud.CloseResumePrompt();
            _hud.CloseMods();
            _hud.CloseHelp();
            _hud.CloseStory();
            _hud.CloseWeatherDetail();
            _hud.CloseSkillDetail();
            _hud.CloseSkillShop();
            _hud.OpenActions();

            bool initialOk = !_hud.TownDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            // —— 场所详情：标题/类型/行数/说明/开放费/效果名 ——
            sim.Content.Places.TryGet(
                "farmers_market",
                out PlaceDef? marketDef,
                out int marketHandle);
            string marketCondition = marketDef is null
                ? string.Empty
                : (string.IsNullOrEmpty(marketDef.TermExplain)
                    ? TownPanel.ConditionText(sim.Content, marketDef)
                    : marketDef.TermExplain);
            bool marketOpened = marketHandle >= 0
                && sim.Rules.Unlocks.IsPlaceOpened(marketHandle);
            bool marketMet = marketHandle >= 0
                && sim.Rules.Unlocks.ArePlaceConditionsMet(marketHandle);
            TownDetailText.DetailRow[] expectedPlaceRows = marketDef is null
                ? Array.Empty<TownDetailText.DetailRow>()
                : TownDetailText.PlaceRows(marketDef, marketCondition, marketOpened, marketMet);

            _hud.OpenTown();
            bool detailButtonEnabled = _hud.PlaceDetailEnabled("farmers_market");
            _hud.PressPlaceDetail("farmers_market");
            int placeRowCount = _hud.TownDetailRowCount;
            string placeRows = TownDetailRowsText(placeRowCount);
            bool placeRowsMatch = placeRowCount == expectedPlaceRows.Length;
            for (int i = 0; i < placeRowCount && i < expectedPlaceRows.Length; i++)
            {
                placeRowsMatch &= _hud.TownDetailRowText(i)
                    == expectedPlaceRows[i].Label + " " + expectedPlaceRows[i].Value;
            }

            bool placeOk = marketDef is not null
                && detailButtonEnabled
                && _hud.TownDetailOpen
                && _hud.TownPanelOpen
                && _hud.TownDetailTitle == marketDef.Name
                && _hud.TownDetailKind == TownDetailText.PlaceKindText
                && placeRowsMatch
                && placeRows.Contains(marketDef.Description, StringComparison.Ordinal)
                && placeRows.Contains(marketDef.Cost + " 金", StringComparison.Ordinal)
                && placeRows.Contains(
                    TownDetailText.PlaceEffectName(marketDef.Effect),
                    StringComparison.Ordinal);
            detail.Append("placeOk=").Append(placeOk)
                .Append(" title=").Append(_hud.TownDetailTitle)
                .Append(" kind=").Append(_hud.TownDetailKind)
                .Append(" rows=").Append(placeRowCount).Append('\n');
            AppendTownDetailRows(detail, "placeRow", placeRowCount);
            ok &= placeOk;

            // —— 投资详情：同一浮层直接换内容；入股后重开刷新份额/本月分红 ——
            sim.Content.Investments.TryGet(
                "bakery_bond",
                out InvestmentDef? bakeryDef,
                out int bakeryHandle);
            int monthIndex = sim.Date.Year * 12 + sim.Date.Month;
            _hud.PressInvestmentDetail("bakery_bond");
            int investmentRowCount = _hud.TownDetailRowCount;
            string investmentRows = TownDetailRowsText(investmentRowCount);
            bool investmentPanelOk = _hud.TownDetailOpen
                && _hud.TownPanelOpen
                && bakeryDef is not null
                && _hud.TownDetailTitle == bakeryDef.Name
                && _hud.TownDetailKind == TownDetailText.InvestmentKindText
                && investmentRows.Contains("份额 0", StringComparison.Ordinal)
                && investmentRows.Contains("月分红", StringComparison.Ordinal)
                && investmentRows.Contains("售价加成", StringComparison.Ordinal);
            detail.Append("investmentPanelOk=").Append(investmentPanelOk)
                .Append(" title=").Append(_hud.TownDetailTitle)
                .Append(" kind=").Append(_hud.TownDetailKind)
                .Append(" rows=").Append(investmentRowCount).Append('\n');
            AppendTownDetailRows(detail, "investmentRow", investmentRowCount);

            long goldBeforeBuy = GoldOf(sim);
            bool buyEnabled = _hud.InvestmentBuyEnabled("bakery_bond");
            _hud.PressInvestmentBuy("bakery_bond");
            _hud.OpenTownDetailInvestment("bakery_bond");
            int refreshedRowCount = _hud.TownDetailRowCount;
            string refreshedRows = TownDetailRowsText(refreshedRowCount);
            long expectedDividend = bakeryHandle >= 0
                ? sim.Rules.Economy.InvestmentDividend(bakeryHandle, monthIndex)
                : -1;
            long expectedCost = bakeryHandle >= 0
                ? sim.Rules.Economy.InvestmentCost(bakeryHandle)
                : -1;
            bool investmentBuyOk = bakeryDef is not null
                && buyEnabled
                && GoldOf(sim) == goldBeforeBuy - bakeryDef.Cost
                && expectedDividend == (bakeryHandle >= 0
                    ? sim.Rules.Economy.InvestmentDividend(bakeryHandle, monthIndex)
                    : -2)
                && refreshedRows.Contains("份额 1", StringComparison.Ordinal)
                && refreshedRows.Contains("当前追加价 " + expectedCost + " 金", StringComparison.Ordinal)
                && refreshedRows.Contains("本月分红 " + expectedDividend + " 金", StringComparison.Ordinal);
            detail.Append("investmentBuyOk=").Append(investmentBuyOk)
                .Append(" dividend=").Append(expectedDividend)
                .Append(" expected=").Append(
                    bakeryHandle >= 0
                        ? sim.Rules.Economy.InvestmentDividend(bakeryHandle, monthIndex)
                        : -3)
                .Append(" cost=").Append(expectedCost).Append('\n');
            AppendTownDetailRows(detail, "investmentAfterRow", refreshedRowCount);
            ok &= investmentPanelOk && investmentBuyOk;

            // —— 三条关闭路径：关详情不关城镇面板 ——
            // 新档买入投资触发命令帧后可能上架开场剧情，先收掉更高层模态再测详情返回层级。
            _hud.CloseStory();
            _hud.PressTownDetailClose();
            closeOk = !_hud.TownDetailOpen && _hud.TownPanelOpen && !overlay.Visible;

            _hud.OpenTownDetailPlace("farmers_market");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.TownDetailOpen
                && _hud.TownPanelOpen
                && !overlay.Visible;

            _hud.OpenTownDetailPlace("farmers_market");
            _hud.PressTownDetailBackdrop();
            dimOk = !_hud.TownDetailOpen && _hud.TownPanelOpen && !overlay.Visible;

            _hud.OpenTownDetailPlace("farmers_market");
            _hud.CloseTown();
            bool closeTownOk = !_hud.TownDetailOpen
                && !_hud.TownPanelOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" closeTown=").Append(closeTownOk).Append('\n');
            ok &= closeOk && backOk && dimOk && closeTownOk;

            // —— 互斥与无副作用：详情只读，不改金币/tick/暂停/速度/选中 ——
            // 先选地块再开城镇：ShowPlot 会收起城镇面板，不能在开详情前触发。
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenTown();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            _hud.OpenTownDetailPlace("farmers_market");
            bool stateOk = _hud.TownDetailOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection;

            _hud.OpenBible();
            bool mutexBibleOk = !_hud.TownDetailOpen;
            _hud.CloseBible();
            _hud.CloseTown();

            _hud.OpenTown();
            _hud.OpenTownDetailPlace("farmers_market");
            _hud.OpenGrowth();
            bool mutexGrowthOk = !_hud.TownDetailOpen;
            _hud.CloseGrowth();
            detail.Append("state=").Append(stateOk)
                .Append(" mutexBible=").Append(mutexBibleOk)
                .Append(" mutexGrowth=").Append(mutexGrowthOk).Append('\n');
            ok &= stateOk && mutexBibleOk && mutexGrowthOk;

            // —— 纯函数：零追加/零波动如实显示，空说明兜底 ——
            sim.Content.Investments.TryGet("silo_fund", out InvestmentDef? siloDef, out _);
            bool siloOk = false;
            if (siloDef is not null)
            {
                TownDetailText.DetailRow[] siloRows = TownDetailText.InvestmentRows(
                    siloDef,
                    0,
                    0,
                    0);
                bool hasNoAdd = false;
                bool hasZeroVolatility = false;
                for (int i = 0; i < siloRows.Length; i++)
                {
                    if (siloRows[i].Label == "追加涨价" && siloRows[i].Value == "不可追加")
                    {
                        hasNoAdd = true;
                    }

                    if (siloRows[i].Label == "分红波动"
                        && siloRows[i].Value == "±0（万分比）")
                    {
                        hasZeroVolatility = true;
                    }
                }

                siloOk = hasNoAdd && hasZeroVolatility;
            }

            var emptyDef = new InvestmentDef
            {
                Id = "probe_empty",
                Name = "探针",
                Description = string.Empty,
                Cost = 10,
                CostUpPercent = 0,
                MonthlyDividend = 0,
                VolatilityBp = 0,
                SellBonusBp = 0,
            };
            TownDetailText.DetailRow[] emptyRows = TownDetailText.InvestmentRows(
                emptyDef,
                0,
                10,
                0);
            bool emptyOk = emptyRows.Length > 0
                && emptyRows[0].Label == "说明"
                && emptyRows[0].Value == TownDetailText.EmptyDescription;
            detail.Append("pure silo=").Append(siloOk)
                .Append(" empty=").Append(emptyOk).Append('\n');
            ok &= siloOk && emptyOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseTownDetail();
            _hud.CloseTown();
            _hud.CloseGrowth();
            _hud.CloseBible();
            _world.ClearSelection();
            _hud.ClearSelection();
            _simHost.Bind(liveSim);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        report = "towndetail[smoke] places=" + places
            + " investments=" + investments
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "towndetailDetail: " + detail.ToString().Replace("\n", " | ").TrimEnd(' ', '|')
            + "\n";
        return ok;
    }

    private string TownDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.TownDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendTownDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.TownDetailRowText(i)).Append('\n');
        }
    }
}
