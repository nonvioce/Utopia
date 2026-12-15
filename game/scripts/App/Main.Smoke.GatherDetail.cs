using System;
using System.Text;
using Funfun.Game.UI;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 采集点详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与规则/状态同源、三条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunGatherDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "gatherdetail[smoke] nodes=0 close=False back=False dim=True ok=False\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int nodes = sim.Content.GatheringNodes.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("GatherDetailOverlay");

        string CropName(string cropId) =>
            !string.IsNullOrEmpty(cropId)
            && sim.Content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
                ? crop.Name ?? string.Empty
                : string.Empty;

        string SeasonName(int index) =>
            index >= 0 && index < sim.Content.Calendar.Seasons.Count
                ? sim.Content.Calendar.Seasons[index].Name ?? string.Empty
                : "--";

        GatherDetailText.DetailRow[] ExpectedRows(GatheringNodeDef definition, int handle)
        {
            CommandResult check = sim.Validate(new Gather(definition.Id));
            bool canGather = check.IsSuccess;
            bool seasonClosed = check.Error == CommandError.SeasonClosed;
            int remaining = sim.Rules.Production.NodeRemaining(handle);
            long ticksUntilRegrow = check.Error == CommandError.NodeNotReady
                ? sim.Rules.Production.NodeTicksUntilRegrow(handle)
                : -1;
            string errorText = !check.IsSuccess
                && !seasonClosed
                && check.Error != CommandError.NodeNotReady
                ? CommandErrorText.Describe(check)
                : string.Empty;
            string cropText = GatherDetailText.CropText(
                definition.Crop,
                CropName(definition.Crop));
            string seasonsText = GatherDetailText.SeasonsText(
                definition.Seasons,
                sim.Content.Calendar.Seasons);
            return GatherDetailText.Rows(
                definition,
                cropText,
                seasonsText,
                canGather,
                remaining,
                seasonClosed,
                ticksUntilRegrow,
                errorText);
        }

        bool RowsMatch(GatherDetailText.DetailRow[] expected)
        {
            int count = _hud.GatherDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.GatherDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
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

            bool initialOk = !_hud.GatherDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            sim.Content.GatheringNodes.TryGet("oak_grove", out GatheringNodeDef? oakDef, out int oakHandle);
            sim.Content.GatheringNodes.TryGet("stone_pit", out GatheringNodeDef? stoneDef, out int stoneHandle);
            sim.Content.GatheringNodes.TryGet("maple_grove", out GatheringNodeDef? mapleDef, out int mapleHandle);
            string appleName = CropName("apple");
            string stoneCropName = CropName("stone");

            // —— 老橡树：行内「详情」入口与只读字段 ——
            _hud.OpenGathering();
            bool oakDetailEnabled = _hud.GatherDetailEnabled("oak_grove");
            GatherDetailText.DetailRow[] oakExpected = oakDef is null || oakHandle < 0
                ? Array.Empty<GatherDetailText.DetailRow>()
                : ExpectedRows(oakDef, oakHandle);
            _hud.PressGatherDetail("oak_grove");
            int oakRows = _hud.GatherDetailRowCount;
            string oakText = GatherDetailRowsText(oakRows);
            int oakRemaining = oakHandle >= 0
                ? sim.Rules.Production.NodeRemaining(oakHandle)
                : -1;
            bool oakOk = oakDef is not null
                && oakDetailEnabled
                && _hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && overlay.Visible
                && oakDef.Name == "老橡树"
                && _hud.GatherDetailTitle == oakDef.Name
                && _hud.GatherDetailKind == GatherDetailText.KindText
                && _hud.GatherDetailKind == "采集"
                && RowsMatch(oakExpected)
                && oakRows == 8
                && _hud.GatherDetailRowText(7)
                    == "当前状态 可采 " + oakRemaining + "/" + oakDef.MaxUnits
                && oakRemaining == oakDef.MaxUnits
                && _hud.GatherRowText("oak_grove").Contains(
                    "可采 " + oakRemaining + "/" + oakDef.MaxUnits,
                    StringComparison.Ordinal)
                && oakText.Contains(
                    GatherDetailText.KindTextOf(oakDef.Kind),
                    StringComparison.Ordinal)
                && oakText.Contains(appleName, StringComparison.Ordinal)
                && oakText.Contains(oakDef.GatherGold + " 金", StringComparison.Ordinal)
                && oakDef.GatherGold == 2
                && oakText.Contains(oakDef.MaxUnits + " 次", StringComparison.Ordinal)
                && oakDef.MaxUnits == 3
                && oakText.Contains(
                    GatherDetailText.RegrowText(oakDef.RegrowTicks),
                    StringComparison.Ordinal)
                && oakDef.RegrowTicks == 240
                && oakText.Contains("全季开放", StringComparison.Ordinal)
                && oakDef.X == 4
                && oakDef.Y == 2
                && oakText.Contains("第 4 列 · 第 2 行", StringComparison.Ordinal);
            detail.Append("oakOk=").Append(oakOk)
                .Append(" title=").Append(_hud.GatherDetailTitle)
                .Append(" rows=").Append(oakRows).Append('\n');
            AppendGatherDetailRows(detail, "oakRow", oakRows);
            ok &= oakOk;

            // —— 不关面板/浮层切到碎石坡与红叶林 ——
            GatherDetailText.DetailRow[] stoneExpected = stoneDef is null || stoneHandle < 0
                ? Array.Empty<GatherDetailText.DetailRow>()
                : ExpectedRows(stoneDef, stoneHandle);
            _hud.PressGatherDetail("stone_pit");
            int stoneRows = _hud.GatherDetailRowCount;
            string stoneText = GatherDetailRowsText(stoneRows);
            bool stoneOk = stoneDef is not null
                && _hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && overlay.Visible
                && stoneDef.Name == "碎石坡"
                && _hud.GatherDetailTitle == stoneDef.Name
                && _hud.GatherDetailKind == GatherDetailText.KindText
                && RowsMatch(stoneExpected)
                && stoneRows == 8
                && stoneText.Contains(
                    GatherDetailText.KindTextOf(stoneDef.Kind),
                    StringComparison.Ordinal)
                && stoneText.Contains(stoneCropName, StringComparison.Ordinal)
                && stoneText.Contains(stoneDef.GatherGold + " 金", StringComparison.Ordinal)
                && stoneDef.GatherGold == 0
                && stoneText.Contains(stoneDef.MaxUnits + " 次", StringComparison.Ordinal)
                && stoneDef.MaxUnits == 2
                && stoneText.Contains(
                    GatherDetailText.RegrowText(stoneDef.RegrowTicks),
                    StringComparison.Ordinal)
                && stoneDef.RegrowTicks == 360
                && stoneDef.X == 8
                && stoneDef.Y == 4
                && stoneText.Contains("第 8 列 · 第 4 行", StringComparison.Ordinal);
            detail.Append("stoneOk=").Append(stoneOk)
                .Append(" title=").Append(_hud.GatherDetailTitle)
                .Append(" rows=").Append(stoneRows).Append('\n');
            AppendGatherDetailRows(detail, "stoneRow", stoneRows);
            ok &= stoneOk;

            GatherDetailText.DetailRow[] mapleExpected = mapleDef is null || mapleHandle < 0
                ? Array.Empty<GatherDetailText.DetailRow>()
                : ExpectedRows(mapleDef, mapleHandle);
            _hud.PressGatherDetail("maple_grove");
            int mapleRows = _hud.GatherDetailRowCount;
            string mapleText = GatherDetailRowsText(mapleRows);
            string mapleSeasonName = mapleDef is not null && mapleDef.Seasons.Count > 0
                ? SeasonName(mapleDef.Seasons[0])
                : string.Empty;
            bool mapleOk = mapleDef is not null
                && _hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && overlay.Visible
                && mapleDef.Name == "红叶林"
                && _hud.GatherDetailTitle == mapleDef.Name
                && _hud.GatherDetailKind == GatherDetailText.KindText
                && RowsMatch(mapleExpected)
                && mapleRows == 8
                && mapleText.Contains(appleName, StringComparison.Ordinal)
                && mapleText.Contains(mapleDef.GatherGold + " 金", StringComparison.Ordinal)
                && mapleDef.GatherGold == 4
                && mapleText.Contains(
                    GatherDetailText.RegrowText(mapleDef.RegrowTicks),
                    StringComparison.Ordinal)
                && mapleDef.RegrowTicks == 480
                && mapleText.Contains(mapleSeasonName, StringComparison.Ordinal)
                && mapleSeasonName == "秋"
                && mapleText.Contains("季节关闭", StringComparison.Ordinal)
                && mapleDef.X == 1
                && mapleDef.Y == 20
                && mapleText.Contains("第 1 列 · 第 20 行", StringComparison.Ordinal);
            detail.Append("mapleOk=").Append(mapleOk)
                .Append(" title=").Append(_hud.GatherDetailTitle)
                .Append(" rows=").Append(mapleRows).Append('\n');
            AppendGatherDetailRows(detail, "mapleRow", mapleRows);
            ok &= mapleOk;

            // —— 采一次后再开详情：剩余次数与规则同源；采空后显示冷却 tick ——
            _hud.PressGather("oak_grove");
            _hud.PressGatherDetail("oak_grove");
            int oakAfterOne = sim.Rules.Production.NodeRemaining(oakHandle);
            bool afterOneOk = _hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && oakDef is not null
                && oakAfterOne == oakDef.MaxUnits - 1
                && _hud.GatherDetailRowText(7)
                    == "当前状态 可采 " + oakAfterOne + "/" + oakDef.MaxUnits;
            detail.Append("afterOneOk=").Append(afterOneOk)
                .Append(" remaining=").Append(oakAfterOne).Append('\n');
            ok &= afterOneOk;

            for (int i = 0; i < 8 && _hud.GatherEnabled("oak_grove"); i++)
            {
                _hud.PressGather("oak_grove");
            }

            long regrowTicks = sim.Rules.Production.NodeTicksUntilRegrow(oakHandle);
            _hud.PressGatherDetail("oak_grove");
            bool cooldownOk = _hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && regrowTicks >= 0
                && sim.Rules.Production.NodeRemaining(oakHandle) == 0
                && _hud.GatherDetailRowText(7)
                    == "当前状态 冷却 " + regrowTicks + " tick";
            detail.Append("cooldownOk=").Append(cooldownOk)
                .Append(" ticks=").Append(regrowTicks).Append('\n');
            ok &= cooldownOk;

            // —— 三条关闭路径：关详情不关采集面板 ——
            _hud.PressGatherDetailClose();
            closeOk = !_hud.GatherDetailOpen && _hud.GatherPanelOpen && !overlay.Visible;

            // 独立新档里采集会触发剧情弹窗；剧情层优先级高于采集详情，先收掉再测返回键分层。
            _hud.CloseStory();
            _hud.PressGatherDetail("oak_grove");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && !overlay.Visible;

            _hud.PressGatherDetail("oak_grove");
            _hud.PressGatherDetailBackdrop();
            dimOk = !_hud.GatherDetailOpen && _hud.GatherPanelOpen && !overlay.Visible;
            _hud.CloseGatherDetail();
            bool noopCloseOk = !_hud.GatherDetailOpen
                && _hud.GatherPanelOpen
                && !overlay.Visible;

            _hud.PressGatherDetail("oak_grove");
            _hud.CloseGathering();
            bool closeGatheringOk = !_hud.GatherDetailOpen
                && !_hud.GatherPanelOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" noopClose=").Append(noopCloseOk)
                .Append(" closeGathering=").Append(closeGatheringOk).Append('\n');
            ok &= closeOk && backOk && dimOk && noopCloseOk && closeGatheringOk;

            // —— 未开面板 / 未知 id 不打开 ——
            _hud.OpenGatherDetail("oak_grove");
            bool closedPanelOk = !_hud.GatherDetailOpen && !overlay.Visible;
            _hud.OpenGathering();
            _hud.OpenGatherDetail("no_such_node");
            bool unknownIdOk = !_hud.GatherDetailOpen && !overlay.Visible;

            // —— 互斥与无副作用：详情只读，不改金币/tick/暂停/速度/选中与剩余次数 ——
            _hud.OpenGatherDetail("stone_pit");
            bool detailBeforeTown = _hud.GatherDetailOpen;
            _hud.OpenTown();
            bool mutexTownOk = detailBeforeTown
                && !_hud.GatherDetailOpen
                && !overlay.Visible
                && _hud.TownPanelOpen;
            _hud.CloseTown();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenGathering();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int oakRemainingBefore = sim.Rules.Production.NodeRemaining(oakHandle);
            int stoneRemainingBefore = sim.Rules.Production.NodeRemaining(stoneHandle);
            _hud.OpenGatherDetail("stone_pit");
            bool stateOk = _hud.GatherDetailOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && sim.Rules.Production.NodeRemaining(oakHandle) == oakRemainingBefore
                && sim.Rules.Production.NodeRemaining(stoneHandle) == stoneRemainingBefore;
            _hud.CloseGatherDetail();
            _hud.CloseGathering();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexTown=").Append(mutexTownOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexTownOk;

            // —— 纯函数：零再生 / 空季节 / 越界季节 / 空 Crop 兜底 ——
            var probeDef = new GatheringNodeDef
            {
                Id = "probe_node",
                Name = "探针",
                Kind = GatheringKind.Tree,
                Crop = string.Empty,
                GatherGold = 0,
                MaxUnits = 0,
                RegrowTicks = 0,
                Seasons = Array.Empty<int>(),
                X = 0,
                Y = 0,
            };
            string probeSeasons = GatherDetailText.SeasonsText(
                probeDef.Seasons,
                sim.Content.Calendar.Seasons);
            GatherDetailText.DetailRow[] probeRows = GatherDetailText.Rows(
                probeDef,
                cropText: string.Empty,
                seasonsText: probeSeasons,
                canGather: false,
                remaining: 0,
                seasonClosed: false,
                ticksUntilRegrow: -1,
                errorText: string.Empty);

            string ProbeValue(string label)
            {
                for (int i = 0; i < probeRows.Length; i++)
                {
                    if (probeRows[i].Label == label)
                    {
                        return probeRows[i].Value;
                    }
                }

                return "<missing>";
            }

            bool probeOk = probeRows.Length == 8
                && ProbeValue("类型") == GatherDetailText.KindTextOf(GatheringKind.Tree)
                && ProbeValue("产出物品") == GatherDetailText.EmptyText
                && ProbeValue("每次金币") == "0 金"
                && ProbeValue("每轮次数") == "0 次"
                && ProbeValue("再生间隔") == "不再生"
                && ProbeValue("开放季节") == "全季开放"
                && ProbeValue("位置") == "第 0 列 · 第 0 行"
                && ProbeValue("当前状态") == "已采空"
                && GatherDetailText.CropText(probeDef.Crop, string.Empty) == "仅金币"
                && GatherDetailText.CropText("apple", string.Empty) == "apple"
                && GatherDetailText.CropText("apple", "测试作物名") == "测试作物名"
                && GatherDetailText.RegrowText(240) == "240 tick"
                && GatherDetailText.SeasonsText(
                    new[] { 99 },
                    sim.Content.Calendar.Seasons) == "--"
                && GatherDetailText.SeasonsText(
                    new[] { 2 },
                    sim.Content.Calendar.Seasons) == SeasonName(2)
                && GatherDetailText.SeasonsText(
                    new[] { 0 },
                    Array.Empty<SeasonDef>()) == "--";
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

        report = "gatherdetail[smoke] nodes=" + nodes
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "gatherdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string GatherDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.GatherDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendGatherDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.GatherDetailRowText(i)).Append('\n');
        }
    }
}
