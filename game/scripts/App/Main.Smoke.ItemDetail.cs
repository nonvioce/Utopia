using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 道具详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖道具行内「详情」入口、6 行只读字段、切换/持有数变化/幂等、
    /// 关闭路径、互斥、不改模拟状态与纯文案函数。
    /// </summary>
    private bool RunItemDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "itemdetail[smoke] items=0 close=False back=False dim=True ok=False\n"
                + "itemdetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        IContent content = sim.Content;
        int itemCount = content.Items.Count;

        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("ItemDetailOverlay");

        ItemDetailText.DetailRow[] ExpectedItemRows(string itemId)
        {
            if (!content.Items.TryGet(
                    itemId,
                    out ItemDef? definition,
                    out int handle)
                || definition is null)
            {
                return Array.Empty<ItemDetailText.DetailRow>();
            }

            int units = sim.Rules.Inventory.CountItems(handle);
            return ItemDetailText.Rows(definition, units);
        }

        bool MatchesExpected(ItemDetailText.DetailRow[] expected)
        {
            int count = _hud.ItemDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.ItemDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        bool MatchesSpec(params string[] expected)
        {
            int count = _hud.ItemDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.ItemDetailRowText(i) == expected[i];
            }

            return match;
        }

        static bool Spec(
            IReadOnlyList<ItemDetailText.DetailRow> rows,
            params string[] expected)
        {
            if (rows.Count != expected.Length)
            {
                return false;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Label + " " + rows[i].Value != expected[i])
                {
                    return false;
                }
            }

            return true;
        }

        static string ValueOf(
            IReadOnlyList<ItemDetailText.DetailRow> rows,
            string label)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Label == label)
                {
                    return rows[i].Value;
                }
            }

            return string.Empty;
        }

        bool ItemStockMatches(int[] before)
        {
            for (int i = 0; i < before.Length; i++)
            {
                if (sim.Rules.Inventory.CountItems(i) != before[i])
            {
                    return false;
                }
            }

            return true;
        }

        int TotalItemStock()
        {
            int total = 0;
            for (int i = 0; i < content.Items.Count; i++)
            {
                total += sim.Rules.Inventory.CountItems(i);
            }

            return total;
        }

        bool CheckSwitch(
            string itemId,
            ItemDef? definition,
            string title,
            out int rowCount,
            params string[] spec)
        {
            _hud.PressItemDetail(itemId);
            rowCount = _hud.ItemDetailRowCount;
            return definition is not null
                && _hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && overlay.Visible
                && _hud.ItemDetailTitle == title
                && _hud.ItemDetailTitle == definition.Name
                && _hud.ItemDetailKind == ItemDetailText.KindText
                && _hud.ItemDetailKind == "道具"
                && rowCount == 6
                && MatchesExpected(ExpectedItemRows(itemId))
                && MatchesSpec(spec);
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
            _hud.CloseItemDetail();
            _hud.CloseGrowthDetail();
            _hud.CloseGrowth();
            _hud.CloseCropDetail();
            _hud.CloseBuildDetail();
            _hud.CloseRequestDetail();
            _hud.CloseRequests();
            _hud.CloseContestDetail();
            _hud.CloseContests();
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

            bool initialOk = !_hud.ItemDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Items.TryGet("fertilizer", out ItemDef? fertDef, out _);
            content.Items.TryGet("watering_can", out ItemDef? wateringDef, out _);
            content.Items.TryGet("price_tag", out ItemDef? priceDef, out int priceHandle);
            content.Items.TryGet("grow_spray", out ItemDef? growSprayDef, out _);
            content.Items.TryGet("compost", out ItemDef? compostDef, out _);
            content.Items.TryGet("sprinkler", out ItemDef? sprinklerDef, out _);

            // —— 肥料：6 行只读字段（效果/说明/购买价/当前持有/持有上限/开局持有） ——
            _hud.OpenItems();
            bool fertDetailEnabled = _hud.ItemDetailEnabled("fertilizer");
            _hud.PressItemDetail("fertilizer");
            int fertRows = _hud.ItemDetailRowCount;
            bool fertOk = fertDef is not null
                && fertDetailEnabled
                && _hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && overlay.Visible
                && _hud.ItemDetailTitle == "肥料"
                && _hud.ItemDetailTitle == fertDef.Name
                && _hud.ItemDetailKind == ItemDetailText.KindText
                && _hud.ItemDetailKind == "道具"
                && fertRows == 6
                && MatchesExpected(ExpectedItemRows("fertilizer"))
                && MatchesSpec(
                    "效果 工量+20",
                    "说明 给全田作物追加生长进度",
                    "购买价 60 金",
                    "当前持有 1",
                    "持有上限 9",
                    "开局持有 1");
            detail.Append("fertOk=").Append(fertOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" kind=").Append(_hud.ItemDetailKind)
                .Append(" rows=").Append(fertRows).Append('\n');
            AppendItemDetailRows(detail, "fertRow", fertRows);
            ok &= fertOk;

            // —— 逐条切换（不关浮层）：洒水壶 / 加价牌 / 增产喷剂 / 堆肥 / 自动喷灌 ——
            bool wateringOk = CheckSwitch(
                "watering_can",
                wateringDef,
                "洒水壶",
                out int wateringRows,
                "效果 浇水",
                "说明 补满全田水分",
                "购买价 30 金",
                "当前持有 2",
                "持有上限 10",
                "开局持有 2");
            detail.Append("wateringOk=").Append(wateringOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(wateringRows).Append('\n');
            AppendItemDetailRows(detail, "wateringRow", wateringRows);
            ok &= wateringOk;

            bool priceTagOk = CheckSwitch(
                "price_tag",
                priceDef,
                "加价牌",
                out int priceTagRows,
                "效果 加价+5/单位",
                "说明 全田作物每单位加价 5 金",
                "购买价 80 金",
                "当前持有 0",
                "持有上限 5",
                "开局持有 0");
            detail.Append("priceTagOk=").Append(priceTagOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(priceTagRows).Append('\n');
            AppendItemDetailRows(detail, "priceTagRow", priceTagRows);
            ok &= priceTagOk;

            bool growSprayOk = CheckSwitch(
                "grow_spray",
                growSprayDef,
                "增产喷剂",
                out int growSprayRows,
                "效果 增产+1",
                "说明 全田作物额外增产 1 单位",
                "购买价 120 金",
                "当前持有 0",
                "持有上限 3",
                "开局持有 0");
            detail.Append("growSprayOk=").Append(growSprayOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(growSprayRows).Append('\n');
            AppendItemDetailRows(detail, "growSprayRow", growSprayRows);
            ok &= growSprayOk;

            bool compostOk = CheckSwitch(
                "compost",
                compostDef,
                "堆肥",
                out int compostRows,
                "效果 工量+40",
                "说明 大幅追加全田作物生长进度",
                "购买价 100 金",
                "当前持有 0",
                "持有上限 3",
                "开局持有 0");
            detail.Append("compostOk=").Append(compostOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(compostRows).Append('\n');
            AppendItemDetailRows(detail, "compostRow", compostRows);
            ok &= compostOk;

            bool sprinklerOk = CheckSwitch(
                "sprinkler",
                sprinklerDef,
                "自动喷灌",
                out int sprinklerRows,
                "效果 浇水",
                "说明 补满全田水分",
                "购买价 150 金",
                "当前持有 0",
                "持有上限 2",
                "开局持有 0");
            detail.Append("sprinklerOk=").Append(sprinklerOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(sprinklerRows).Append('\n');
            AppendItemDetailRows(detail, "sprinklerRow", sprinklerRows);
            ok &= sprinklerOk;

            // —— 持有数变化后重读：买加价牌 → 持有 1；用加价牌 → 持有 0 ——
            _hud.PressItemDetailClose();
            sim.Execute(new GrantGold(2000));
            long goldAfterSupplement = GoldOf(sim);
            sim.Execute(new BuyItem("price_tag"));
            _hud.PressItemDetail("price_tag");
            int priceBoughtRows = _hud.ItemDetailRowCount;
            bool priceBoughtOk = priceDef is not null
                && _hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && overlay.Visible
                && _hud.ItemDetailTitle == "加价牌"
                && _hud.ItemDetailTitle == priceDef.Name
                && _hud.ItemDetailKind == ItemDetailText.KindText
                && priceBoughtRows == 6
                && MatchesExpected(ExpectedItemRows("price_tag"))
                && MatchesSpec(
                    "效果 加价+5/单位",
                    "说明 全田作物每单位加价 5 金",
                    "购买价 80 金",
                    "当前持有 1",
                    "持有上限 5",
                    "开局持有 0")
                && priceHandle >= 0
                && sim.Rules.Inventory.CountItems(priceHandle) == 1;
            detail.Append("priceBoughtOk=").Append(priceBoughtOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(priceBoughtRows)
                .Append(" goldAfterSupplement=").Append(goldAfterSupplement)
                .Append('\n');
            AppendItemDetailRows(detail, "priceBoughtRow", priceBoughtRows);
            ok &= priceBoughtOk;

            CommandResult useResult = sim.Execute(new UseItem("price_tag"));
            _hud.PressItemDetail("price_tag");
            int priceUsedRows = _hud.ItemDetailRowCount;
            int priceUsedUnits = priceHandle >= 0
                ? sim.Rules.Inventory.CountItems(priceHandle)
                : -1;
            string priceUsedValue = _hud.ItemDetailRowText(3);
            bool priceUsedOk = priceDef is not null
                && _hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && overlay.Visible
                && _hud.ItemDetailTitle == "加价牌"
                && _hud.ItemDetailTitle == priceDef.Name
                && priceUsedRows == 6
                && MatchesExpected(ExpectedItemRows("price_tag"))
                && priceUsedValue
                    == "当前持有 " + ItemDetailText.UnitsText(priceUsedUnits)
                && ((useResult.IsSuccess && priceUsedUnits == 0)
                    || (!useResult.IsSuccess && priceUsedUnits == 1));
            detail.Append("priceUsedOk=").Append(priceUsedOk)
                .Append(" useOk=").Append(useResult.IsSuccess)
                .Append(" useError=").Append(useResult.Error)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(priceUsedRows)
                .Append(" units=").Append(priceUsedUnits).Append('\n');
            AppendItemDetailRows(detail, "priceUsedRow", priceUsedRows);
            ok &= priceUsedOk;

            // —— 重复打开幂等：连调两次只换内容，浮层保持打开 ——
            bool repeatBefore = _hud.ItemDetailOpen && overlay.Visible;
            _hud.OpenItemDetail("fertilizer");
            _hud.OpenItemDetail("fertilizer");
            int repeatRows = _hud.ItemDetailRowCount;
            bool repeatOk = repeatBefore
                && fertDef is not null
                && _hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && overlay.Visible
                && _hud.ItemDetailTitle == "肥料"
                && _hud.ItemDetailTitle == fertDef.Name
                && _hud.ItemDetailKind == ItemDetailText.KindText
                && repeatRows == 6
                && MatchesExpected(ExpectedItemRows("fertilizer"));
            detail.Append("repeatOk=").Append(repeatOk)
                .Append(" title=").Append(_hud.ItemDetailTitle)
                .Append(" rows=").Append(repeatRows).Append('\n');
            ok &= repeatOk;

            // —— 关闭路径：关闭按钮 / 返回键 / 遮罩 / 切面板 / 回操作栏 / 切仓库 ——
            _hud.CloseStory();
            _hud.PressItemDetailClose();
            closeOk = !_hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && !overlay.Visible;

            _hud.CloseStory();
            _hud.OpenItemDetail("fertilizer");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && !overlay.Visible;

            _hud.OpenItemDetail("fertilizer");
            _hud.PressItemDetailBackdrop();
            dimOk = !_hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && !overlay.Visible;

            _hud.OpenItemDetail("fertilizer");
            _hud.OpenBuilds();
            bool buildsCloseOk = !_hud.ItemDetailOpen
                && !overlay.Visible
                && _hud.BuildPanelOpen;

            _hud.OpenItems();
            _hud.OpenItemDetail("fertilizer");
            _hud.OpenActions();
            bool actionsCloseOk = !_hud.ItemDetailOpen && !overlay.Visible;

            _hud.OpenItems();
            _hud.OpenItemDetail("fertilizer");
            _hud.OpenWarehouse();
            bool warehouseCloseOk = !_hud.ItemDetailOpen
                && !overlay.Visible
                && _hud.WarehouseOpen;

            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" builds=").Append(buildsCloseOk)
                .Append(" actions=").Append(actionsCloseOk)
                .Append(" warehouse=").Append(warehouseCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && buildsCloseOk
                && actionsCloseOk && warehouseCloseOk;

            // —— 互斥/不穿透：道具面板未开 / 未知 id / 空串空白串 / 种子 / 采集 ——
            _hud.OpenActions();
            _hud.OpenItemDetail("fertilizer");
            bool closedPanelOk = !_hud.ItemDetailOpen && !overlay.Visible;

            _hud.OpenItems();
            _hud.OpenItemDetail("no_such_item");
            _hud.OpenItemDetail(string.Empty);
            _hud.OpenItemDetail("   ");
            bool unknownIdOk = _hud.ItemPanelOpen
                && !_hud.ItemDetailOpen
                && !overlay.Visible;

            _hud.OpenItemDetail("fertilizer");
            bool detailBeforeSeeds = _hud.ItemDetailOpen;
            _hud.OpenSeeds();
            bool mutexSeedsOk = detailBeforeSeeds
                && !_hud.ItemDetailOpen
                && !overlay.Visible
                && _hud.SeedPanelOpen;

            _hud.OpenItems();
            _hud.OpenItemDetail("fertilizer");
            bool detailBeforeGather = _hud.ItemDetailOpen;
            _hud.OpenGathering();
            bool mutexGatherOk = detailBeforeGather
                && !_hud.ItemDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;

            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" mutexSeeds=").Append(mutexSeedsOk)
                .Append(" mutexGather=").Append(mutexGatherOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && mutexSeedsOk && mutexGatherOk;

            // —— 打开/切换/关闭详情不改模拟状态与选中，也不发任何命令 ——
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenItems();
            _hud.OpenItemDetail("fertilizer");
            bool stateOpenBefore = _hud.ItemDetailOpen && overlay.Visible;
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            var itemStockBefore = new int[itemCount];
            for (int i = 0; i < itemCount; i++)
            {
                itemStockBefore[i] = sim.Rules.Inventory.CountItems(i);
            }

            int totalStockBefore = TotalItemStock();
            _hud.PressItemDetail("price_tag");
            bool stateSwitchOk = stateOpenBefore
                && _hud.ItemDetailOpen
                && overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && ItemStockMatches(itemStockBefore)
                && TotalItemStock() == totalStockBefore;
            _hud.PressItemDetailClose();
            bool stateCloseOk = !_hud.ItemDetailOpen
                && _hud.ItemPanelOpen
                && !overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && ItemStockMatches(itemStockBefore)
                && TotalItemStock() == totalStockBefore;
            bool stateOk = stateSwitchOk && stateCloseOk;
            detail.Append("state=").Append(stateOk)
                .Append(" gold=").Append(stateGold)
                .Append(" tick=").Append(stateTick)
                .Append(" paused=").Append(statePaused)
                .Append(" speed=").Append(stateSpeed)
                .Append(" selection=").Append(stateSelection)
                .Append(" totalStock=").Append(totalStockBefore).Append('\n');
            ok &= stateOk;

            _hud.OpenActions();
            _world.ClearSelection();

            // —— 纯函数：默认/满值探针与 helper ——
            var probe = new ItemDef
            {
                Id = "probe_item",
                Name = "探针道具",
            };
            bool probeOk = Spec(
                ItemDetailText.Rows(probe, 0),
                "效果 浇水",
                "说明 无",
                "购买价 无",
                "当前持有 0",
                "持有上限 不限",
                "开局持有 0");

            var probe2 = new ItemDef
            {
                Id = "probe_item2",
                Name = "探针道具二",
                Description = "测试说明",
                Kind = ItemKind.Price,
                Value = 5,
                Price = 80,
                Have = 1,
                HaveMax = 5,
            };
            bool probe2Ok = Spec(
                ItemDetailText.Rows(probe2, 2),
                "效果 加价+5/单位",
                "说明 测试说明",
                "购买价 80 金",
                "当前持有 2",
                "持有上限 5",
                "开局持有 1");

            var workProbe = new ItemDef
            {
                Id = "probe_work",
                Name = "工量探针",
                Kind = ItemKind.Work,
                Value = 20,
                HaveMax = 0,
            };
            ItemDetailText.DetailRow[] workRows =
                ItemDetailText.Rows(workProbe, 0);
            bool workProbeOk = ValueOf(workRows, "效果") == "工量+20"
                && ValueOf(workRows, "持有上限") == "不限";

            var quantityProbe = new ItemDef
            {
                Id = "probe_quantity",
                Name = "增产探针",
                Kind = ItemKind.Quantity,
                Value = 1,
            };
            bool quantityProbeOk =
                ValueOf(ItemDetailText.Rows(quantityProbe, 0), "效果") == "增产+1";

            var unknownKindProbe = new ItemDef
            {
                Id = "probe_unknown_kind",
                Name = "未知探针",
                Kind = (ItemKind)99,
                Value = 3,
            };
            bool unknownKindOk =
                ValueOf(ItemDetailText.Rows(unknownKindProbe, 0), "效果") == "99";

            bool helperOk =
                ItemDetailText.GoldText(0) == "无"
                && ItemDetailText.GoldText(60) == "60 金"
                && ItemDetailText.UnitsText(0) == "0"
                && ItemDetailText.UnitsText(9) == "9"
                && ItemDetailText.CapText(0) == "不限"
                && ItemDetailText.CapText(3) == "3"
                && ItemDetailText.TextOrNone("  ") == "无"
                && ItemDetailText.TextOrNone(" 说明 ") == "说明";

            detail.Append("pure probe=").Append(probeOk)
                .Append(" probe2=").Append(probe2Ok)
                .Append(" work=").Append(workProbeOk)
                .Append(" quantity=").Append(quantityProbeOk)
                .Append(" unknownKind=").Append(unknownKindOk)
                .Append(" helper=").Append(helperOk).Append('\n');
            ok &= probeOk && probe2Ok && workProbeOk && quantityProbeOk
                && unknownKindOk && helperOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseItemDetail();
            _hud.CloseGrowthDetail();
            _hud.CloseGrowth();
            _hud.CloseCropDetail();
            _hud.CloseBuildDetail();
            _hud.CloseRequestDetail();
            _hud.CloseRequests();
            _hud.CloseContestDetail();
            _hud.CloseContests();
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
            _hud.CloseStory();
            _world.ClearSelection();
            _hud.ClearSelection();
            _simHost.Bind(liveSim);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        report = "itemdetail[smoke] items=" + itemCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "itemdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private void AppendItemDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.ItemDetailRowText(i)).Append('\n');
        }
    }
}
