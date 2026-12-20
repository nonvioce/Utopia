using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.World;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// --emptycheck：Debug 空列表内容启动（或 --empty-content），逐个打开列表面板，
    /// 断言可见空态都具备 48 图标 + 非空说明 + 可见可点的下一步按钮，
    /// 并验证「无工人 / 无作物」引导与下一步按钮链路。
    /// </summary>
    private async void RunEmptyCheckAndQuit(ISimulation sim)
    {
        UiMotion.ReducedMotion = true;
        GetTree().Root.Size = new Vector2I(1080, 1920);
        await SettleEmptyCheckFrames();

        var report = new StringBuilder();
        report.AppendLine("== emptycheck ==");
        report.AppendLine(
            "content: animals=" + sim.Content.Animals.Count
            + " buildings=" + sim.Content.Buildings.Count
            + " workers=" + sim.Content.Workers.Count
            + " requests=" + sim.Content.Requests.Count
            + " skills=" + sim.Content.Skills.Count
            + " bibles=" + sim.Content.Bibles.Count
            + " items=" + sim.Content.Items.Count
            + " vehicles=" + sim.Content.Vehicles.Count
            + " tours=" + sim.Content.Tours.Count
            + " contests=" + sim.Content.Contests.Count
            + " logDefs=" + sim.Content.EventLogs.Count
            + " stories=" + sim.Content.Stories.Count
            + " stock=" + TotalStock(sim));

        bool ok = sim.Content.Animals.Count == 0
            && sim.Content.Buildings.Count == 0
            && sim.Content.Workers.Count == 0
            && sim.Content.Requests.Count == 0
            && sim.Content.Skills.Count == 0
            && sim.Content.Bibles.Count == 0
            && sim.Content.Items.Count == 0
            && sim.Content.Vehicles.Count == 0
            && sim.Content.Tours.Count == 0
            && sim.Content.Contests.Count == 0
            && sim.Content.EventLogs.Count == 0
            && sim.Content.Stories.Count == 0
            && TotalStock(sim) == 0;

        var panels = new (string Name, Action Open, Action Close)[]
        {
            ("warehouse", _hud.OpenWarehouse, _hud.OpenActions),
            ("shop", _hud.OpenShop, _hud.CloseShop),
            ("requests", _hud.OpenRequests, _hud.CloseRequests),
            ("skills", _hud.OpenSkillShop, _hud.CloseSkillShop),
            ("bibles", _hud.OpenBible, _hud.CloseBible),
            ("log", _hud.OpenLog, _hud.CloseLog),
            ("workers", _hud.OpenWorkers, _hud.CloseWorkers),
            ("gather", _hud.OpenGathering, _hud.CloseGathering),
            ("vehicles", _hud.OpenVehicles, _hud.CloseVehicles),
            ("growth", _hud.OpenGrowth, _hud.CloseGrowth),
            ("town", _hud.OpenTown, _hud.CloseTown),
            ("tours", _hud.OpenTours, _hud.CloseTours),
            ("contests", _hud.OpenContests, _hud.CloseContests),
            ("items", _hud.OpenItems, _hud.OpenActions),
            ("builds", _hud.OpenBuilds, _hud.OpenActions),
            ("story", _hud.OpenStories, _hud.CloseStory),
            ("mods", _hud.OpenMods, _hud.CloseMods),
        };

        foreach ((string name, Action open, Action close) in panels)
        {
            close();
            _hud.OpenActions();
            await SettleEmptyCheckFrames();
            open();
            await SettleEmptyCheckFrames();

            var states = new List<EmptyState>();
            CollectVisibleEmptyStates(_hud, states);
            bool panelOk = states.Count > 0;
            var details = new List<string>();
            for (int i = 0; i < states.Count; i++)
            {
                EmptyState state = states[i];
                bool stateOk = state.IsVisibleInTree()
                    && state.HasIcon
                    && state.MessageText.Length > 0
                    && state.ActionVisible
                    && state.ActionText.Length > 0
                    && state.ActionEnabled
                    && state.IconTexture is not null;
                TextureRect? icon = state.GetNodeOrNull<TextureRect>("Icon");
                stateOk &= icon is not null
                    && icon.Size.X >= 48f
                    && icon.Size.Y >= 48f;
                Control? action = state.GetNodeOrNull<Control>("Action");
                stateOk &= action is not null
                    && action.IsVisibleInTree()
                    && action.Size.X >= 88f
                    && action.Size.Y >= 88f;
                panelOk &= stateOk;
                details.Add("[" + state.MessageText + "→" + state.ActionText + "]");
            }

            bool actionPressed = states.Count > 0 && states[0].PressAction();
            panelOk &= actionPressed;
            report.AppendLine(
                "[" + name + "] states=" + states.Count
                + " icon+msg+btn=" + panelOk
                + " pressed=" + actionPressed
                + " " + string.Join(" ", details)
                + " ok=" + panelOk);
            ok &= panelOk;
            close();
            _hud.OpenActions();
            await SettleEmptyCheckFrames();
        }

        // 空采集内容：标题 0/0、全部采集按钮禁用、按下零副作用。
        _hud.OpenGathering();
        await SettleEmptyCheckFrames();
        Label gatherTitle = _hud.GetNode<Label>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherTitle");
        long gatherGoldBefore = GoldOf(sim);
        int gatherEmptyEvents = 0;
        void OnGatherEmpty(int nodeHandle, int cropHandle, int units, long gold) =>
            gatherEmptyEvents++;
        _simHost.Gathered += OnGatherEmpty;
        _hud.PressGatherAll();
        _simHost.Gathered -= OnGatherEmpty;
        long gatherGoldAfter = GoldOf(sim);
        bool gatherAllEmptyOk = _hud.GatherRowCount == 0
            && _hud.GatherReadyCount == 0
            && !_hud.GatherAllEnabled
            && _hud.GatherAllLabel == "全部采集"
            && gatherTitle.Text == "采集 · 可采 0/0"
            && gatherEmptyEvents == 0
            && gatherGoldAfter == gatherGoldBefore;
        report.AppendLine(
            "gatherAllEmpty: rows=" + _hud.GatherRowCount
            + " ready=" + _hud.GatherReadyCount
            + " label=[" + _hud.GatherAllLabel + "]"
            + " enabled=" + _hud.GatherAllEnabled
            + " title=[" + gatherTitle.Text + "]"
            + " events=" + gatherEmptyEvents
            + " gold=" + gatherGoldBefore + "->" + gatherGoldAfter
            + " ok=" + gatherAllEmptyOk);
        ok &= gatherAllEmptyOk;
        _hud.CloseGathering();
        _hud.OpenActions();
        await SettleEmptyCheckFrames();

        // 无工人 + 无作物引导：选中一块空地后信息面板必须给出明确文案。
        bool noWorkerOk = false;
        bool noCropOk = false;
        int plotValue = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (!sim.World.Has<Crop>(entity))
            {
                plotValue = entity.Value;
                break;
            }
        }

        if (plotValue != 0)
        {
            _hud.ShowPlot(_world.GetPlotInfo(plotValue));
            await SettleEmptyCheckFrames();
            OptionButton workerOption = _hud.GetNode<OptionButton>(
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotOptionRow/WorkerOption");
            string optionText = workerOption.ItemCount > 0 ? workerOption.GetItemText(0) : string.Empty;
            noWorkerOk = optionText.Contains("无工人", StringComparison.Ordinal)
                && workerOption.TooltipText.Contains("无工人", StringComparison.Ordinal)
                && _hud.InfoValueText.Contains("无作物", StringComparison.Ordinal);
            noCropOk = _hud.InfoValueText.Contains("无作物", StringComparison.Ordinal);
            report.AppendLine(
                "guidance: plot=" + plotValue
                + " worker_option=[" + optionText + "]"
                + " value=[" + _hud.InfoValueText + "]"
                + " noWorker=" + noWorkerOk + " noCrop=" + noCropOk
                + " ok=" + (noWorkerOk && noCropOk));
            _hud.ClearSelection();
        }
        else
        {
            report.AppendLine("guidance: no empty plot found ok=False");
        }

        ok &= noWorkerOk && noCropOk;
        report.AppendLine("result=" + (ok ? "PASS" : "FAIL"));
        GD.Print(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    private async Task SettleEmptyCheckFrames()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void CollectVisibleEmptyStates(Node node, List<EmptyState> found)
    {
        if (node is EmptyState state && state.IsVisibleInTree())
        {
            found.Add(state);
        }

        foreach (Node child in node.GetChildren())
        {
            CollectVisibleEmptyStates(child, found);
        }
    }
}
