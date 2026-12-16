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
    /// 成长详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖执照/研究行内「详情」入口、6 行只读字段、切换/状态变化/幂等、
    /// 关闭路径、互斥、不改模拟状态与纯文案函数。
    /// </summary>
    private bool RunGrowthDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "growthdetail[smoke] licenses=0 research=0"
                + " close=False back=False dim=True ok=False\n"
                + "growthdetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        IContent content = sim.Content;
        int licenseCount = content.Licenses.Count;
        int researchCount = content.Research.Count;

        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("GrowthDetailOverlay");

        GrowthDetailText.DetailRow[] ExpectedLicenseRows(string licenseId)
        {
            if (!content.Licenses.TryGet(
                    licenseId,
                    out LicenseDef? definition,
                    out int handle)
                || definition is null)
            {
                return Array.Empty<GrowthDetailText.DetailRow>();
            }

            var targetNames = new List<string>(definition.Targets.Count);
            for (int i = 0; i < definition.Targets.Count; i++)
            {
                targetNames.Add(GrowthPanel.TargetName(
                    content,
                    definition.Kind,
                    definition.Targets[i]));
            }

            bool unlocked = sim.Rules.Unlocks.IsLicenseUnlocked(handle);
            return GrowthDetailText.LicenseRows(definition, targetNames, unlocked);
        }

        GrowthDetailText.DetailRow[] ExpectedResearchRows(string researchId)
        {
            if (!content.Research.TryGet(
                    researchId,
                    out ResearchDef? definition,
                    out int handle)
                || definition is null)
            {
                return Array.Empty<GrowthDetailText.DetailRow>();
            }

            bool done = sim.Rules.Unlocks.IsResearchUnlocked(handle);
            bool prereqMet = sim.Rules.Unlocks.IsResearchPrerequisiteMet(handle);
            string prereqName = string.Empty;
            if (!string.IsNullOrWhiteSpace(definition.Requires))
            {
                prereqName = content.Research.TryGet(
                        definition.Requires,
                        out ResearchDef? required,
                        out _)
                    && required is not null
                        ? required.Name
                        : definition.Requires;
            }

            string targetName = string.Empty;
            if (!string.IsNullOrWhiteSpace(definition.Target))
            {
                targetName = GrowthPanel.TargetName(
                    content,
                    LicenseKind.Crop,
                    definition.Target);
            }

            return GrowthDetailText.ResearchRows(
                definition,
                done,
                prereqMet,
                prereqName,
                targetName);
        }

        bool MatchesExpected(GrowthDetailText.DetailRow[] expected)
        {
            int count = _hud.GrowthDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.GrowthDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        bool MatchesSpec(params string[] expected)
        {
            int count = _hud.GrowthDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.GrowthDetailRowText(i) == expected[i];
            }

            return match;
        }

        bool HasRow(string text)
        {
            for (int i = 0; i < _hud.GrowthDetailRowCount; i++)
            {
                if (_hud.GrowthDetailRowText(i) == text)
                {
                    return true;
                }
            }

            return false;
        }

        static bool Spec(
            IReadOnlyList<GrowthDetailText.DetailRow> rows,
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
            IReadOnlyList<GrowthDetailText.DetailRow> rows,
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

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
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

            bool initialOk = !_hud.GrowthDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Licenses.TryGet(
                "strawberry_license",
                out LicenseDef? strawberryDef,
                out _);
            content.Licenses.TryGet(
                "market_license",
                out LicenseDef? marketDef,
                out _);
            content.Licenses.TryGet(
                "craft_license",
                out LicenseDef? craftDef,
                out _);
            content.Research.TryGet("soil_study", out ResearchDef? soilDef, out _);
            content.Research.TryGet(
                "carrot_breed",
                out ResearchDef? carrotDef,
                out _);
            content.Research.TryGet(
                "pumpkin_breed",
                out ResearchDef? pumpkinDef,
                out _);
            content.Research.TryGet(
                "strawberry_study",
                out ResearchDef? strawberryStudyDef,
                out _);

            // —— 执照详情：草莓执照 6 行只读字段 ——
            _hud.OpenGrowth();
            bool strawberryDetailEnabled = _hud.LicenseDetailEnabled("strawberry_license");
            _hud.PressLicenseDetail("strawberry_license");
            int strawberryRows = _hud.GrowthDetailRowCount;
            bool strawberryOk = strawberryDef is not null
                && strawberryDetailEnabled
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "草莓执照"
                && _hud.GrowthDetailTitle == strawberryDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindLicense
                && _hud.GrowthDetailKind == "执照"
                && strawberryRows == 6
                && MatchesExpected(ExpectedLicenseRows("strawberry_license"))
                && MatchesSpec(
                    "类别 作物执照",
                    "说明 允许种植与销售草莓。",
                    "覆盖内容 草莓",
                    "购买价 160 金",
                    "开局解锁 否",
                    "当前状态 未解锁");
            detail.Append("strawberryOk=").Append(strawberryOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" kind=").Append(_hud.GrowthDetailKind)
                .Append(" rows=").Append(strawberryRows).Append('\n');
            AppendGrowthDetailRows(detail, "strawberryRow", strawberryRows);
            ok &= strawberryOk;

            // —— 切换执照：商店执照 / 加工执照 ——
            _hud.PressLicenseDetail("market_license");
            int marketRows = _hud.GrowthDetailRowCount;
            bool marketOk = marketDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "商店执照"
                && _hud.GrowthDetailTitle == marketDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindLicense
                && _hud.GrowthDetailKind == "执照"
                && marketRows == 6
                && MatchesExpected(ExpectedLicenseRows("market_license"))
                && MatchesSpec(
                    "类别 建筑执照",
                    "说明 允许建造商店；开局默认解锁。",
                    "覆盖内容 商店",
                    "购买价 220 金",
                    "开局解锁 是",
                    "当前状态 已解锁");
            detail.Append("marketOk=").Append(marketOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(marketRows).Append('\n');
            AppendGrowthDetailRows(detail, "marketRow", marketRows);
            ok &= marketOk;

            _hud.PressLicenseDetail("craft_license");
            int craftRows = _hud.GrowthDetailRowCount;
            bool craftOk = craftDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "加工执照"
                && _hud.GrowthDetailTitle == craftDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindLicense
                && _hud.GrowthDetailKind == "执照"
                && craftRows == 6
                && MatchesExpected(ExpectedLicenseRows("craft_license"))
                && MatchesSpec(
                    "类别 配方执照",
                    "说明 允许使用炖菜相关配方；开局默认解锁。",
                    "覆盖内容 炖菜预制、蔬菜炖锅",
                    "购买价 260 金",
                    "开局解锁 是",
                    "当前状态 已解锁");
            detail.Append("craftOk=").Append(craftOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(craftRows).Append('\n');
            AppendGrowthDetailRows(detail, "craftRow", craftRows);
            ok &= craftOk;

            // —— 研究详情：土壤学 / 胡萝卜育种 / 南瓜育种 / 草莓栽培 ——
            _hud.PressResearchDetail("soil_study");
            int soilRows = _hud.GrowthDetailRowCount;
            bool soilOk = soilDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "土壤学"
                && _hud.GrowthDetailTitle == soilDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindResearch
                && _hud.GrowthDetailKind == "研究"
                && soilRows == 6
                && MatchesExpected(ExpectedResearchRows("soil_study"))
                && MatchesSpec(
                    "说明 研究土壤肥力，提升全局售价。",
                    "研究效果 全局售价 +3%",
                    "研究费 100 金",
                    "前置研究 无前置",
                    "前置状态 无前置",
                    "当前状态 未完成");
            detail.Append("soilOk=").Append(soilOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" kind=").Append(_hud.GrowthDetailKind)
                .Append(" rows=").Append(soilRows).Append('\n');
            AppendGrowthDetailRows(detail, "soilRow", soilRows);
            ok &= soilOk;

            _hud.PressResearchDetail("carrot_breed");
            int carrotRows = _hud.GrowthDetailRowCount;
            bool carrotUnmetOk = carrotDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "胡萝卜育种"
                && _hud.GrowthDetailTitle == carrotDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindResearch
                && carrotRows == 6
                && MatchesExpected(ExpectedResearchRows("carrot_breed"))
                && MatchesSpec(
                    "说明 改良胡萝卜品种，提高胡萝卜售价。",
                    "研究效果 胡萝卜售价 +5%",
                    "研究费 180 金",
                    "前置研究 土壤学",
                    "前置状态 未满足",
                    "当前状态 未完成");
            detail.Append("carrotUnmetOk=").Append(carrotUnmetOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(carrotRows).Append('\n');
            AppendGrowthDetailRows(detail, "carrotRow", carrotRows);
            ok &= carrotUnmetOk;

            _hud.PressResearchDetail("pumpkin_breed");
            int pumpkinRows = _hud.GrowthDetailRowCount;
            bool pumpkinOk = pumpkinDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "南瓜育种"
                && _hud.GrowthDetailTitle == pumpkinDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindResearch
                && pumpkinRows == 6
                && MatchesExpected(ExpectedResearchRows("pumpkin_breed"))
                && MatchesSpec(
                    "说明 继续改良南瓜，提高南瓜售价。",
                    "研究效果 南瓜售价 +7%",
                    "研究费 240 金",
                    "前置研究 胡萝卜育种",
                    "前置状态 未满足",
                    "当前状态 未完成");
            detail.Append("pumpkinOk=").Append(pumpkinOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(pumpkinRows).Append('\n');
            AppendGrowthDetailRows(detail, "pumpkinRow", pumpkinRows);
            ok &= pumpkinOk;

            _hud.PressResearchDetail("strawberry_study");
            int strawberryStudyRows = _hud.GrowthDetailRowCount;
            bool strawberryStudyOk = strawberryStudyDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "草莓栽培"
                && _hud.GrowthDetailTitle == strawberryStudyDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindResearch
                && strawberryStudyRows == 6
                && MatchesExpected(ExpectedResearchRows("strawberry_study"))
                && MatchesSpec(
                    "说明 研究草莓的栽培与保存，提高草莓售价。",
                    "研究效果 草莓售价 +6%",
                    "研究费 260 金",
                    "前置研究 土壤学",
                    "前置状态 未满足",
                    "当前状态 未完成");
            detail.Append("strawberryStudyOk=").Append(strawberryStudyOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(strawberryStudyRows).Append('\n');
            AppendGrowthDetailRows(detail, "strawberryStudyRow", strawberryStudyRows);
            ok &= strawberryStudyOk;

            // —— 状态变化后重读：买土壤学 → 胡萝卜育种前置已满足；买胡萝卜育种 → 已完成；买执照 → 已解锁 ——
            _hud.PressGrowthDetailClose();
            if (GoldOf(sim) < 2000)
            {
                sim.Execute(new GrantGold(2000));
            }

            long goldAfterSupplement = GoldOf(sim);
            bool soilBuyEnabled = _hud.ResearchBuyEnabled("soil_study");
            _hud.PressResearchBuy("soil_study");
            _hud.PressResearchDetail("carrot_breed");
            int carrotPrereqRows = _hud.GrowthDetailRowCount;
            bool carrotPrereqMetOk = carrotDef is not null
                && soilBuyEnabled
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "胡萝卜育种"
                && _hud.GrowthDetailTitle == carrotDef.Name
                && carrotPrereqRows == 6
                && MatchesExpected(ExpectedResearchRows("carrot_breed"))
                && HasRow("前置状态 已满足")
                && HasRow("当前状态 未完成");
            detail.Append("carrotPrereqMetOk=").Append(carrotPrereqMetOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(carrotPrereqRows).Append('\n');
            AppendGrowthDetailRows(detail, "carrotMetRow", carrotPrereqRows);
            ok &= carrotPrereqMetOk;

            bool carrotBuyEnabled = _hud.ResearchBuyEnabled("carrot_breed");
            _hud.PressResearchBuy("carrot_breed");
            _hud.PressResearchDetail("carrot_breed");
            int carrotDoneRows = _hud.GrowthDetailRowCount;
            bool carrotDoneOk = carrotDef is not null
                && carrotBuyEnabled
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && _hud.GrowthDetailTitle == "胡萝卜育种"
                && _hud.GrowthDetailTitle == carrotDef.Name
                && carrotDoneRows == 6
                && MatchesExpected(ExpectedResearchRows("carrot_breed"))
                && HasRow("前置状态 已满足")
                && HasRow("当前状态 已完成");
            detail.Append("carrotDoneOk=").Append(carrotDoneOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(carrotDoneRows).Append('\n');
            AppendGrowthDetailRows(detail, "carrotDoneRow", carrotDoneRows);
            ok &= carrotDoneOk;

            bool strawberryBuyEnabled = _hud.LicenseBuyEnabled("strawberry_license");
            _hud.PressLicenseBuy("strawberry_license");
            _hud.PressLicenseDetail("strawberry_license");
            int strawberryUnlockedRows = _hud.GrowthDetailRowCount;
            bool strawberryUnlockedOk = strawberryDef is not null
                && strawberryBuyEnabled
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && _hud.GrowthDetailTitle == "草莓执照"
                && _hud.GrowthDetailTitle == strawberryDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindLicense
                && strawberryUnlockedRows == 6
                && MatchesExpected(ExpectedLicenseRows("strawberry_license"))
                && HasRow("当前状态 已解锁");
            detail.Append("strawberryUnlockedOk=").Append(strawberryUnlockedOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(strawberryUnlockedRows)
                .Append(" goldAfterSupplement=").Append(goldAfterSupplement).Append('\n');
            AppendGrowthDetailRows(detail, "strawberryUnlockedRow", strawberryUnlockedRows);
            ok &= strawberryUnlockedOk;

            // —— 重复打开幂等：连调两次只换内容，浮层保持打开 ——
            bool repeatBefore = _hud.GrowthDetailOpen && overlay.Visible;
            _hud.OpenGrowthDetailResearch("soil_study");
            _hud.OpenGrowthDetailResearch("soil_study");
            int repeatRows = _hud.GrowthDetailRowCount;
            bool repeatOk = repeatBefore
                && soilDef is not null
                && _hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && overlay.Visible
                && _hud.GrowthDetailTitle == "土壤学"
                && _hud.GrowthDetailTitle == soilDef.Name
                && _hud.GrowthDetailKind == GrowthDetailText.KindResearch
                && repeatRows == 6
                && MatchesExpected(ExpectedResearchRows("soil_study"));
            detail.Append("repeatOk=").Append(repeatOk)
                .Append(" title=").Append(_hud.GrowthDetailTitle)
                .Append(" rows=").Append(repeatRows).Append('\n');
            ok &= repeatOk;

            // —— 关闭路径：关闭按钮 / 返回键 / 遮罩 / 切面板 / 开门 / 切仓库 ——
            _hud.CloseStory();
            _hud.PressGrowthDetailClose();
            closeOk = !_hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && !overlay.Visible;

            _hud.CloseStory();
            _hud.OpenGrowthDetailResearch("soil_study");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && !overlay.Visible;

            _hud.OpenGrowthDetailResearch("soil_study");
            _hud.PressGrowthDetailBackdrop();
            dimOk = !_hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && !overlay.Visible;

            _hud.OpenGrowthDetailResearch("soil_study");
            _hud.OpenTown();
            bool townCloseOk = !_hud.GrowthDetailOpen
                && !overlay.Visible
                && _hud.TownPanelOpen;
            _hud.CloseTown();

            _hud.OpenGrowth();
            _hud.OpenGrowthDetailResearch("carrot_breed");
            _hud.OpenWarehouse();
            bool warehouseCloseOk = !_hud.GrowthDetailOpen
                && !overlay.Visible
                && _hud.WarehouseOpen;
            _hud.OpenActions();

            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" town=").Append(townCloseOk)
                .Append(" warehouse=").Append(warehouseCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && townCloseOk && warehouseCloseOk;

            // —— 互斥/不穿透：成长面板未开 / 未知 id / 空 id / 采集 / 种子 / 建造 ——
            _hud.CloseGrowth();
            _hud.OpenGrowthDetailLicense("strawberry_license");
            _hud.OpenGrowthDetailResearch("soil_study");
            bool closedPanelOk = !_hud.GrowthDetailOpen && !overlay.Visible;

            _hud.OpenGrowth();
            _hud.OpenGrowthDetailLicense("no_such_license");
            _hud.OpenGrowthDetailResearch("no_such_research");
            _hud.OpenGrowthDetailLicense(string.Empty);
            _hud.OpenGrowthDetailResearch(string.Empty);
            bool unknownIdOk = _hud.GrowthPanelOpen
                && !_hud.GrowthDetailOpen
                && !overlay.Visible;

            _hud.OpenGrowth();
            _hud.OpenGrowthDetailResearch("soil_study");
            bool detailBeforeGather = _hud.GrowthDetailOpen;
            _hud.OpenGathering();
            bool mutexGatherOk = detailBeforeGather
                && !_hud.GrowthDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            _hud.OpenGrowth();
            _hud.OpenGrowthDetailLicense("strawberry_license");
            bool detailBeforeSeeds = _hud.GrowthDetailOpen;
            _hud.OpenSeeds();
            bool mutexSeedsOk = detailBeforeSeeds
                && !_hud.GrowthDetailOpen
                && !overlay.Visible
                && _hud.SeedPanelOpen;

            _hud.OpenGrowth();
            _hud.OpenGrowthDetailLicense("strawberry_license");
            bool detailBeforeBuilds = _hud.GrowthDetailOpen;
            _hud.OpenBuilds();
            bool mutexBuildsOk = detailBeforeBuilds
                && !_hud.GrowthDetailOpen
                && !overlay.Visible
                && _hud.BuildPanelOpen;
            _hud.OpenActions();

            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" mutexGather=").Append(mutexGatherOk)
                .Append(" mutexSeeds=").Append(mutexSeedsOk)
                .Append(" mutexBuilds=").Append(mutexBuildsOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && mutexGatherOk
                && mutexSeedsOk && mutexBuildsOk;

            // —— 打开/切换/关闭详情不改模拟状态与选中，也不发任何命令 ——
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenGrowth();
            _hud.OpenGrowthDetailResearch("carrot_breed");
            bool stateOpenBefore = _hud.GrowthDetailOpen && overlay.Visible;
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int unitCount = content.Crops.Count;
            var stockBefore = new int[unitCount];
            for (int i = 0; i < unitCount; i++)
            {
                stockBefore[i] = sim.Rules.Inventory.CountUnits(i);
            }

            int itemCount = content.Items.Count;
            var itemStockBefore = new int[itemCount];
            for (int i = 0; i < itemCount; i++)
            {
                itemStockBefore[i] = sim.Rules.Inventory.CountItems(i);
            }

            int totalStockBefore = TotalStock(sim);
            _hud.PressLicenseDetail("strawberry_license");
            bool stateLicenseOk = stateOpenBefore
                && _hud.GrowthDetailOpen
                && overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore)
                && ItemStockMatches(itemStockBefore)
                && TotalStock(sim) == totalStockBefore;
            _hud.PressResearchDetail("carrot_breed");
            bool stateResearchOk = _hud.GrowthDetailOpen
                && overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore)
                && ItemStockMatches(itemStockBefore)
                && TotalStock(sim) == totalStockBefore;
            _hud.PressGrowthDetailClose();
            bool stateCloseOk = !_hud.GrowthDetailOpen
                && _hud.GrowthPanelOpen
                && !overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore)
                && ItemStockMatches(itemStockBefore)
                && TotalStock(sim) == totalStockBefore;
            bool stateOk = stateLicenseOk && stateResearchOk && stateCloseOk;
            detail.Append("state=").Append(stateOk)
                .Append(" gold=").Append(stateGold)
                .Append(" tick=").Append(stateTick)
                .Append(" paused=").Append(statePaused)
                .Append(" speed=").Append(stateSpeed)
                .Append(" selection=").Append(stateSelection)
                .Append(" totalStock=").Append(totalStockBefore).Append('\n');
            ok &= stateOk;

            _hud.CloseGrowth();
            _hud.OpenActions();
            _world.ClearSelection();

            // —— 纯函数：默认/满值探针与 helper ——
            var probeLicense = new LicenseDef
            {
                Id = "probe_license",
                Name = "探针执照",
            };
            GrowthDetailText.DetailRow[] probeLicenseRows =
                GrowthDetailText.LicenseRows(probeLicense, Array.Empty<string>(), false);
            bool probeLicenseOk = Spec(
                probeLicenseRows,
                "类别 作物执照",
                "说明 无",
                "覆盖内容 无",
                "购买价 无",
                "开局解锁 否",
                "当前状态 未解锁");

            var probeLicense2 = new LicenseDef
            {
                Id = "probe_license2",
                Name = "探针执照二",
                Description = "测试说明",
                Kind = LicenseKind.Recipe,
                Targets = new[] { "a", "b" },
                Cost = 250,
                UnlockedByDefault = true,
            };
            GrowthDetailText.DetailRow[] probeLicense2Rows =
                GrowthDetailText.LicenseRows(probeLicense2, new[] { "甲", "乙" }, true);
            bool probeLicense2Ok = Spec(
                probeLicense2Rows,
                "类别 配方执照",
                "说明 测试说明",
                "覆盖内容 甲、乙",
                "购买价 250 金",
                "开局解锁 是",
                "当前状态 已解锁");

            var probeResearch = new ResearchDef
            {
                Id = "probe_research",
                Name = "探针研究",
            };
            GrowthDetailText.DetailRow[] probeResearchRows = GrowthDetailText.ResearchRows(
                probeResearch,
                false,
                false,
                string.Empty,
                string.Empty);
            bool probeResearchOk = Spec(
                probeResearchRows,
                "说明 无",
                "研究效果 全局售价 0%",
                "研究费 无",
                "前置研究 无前置",
                "前置状态 无前置",
                "当前状态 未完成");

            var probeResearch2 = new ResearchDef
            {
                Id = "probe_research2",
                Name = "探针研究二",
                Description = "研究说明",
                Cost = 180,
                Requires = "soil_study",
                Effect = ResearchEffect.CropSellBp,
                Target = "carrot",
                Value = 500,
            };
            GrowthDetailText.DetailRow[] probeResearch2MetRows =
                GrowthDetailText.ResearchRows(
                    probeResearch2,
                    false,
                    true,
                    "土壤学",
                    "胡萝卜");
            bool probeResearch2MetOk = Spec(
                probeResearch2MetRows,
                "说明 研究说明",
                "研究效果 胡萝卜售价 +5%",
                "研究费 180 金",
                "前置研究 土壤学",
                "前置状态 已满足",
                "当前状态 未完成");

            GrowthDetailText.DetailRow[] probeResearch2DoneRows =
                GrowthDetailText.ResearchRows(
                    probeResearch2,
                    true,
                    false,
                    "土壤学",
                    "胡萝卜");
            bool probeResearch2DoneOk = Spec(
                probeResearch2DoneRows,
                "说明 研究说明",
                "研究效果 胡萝卜售价 +5%",
                "研究费 180 金",
                "前置研究 土壤学",
                "前置状态 未满足",
                "当前状态 已完成");

            var unlockProbe = new ResearchDef
            {
                Id = "probe_unlock",
                Name = "解锁探针",
                Effect = ResearchEffect.UnlockCrop,
                Target = "strawberry",
                Value = 0,
            };
            GrowthDetailText.DetailRow[] unlockProbeRows =
                GrowthDetailText.ResearchRows(
                    unlockProbe,
                    false,
                    false,
                    string.Empty,
                    "草莓");
            bool unlockProbeOk = ValueOf(unlockProbeRows, "研究效果") == "解锁作物 草莓";

            GrowthDetailText.DetailRow[] missingPrereqRows =
                GrowthDetailText.ResearchRows(
                    probeResearch2,
                    false,
                    true,
                    string.Empty,
                    "胡萝卜");
            bool missingPrereqOk = ValueOf(missingPrereqRows, "前置研究") == "无"
                && ValueOf(missingPrereqRows, "前置状态") == "已满足";

            bool helperOk =
                GrowthDetailText.Percent(300) == "+3%"
                && GrowthDetailText.Percent(-250) == "-2.5%"
                && GrowthDetailText.Percent(0) == "0%"
                && GrowthDetailText.GoldText(0) == "无"
                && GrowthDetailText.BoolText(false) == "否"
                && GrowthDetailText.TextOrNone("  ") == "无"
                && GrowthDetailText.TargetsText(Array.Empty<string>()) == "无"
                && GrowthDetailText.TargetsText(new[] { " ", "甲" }) == "甲"
                && GrowthDetailText.ResearchEffectText(
                    ResearchEffect.CropSellBp,
                    500,
                    string.Empty) == "作物售价 +5%";

            detail.Append("pure license=").Append(probeLicenseOk)
                .Append(" license2=").Append(probeLicense2Ok)
                .Append(" research=").Append(probeResearchOk)
                .Append(" research2Met=").Append(probeResearch2MetOk)
                .Append(" research2Done=").Append(probeResearch2DoneOk)
                .Append(" unlock=").Append(unlockProbeOk)
                .Append(" missingPrereq=").Append(missingPrereqOk)
                .Append(" helper=").Append(helperOk).Append('\n');
            ok &= probeLicenseOk && probeLicense2Ok && probeResearchOk
                && probeResearch2MetOk && probeResearch2DoneOk
                && unlockProbeOk && missingPrereqOk && helperOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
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

        report = "growthdetail[smoke] licenses=" + licenseCount
            + " research=" + researchCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "growthdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private void AppendGrowthDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.GrowthDetailRowText(i)).Append('\n');
        }
    }
}
