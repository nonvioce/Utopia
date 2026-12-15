using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 动物详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖商店行内详情入口、内容与 Validate 状态同源、购买后已养数与缺口文案刷新、
    /// 三条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunAnimalDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "animaldetail[smoke] animals=0 close=False back=False dim=True ok=False\n"
                + "animaldetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int animalCount = sim.Content.Animals.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("AnimalDetailOverlay");
        IContent content = sim.Content;

        string ProductName(string cropId) =>
            content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
                ? crop.Name
                : cropId;

        AnimalDetailText.DetailRow[] ExpectedRows(AnimalDef definition, int handle)
        {
            CommandResult check = sim.Validate(new BuyAnimal(definition.Id));
            bool canBuy = check.IsSuccess;
            string errorText = canBuy ? string.Empty : CommandErrorText.Describe(check);
            string productName = string.IsNullOrEmpty(definition.Product)
                ? string.Empty
                : ProductName(definition.Product);
            string feedName = string.IsNullOrEmpty(definition.FeedCrop)
                ? string.Empty
                : ProductName(definition.FeedCrop);
            return AnimalDetailText.Rows(
                definition,
                productName,
                feedName,
                sim.Rules.Production.AnimalCount(handle),
                sim.Calendar.TicksPerHour,
                canBuy,
                errorText);
        }

        bool RowsMatch(AnimalDetailText.DetailRow[] expected)
        {
            int count = _hud.AnimalDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.AnimalDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        bool StockMatches(int[] before)
        {
            for (int i = 0; i < before.Length; i++)
            {
                if (sim.Rules.Inventory.CountUnits(i) != before[i])
                {
                    return false;
                }
            }

            return true;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
            _hud.CloseAnimalDetail();
            _hud.CloseShop();
            _hud.CloseRecipeDetail();
            _hud.CloseWorkerDetail();
            _hud.CloseWorkers();
            _hud.CloseVehicleDetail();
            _hud.CloseVehicles();
            _hud.CloseGatherDetail();
            _hud.CloseGathering();
            _hud.CloseTourDetail();
            _hud.CloseTours();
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

            bool initialOk = !_hud.AnimalDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Animals.TryGet("cow", out AnimalDef? cowDef, out int cowHandle);
            content.Animals.TryGet("chicken", out AnimalDef? chickenDef, out int chickenHandle);
            string cowProduct = cowDef is null ? string.Empty : ProductName(cowDef.Product);
            string cowFeed = cowDef is null || string.IsNullOrEmpty(cowDef.FeedCrop)
                ? string.Empty
                : ProductName(cowDef.FeedCrop);
            string chickenProduct = chickenDef is null
                ? string.Empty
                : ProductName(chickenDef.Product);
            string chickenFeed = chickenDef is null || string.IsNullOrEmpty(chickenDef.FeedCrop)
                ? string.Empty
                : ProductName(chickenDef.FeedCrop);
            int cowOwned0 = cowDef is null
                ? 0
                : sim.Rules.Production.AnimalCount(cowHandle);
            int chickenOwned0 = chickenDef is null
                ? 0
                : sim.Rules.Production.AnimalCount(chickenHandle);

            // —— 商店行内「详情」：奶牛 7 行只读字段，当前状态来自 ValidateBuyAnimal ——
            _hud.OpenShop();
            bool detailEnabled = _hud.AnimalDetailEnabled("cow")
                && _hud.AnimalDetailEnabled("chicken");
            _hud.PressAnimalDetail("cow");
            int cowRows = _hud.AnimalDetailRowCount;
            string cowText = AnimalDetailRowsText(cowRows);
            bool cowOk = cowDef is not null
                && detailEnabled
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && overlay.Visible
                && _hud.AnimalDetailTitle == cowDef.Name
                && _hud.AnimalDetailKind == AnimalDetailText.KindText
                && _hud.AnimalDetailKind == "动物"
                && cowRows == 7
                && RowsMatch(ExpectedRows(cowDef, cowHandle))
                && cowText.Contains(
                    "产物 " + cowProduct + " × " + cowDef.YieldUnits,
                    StringComparison.Ordinal)
                && cowText.Contains("买价 320 金", StringComparison.Ordinal)
                && cowText.Contains(
                    "饲料 " + cowFeed + " × " + cowDef.FeedUnits,
                    StringComparison.Ordinal)
                && cowText.Contains("成长时长 立即", StringComparison.Ordinal)
                && cowText.Contains("产出间隔 40 小时", StringComparison.Ordinal)
                && cowText.Contains("已养 " + cowOwned0, StringComparison.Ordinal)
                && cowText.Contains("当前状态 可购买", StringComparison.Ordinal);
            detail.Append("cowOk=").Append(cowOk)
                .Append(" title=").Append(_hud.AnimalDetailTitle)
                .Append(" kind=").Append(_hud.AnimalDetailKind)
                .Append(" rows=").Append(cowRows).Append('\n');
            AppendAnimalDetailRows(detail, "cowRow", cowRows);
            ok &= cowOk;

            // —— 不关面板/浮层切到鸡：标题/产物/饲料/时长随动物切换 ——
            _hud.PressAnimalDetail("chicken");
            int chickenRows = _hud.AnimalDetailRowCount;
            string chickenText = AnimalDetailRowsText(chickenRows);
            bool chickenOk = chickenDef is not null
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && overlay.Visible
                && _hud.AnimalDetailTitle == chickenDef.Name
                && _hud.AnimalDetailKind == AnimalDetailText.KindText
                && chickenRows == 7
                && RowsMatch(ExpectedRows(chickenDef, chickenHandle))
                && chickenText.Contains(
                    "产物 " + chickenProduct + " × " + chickenDef.YieldUnits,
                    StringComparison.Ordinal)
                && chickenText.Contains("买价 120 金", StringComparison.Ordinal)
                && chickenText.Contains(
                    "饲料 " + chickenFeed + " × " + chickenDef.FeedUnits,
                    StringComparison.Ordinal)
                && chickenText.Contains("成长时长 立即", StringComparison.Ordinal)
                && chickenText.Contains("产出间隔 28 小时", StringComparison.Ordinal)
                && chickenText.Contains("已养 " + chickenOwned0, StringComparison.Ordinal)
                && chickenText.Contains("当前状态 可购买", StringComparison.Ordinal);
            detail.Append("chickenOk=").Append(chickenOk)
                .Append(" title=").Append(_hud.AnimalDetailTitle)
                .Append(" kind=").Append(_hud.AnimalDetailKind)
                .Append(" rows=").Append(chickenRows).Append('\n');
            AppendAnimalDetailRows(detail, "chickenRow", chickenRows);
            ok &= chickenOk;

            // —— 走契约命令买一只鸡 + 一头牛后，已养数 +1、状态变金币不够 ——
            bool boughtChicken = _simHost.TryBuyAnimal("chicken");
            bool boughtCow = _simHost.TryBuyAnimal("cow");
            _hud.RefreshShop();
            _hud.PressAnimalDetail("chicken");
            int chickenPoorRows = _hud.AnimalDetailRowCount;
            string chickenPoorText = AnimalDetailRowsText(chickenPoorRows);
            int chickenOwnedAfter = sim.Rules.Production.AnimalCount(chickenHandle);
            string chickenError = chickenDef is null
                ? string.Empty
                : CommandErrorText.Describe(sim.Validate(new BuyAnimal("chicken")));
            bool poorChickenOk = chickenDef is not null
                && boughtChicken
                && boughtCow
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && _hud.AnimalDetailTitle == chickenDef.Name
                && chickenPoorRows == 7
                && RowsMatch(ExpectedRows(chickenDef, chickenHandle))
                && chickenOwnedAfter == chickenOwned0 + 1
                && chickenPoorText.Contains(
                    "已养 " + chickenOwnedAfter,
                    StringComparison.Ordinal)
                && chickenError.Length > 0
                && chickenPoorText.Contains(
                    "当前状态 不可购买 · " + chickenError,
                    StringComparison.Ordinal);
            detail.Append("poorChickenOk=").Append(poorChickenOk)
                .Append(" status=").Append(_hud.AnimalDetailRowText(6)).Append('\n');
            AppendAnimalDetailRows(detail, "poorChickenRow", chickenPoorRows);
            ok &= poorChickenOk;

            _hud.PressAnimalDetail("cow");
            int cowPoorRows = _hud.AnimalDetailRowCount;
            string cowPoorText = AnimalDetailRowsText(cowPoorRows);
            int cowOwnedAfter = sim.Rules.Production.AnimalCount(cowHandle);
            string cowError = cowDef is null
                ? string.Empty
                : CommandErrorText.Describe(sim.Validate(new BuyAnimal("cow")));
            bool poorCowOk = cowDef is not null
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && _hud.AnimalDetailTitle == cowDef.Name
                && cowPoorRows == 7
                && RowsMatch(ExpectedRows(cowDef, cowHandle))
                && cowOwnedAfter == cowOwned0 + 1
                && cowPoorText.Contains("已养 " + cowOwnedAfter, StringComparison.Ordinal)
                && cowError.Length > 0
                && cowPoorText.Contains(
                    "当前状态 不可购买 · " + cowError,
                    StringComparison.Ordinal);
            detail.Append("poorCowOk=").Append(poorCowOk)
                .Append(" status=").Append(_hud.AnimalDetailRowText(6)).Append('\n');
            AppendAnimalDetailRows(detail, "poorCowRow", cowPoorRows);
            ok &= poorCowOk;

            // —— 重复打开幂等：只换内容，不重复初始化 ——
            _hud.PressAnimalDetail("chicken");
            _hud.PressAnimalDetail("chicken");
            int repeatRows = _hud.AnimalDetailRowCount;
            bool repeatOk = chickenDef is not null
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && overlay.Visible
                && _hud.AnimalDetailTitle == chickenDef.Name
                && repeatRows == 7
                && RowsMatch(ExpectedRows(chickenDef, chickenHandle));
            detail.Append("repeatOk=").Append(repeatOk).Append('\n');
            ok &= repeatOk;

            // —— 三条关闭路径：关闭按钮 / 返回键 / 点遮罩；切 tab 与关商店也收起 ——
            _hud.CloseStory();
            _hud.PressAnimalDetailClose();
            closeOk = !_hud.AnimalDetailOpen && _hud.ShopOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressAnimalDetail("cow");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.AnimalDetailOpen
                && _hud.ShopOpen
                && !overlay.Visible;

            _hud.PressAnimalDetail("cow");
            _hud.PressAnimalDetailBackdrop();
            dimOk = !_hud.AnimalDetailOpen && _hud.ShopOpen && !overlay.Visible;

            _hud.PressAnimalDetail("cow");
            _hud.OpenWarehouse();
            bool modeCloseOk = !_hud.AnimalDetailOpen && !overlay.Visible;

            _hud.OpenShop();
            _hud.PressAnimalDetail("cow");
            _hud.CloseShop();
            bool shopCloseOk = !_hud.AnimalDetailOpen && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk)
                .Append(" shop=").Append(shopCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk && shopCloseOk;

            // —— 互斥/不穿透：商店未开、未知 id / 空 id 不打开；切面板收起；不改模拟状态 ——
            _hud.OpenActions();
            _hud.OpenAnimalDetail("cow");
            bool closedPanelOk = !_hud.AnimalDetailOpen && !overlay.Visible;
            _hud.OpenShop();
            _hud.OpenAnimalDetail("no_such_animal");
            _hud.OpenAnimalDetail(string.Empty);
            _hud.PressAnimalDetail("no_such_animal");
            bool unknownIdOk = !_hud.AnimalDetailOpen && !overlay.Visible;

            _hud.PressAnimalDetail("cow");
            bool detailBeforeGathering = _hud.AnimalDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.AnimalDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenShop();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int cropCount = content.Crops.Count;
            var stockBefore = new int[cropCount];
            for (int i = 0; i < cropCount; i++)
            {
                stockBefore[i] = sim.Rules.Inventory.CountUnits(i);
            }

            int chickenOwnedState = sim.Rules.Production.AnimalCount(chickenHandle);
            int cowOwnedState = sim.Rules.Production.AnimalCount(cowHandle);
            _hud.PressAnimalDetail("chicken");
            bool chickenStateOpen = _hud.AnimalDetailOpen;
            _hud.PressAnimalDetail("cow");
            bool stateOk = chickenStateOpen
                && _hud.AnimalDetailOpen
                && _hud.ShopOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore)
                && sim.Rules.Production.AnimalCount(chickenHandle) == chickenOwnedState
                && sim.Rules.Production.AnimalCount(cowHandle) == cowOwnedState;
            _hud.CloseAnimalDetail();
            _hud.OpenActions();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 空值回退 / 时长 / 状态 ——
            var probeDef = new AnimalDef
            {
                Id = "probe_animal",
                Name = "探针动物",
                BuyCost = 0,
                FeedCrop = string.Empty,
                FeedUnits = 0,
                GrowTicks = 0,
                ProduceTicks = 7,
                Product = string.Empty,
                YieldUnits = 0,
                Source = string.Empty,
            };
            AnimalDetailText.DetailRow[] probeRows = AnimalDetailText.Rows(
                probeDef,
                productName: string.Empty,
                feedName: string.Empty,
                ownedCount: 0,
                ticksPerHour: 15,
                canBuy: false,
                errorText: string.Empty);
            bool probeOk = probeRows.Length == 7
                && probeRows[0].Label + " " + probeRows[0].Value == "产物 无"
                && probeRows[1].Label + " " + probeRows[1].Value == "买价 0 金"
                && probeRows[2].Label + " " + probeRows[2].Value == "饲料 不吃饲料"
                && probeRows[3].Label + " " + probeRows[3].Value == "成长时长 立即"
                && probeRows[4].Label + " " + probeRows[4].Value == "产出间隔 7 tick"
                && probeRows[5].Label + " " + probeRows[5].Value == "已养 0"
                && probeRows[6].Label + " " + probeRows[6].Value == "当前状态 不可购买"
                && AnimalDetailText.ProductText(string.Empty, 3) == "无"
                && AnimalDetailText.ProductText("鸡蛋", 0) == "无"
                && AnimalDetailText.ProductText("鸡蛋", 3) == "鸡蛋 × 3"
                && AnimalDetailText.FeedText(string.Empty, 1) == "不吃饲料"
                && AnimalDetailText.FeedText("玉米", 2) == "玉米 × 2"
                && AnimalDetailText.DurationText(0, 15) == "立即"
                && AnimalDetailText.DurationText(420, 15) == "28 小时"
                && AnimalDetailText.DurationText(600, 15) == "40 小时"
                && AnimalDetailText.DurationText(7, 15) == "7 tick"
                && AnimalDetailText.DurationText(7, 0) == "7 tick"
                && AnimalDetailText.StatusText(true, string.Empty) == "可购买"
                && AnimalDetailText.StatusText(false, "金币不够") == "不可购买 · 金币不够";
            detail.Append("pure probe=").Append(probeOk).Append('\n');
            ok &= probeOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseAnimalDetail();
            _hud.CloseShop();
            _hud.CloseRecipeDetail();
            _hud.CloseWorkerDetail();
            _hud.CloseWorkers();
            _hud.CloseVehicleDetail();
            _hud.CloseVehicles();
            _hud.CloseGatherDetail();
            _hud.CloseGathering();
            _hud.CloseTourDetail();
            _hud.CloseTours();
            _hud.CloseTown();
            _world.ClearSelection();
            _hud.ClearSelection();
            _simHost.Bind(liveSim);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        report = "animaldetail[smoke] animals=" + animalCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "animaldetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string AnimalDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.AnimalDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendAnimalDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.AnimalDetailRowText(i)).Append('\n');
        }
    }
}
