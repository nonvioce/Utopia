using System;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 观光点详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与规则/状态同源、掉落与零值兜底、三条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunTourDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "tourdetail[smoke] tours=0 close=False back=False dim=True ok=False\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int tours = sim.Content.Tours.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("TourDetailOverlay");

        string ItemName(string itemId) =>
            sim.Content.Items.TryGet(itemId, out ItemDef? item, out _) && item is not null
                ? item.Name ?? itemId
                : itemId;

        string CharacterName(TourDef definition)
        {
            if (string.IsNullOrEmpty(definition.CharacterId)
                || !sim.Content.Characters.TryGet(
                    definition.CharacterId,
                    out CharacterDef? character,
                    out _)
                || character is null)
            {
                return string.Empty;
            }

            return character.Name ?? string.Empty;
        }

        TourDetailText.DetailRow[] ExpectedRows(TourDef definition, int handle)
        {
            TourState state = TourPanel.StateOf(sim, handle);
            return TourDetailText.Rows(
                definition,
                CharacterName(definition),
                TourPanel.ConditionText(sim.Content, definition),
                sim.Rules.Tours.IsTourDiscovered(handle),
                sim.Rules.Tours.IsTourOnCooldown(handle),
                sim.Rules.Tours.TourScore(handle),
                state.ExecNum,
                state.BestScore,
                TourDetailText.DropText(definition.DropItems, ItemName));
        }

        bool RowsMatch(TourDetailText.DetailRow[] expected)
        {
            int count = _hud.TourDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.TourDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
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

            bool initialOk = !_hud.TourDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            // —— 星光露营详情：行内「详情」入口、规则评分同源与字段展示 ——
            sim.Content.Tours.TryGet("starlight", out TourDef? starlightDef, out int starlightHandle);
            TourDetailText.DetailRow[] starExpected = starlightDef is null || starlightHandle < 0
                ? Array.Empty<TourDetailText.DetailRow>()
                : ExpectedRows(starlightDef, starlightHandle);
            _hud.OpenTours();
            bool starDetailEnabled = _hud.TourDetailEnabled("starlight");
            _hud.PressTourDetail("starlight");
            int starRows = _hud.TourDetailRowCount;
            string starText = TourDetailRowsText(starRows);
            bool starOk = starlightDef is not null
                && starDetailEnabled
                && _hud.TourDetailOpen
                && _hud.ToursPanelOpen
                && overlay.Visible
                && starlightDef.Name == "星光露营"
                && _hud.TourDetailTitle == starlightDef.Name
                && _hud.TourDetailKind == TourDetailText.KindText
                && _hud.TourDetailKind == "观光"
                && RowsMatch(starExpected)
                && starRows == TourDetailText.Rows(
                    starlightDef,
                    CharacterName(starlightDef),
                    TourPanel.ConditionText(sim.Content, starlightDef),
                    sim.Rules.Tours.IsTourDiscovered(starlightHandle),
                    sim.Rules.Tours.IsTourOnCooldown(starlightHandle),
                    sim.Rules.Tours.TourScore(starlightHandle),
                    TourPanel.StateOf(sim, starlightHandle).ExecNum,
                    TourPanel.StateOf(sim, starlightHandle).BestScore,
                    TourDetailText.DropText(starlightDef.DropItems, ItemName)).Length
                && _hud.TourDetailRowText(0)
                    == "当前评分 " + sim.Rules.Tours.TourScore(starlightHandle)
                && _hud.TourDetailRowText(3) == "评分基数 " + starlightDef.ScoreBase
                && _hud.TourDetailRowText(4) == "吸引力 " + starlightDef.Appeal
                && _hud.TourDetailRowText(5) == "人气 " + starlightDef.Popular
                && _hud.TourDetailRowText(7) == "冷却月数 " + starlightDef.CooldownMonths + " 个月"
                && starText.Contains(starlightDef.Num + " 人", StringComparison.Ordinal)
                && starText.Contains(starlightDef.ExecCost + " 金", StringComparison.Ordinal)
                && starText.Contains(starlightDef.CooldownMonths + " 个月", StringComparison.Ordinal)
                && starText.Contains(
                    starlightDef.MoneyMin + "–" + starlightDef.MoneyMax + " 金",
                    StringComparison.Ordinal)
                && starText.Contains(
                    starlightDef.ResearchMin + "–" + starlightDef.ResearchMax,
                    StringComparison.Ordinal)
                && sim.Content.Crops.TryGet(
                    starlightDef.DiscoverCrop,
                    out CropDef? strawberryCrop,
                    out _)
                && strawberryCrop is not null
                && starText.Contains("仓库有 " + strawberryCrop.Name, StringComparison.Ordinal);
            bool starDropsOk = starlightDef is not null;
            if (starlightDef is not null)
            {
                for (int i = 0; i < starlightDef.DropItems.Count; i++)
                {
                    string dropName = ItemName(starlightDef.DropItems[i].ItemId);
                    starDropsOk &= starText.Contains(dropName, StringComparison.Ordinal);
                }
            }

            starOk &= starDropsOk;
            detail.Append("starOk=").Append(starOk)
                .Append(" title=").Append(_hud.TourDetailTitle)
                .Append(" kind=").Append(_hud.TourDetailKind)
                .Append(" rows=").Append(starRows).Append('\n');
            AppendTourDetailRows(detail, "starRow", starRows);
            ok &= starOk;

            // —— 不关面板/浮层切到谷仓品鉴：标题、掉落名与零研究点兜底 ——
            sim.Content.Tours.TryGet("barn_tasting", out TourDef? barnDef, out int barnHandle);
            TourDetailText.DetailRow[] barnExpected = barnDef is null || barnHandle < 0
                ? Array.Empty<TourDetailText.DetailRow>()
                : ExpectedRows(barnDef, barnHandle);
            _hud.PressTourDetail("barn_tasting");
            int barnRows = _hud.TourDetailRowCount;
            string barnText = TourDetailRowsText(barnRows);
            string fertilizerName = ItemName("fertilizer");
            bool barnOk = barnDef is not null
                && _hud.TourDetailOpen
                && _hud.ToursPanelOpen
                && barnDef.Name == "谷仓品鉴"
                && _hud.TourDetailTitle == barnDef.Name
                && _hud.TourDetailKind == TourDetailText.KindText
                && RowsMatch(barnExpected)
                && barnText.Contains(fertilizerName, StringComparison.Ordinal)
                && barnDef.ResearchMin == 0
                && barnDef.ResearchMax == 0
                && _hud.TourDetailRowText(10) == "研究点奖励 " + TourDetailText.EmptyText;
            detail.Append("barnOk=").Append(barnOk)
                .Append(" title=").Append(_hud.TourDetailTitle)
                .Append(" rows=").Append(barnRows).Append('\n');
            AppendTourDetailRows(detail, "barnRow", barnRows);
            ok &= barnOk;

            // —— 发现并执行谷仓品鉴后再打开：已执行次数与最佳评分来自 TourState ——
            sim.Execute(new GrantGold(5000));
            _hud.PressTourDiscover();
            bool barnCanExecute = _hud.TourActionEnabled("barn_tasting");
            _hud.PressTourExecute("barn_tasting");
            TourState barnState = barnHandle >= 0
                ? TourPanel.StateOf(sim, barnHandle)
                : default;
            TourDetailText.DetailRow[] barnAfterExpected = barnDef is null || barnHandle < 0
                ? Array.Empty<TourDetailText.DetailRow>()
                : ExpectedRows(barnDef, barnHandle);
            _hud.PressTourDetail("barn_tasting");
            int barnAfterRows = _hud.TourDetailRowCount;
            string barnAfterText = TourDetailRowsText(barnAfterRows);
            bool barnAfterOk = barnDef is not null
                && barnCanExecute
                && barnState.ExecNum == 1
                && _hud.TourDetailOpen
                && _hud.ToursPanelOpen
                && RowsMatch(barnAfterExpected)
                && barnAfterText.Contains(
                    "已执行 " + barnState.ExecNum + " 次",
                    StringComparison.Ordinal)
                && barnAfterText.Contains(
                    "最佳 " + barnState.BestScore,
                    StringComparison.Ordinal)
                && _hud.TourDetailRowText(barnAfterRows - 1).Contains(
                    "冷却中",
                    StringComparison.Ordinal);
            detail.Append("barnAfterOk=").Append(barnAfterOk)
                .Append(" execNum=").Append(barnState.ExecNum)
                .Append(" best=").Append(barnState.BestScore)
                .Append(" rows=").Append(barnAfterRows).Append('\n');
            AppendTourDetailRows(detail, "barnAfterRow", barnAfterRows);
            ok &= barnAfterOk;

            // —— 三条关闭路径：关详情不关观光面板 ——
            _hud.CloseStory();
            _hud.PressTourDetailClose();
            closeOk = !_hud.TourDetailOpen && _hud.ToursPanelOpen && !overlay.Visible;

            _hud.PressTourDetail("starlight");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.TourDetailOpen
                && _hud.ToursPanelOpen
                && !overlay.Visible;

            _hud.PressTourDetail("starlight");
            _hud.PressTourDetailBackdrop();
            dimOk = !_hud.TourDetailOpen && _hud.ToursPanelOpen && !overlay.Visible;

            _hud.PressTourDetail("starlight");
            _hud.CloseTours();
            bool closeToursOk = !_hud.TourDetailOpen
                && !_hud.ToursPanelOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" closeTours=").Append(closeToursOk).Append('\n');
            ok &= closeOk && backOk && dimOk && closeToursOk;

            // —— 互斥与无副作用：详情只读，不改金币/tick/暂停/速度/选中与冷却 ——
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenTours();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            bool cooldownBefore = barnHandle >= 0
                && sim.Rules.Tours.IsTourOnCooldown(barnHandle);
            bool discoveredBefore = barnHandle >= 0
                && sim.Rules.Tours.IsTourDiscovered(barnHandle);
            _hud.OpenTourDetail("starlight");
            bool stateOk = _hud.TourDetailOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && barnHandle >= 0
                && sim.Rules.Tours.IsTourOnCooldown(barnHandle) == cooldownBefore
                && sim.Rules.Tours.IsTourDiscovered(barnHandle) == discoveredBefore;

            _hud.OpenTown();
            bool mutexTownOk = !_hud.TourDetailOpen && !overlay.Visible;
            _hud.CloseTown();
            detail.Append("state=").Append(stateOk)
                .Append(" mutexTown=").Append(mutexTownOk).Append('\n');
            ok &= stateOk && mutexTownOk;

            // —— 纯函数：空角色/空掉落/零冷却与零奖励兜底、掉落文案拼接 ——
            var probeDef = new TourDef
            {
                Id = "probe_tour",
                Name = "探针",
                CharacterId = string.Empty,
                Num = 1,
                ScoreBase = 100,
                Appeal = 0,
                Popular = 0,
                ExecCost = 0,
                CooldownMonths = 0,
                MoneyMin = 0,
                MoneyMax = 0,
                ResearchMin = 0,
                ResearchMax = 0,
                DropItems = Array.Empty<TourDropDef>(),
            };
            string probeDrop = TourDetailText.DropText(probeDef.DropItems, id => id);
            TourDetailText.DetailRow[] probeRows = TourDetailText.Rows(
                probeDef,
                characterName: string.Empty,
                conditionText: string.Empty,
                discovered: false,
                onCooldown: false,
                currentScore: 0,
                execNum: 0,
                bestScore: 0,
                dropText: probeDrop);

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

            bool probeOk = probeRows.Length == 13
                && ProbeValue("主持角色") == TourDetailText.EmptyText
                && ProbeValue("发现条件") == "无条件"
                && ProbeValue("冷却月数") == "0 个月"
                && ProbeValue("金币奖励") == TourDetailText.EmptyText
                && ProbeValue("研究点奖励") == TourDetailText.EmptyText
                && ProbeValue("道具掉落") == TourDetailText.EmptyText
                && ProbeValue("当前状态") == "未发现"
                && probeDrop == string.Empty;
            bool dropFormatOk = TourDetailText.DropText(
                    new[] { new TourDropDef(60, "compost") },
                    _ => "堆肥")
                == "堆肥（最多 60%）";
            detail.Append("pure probe=").Append(probeOk)
                .Append(" drop=").Append(dropFormatOk).Append('\n');
            ok &= probeOk && dropFormatOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseTourDetail();
            _hud.CloseTours();
            _hud.CloseTown();
            _world.ClearSelection();
            _hud.ClearSelection();
            _simHost.Bind(liveSim);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        report = "tourdetail[smoke] tours=" + tours
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "tourdetailDetail: " + detail.ToString().Replace("\n", " | ").TrimEnd(' ', '|')
            + "\n";
        return ok;
    }

    private string TourDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.TourDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendTourDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.TourDetailRowText(i)).Append('\n');
        }
    }
}
