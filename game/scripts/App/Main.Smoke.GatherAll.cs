using System;
using System.Collections.Generic;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 86 项 smoke：采集面板「全部采集」一键批量。
    /// 期望值全部从现场 Content.GatheringNodes / Rules.Production / Rules.Inventory / GoldOf 计算，
    /// 不写死节点 id 与次数；只走 Hud 信号 → Main.OnGatherAllRequested → SimHost.Validate/TryGather。
    /// </summary>
    private bool RunGatherAllSmoke(ISimulation live, out string report)
    {
        const string PanelPath = "SafeMargin/VBox/InfoSlot/GatherPanel";
        const string HeaderPath = PanelPath + "/GatherVBox/HeaderRow";
        const string TitlePath = HeaderPath + "/GatherTitle";
        const string AllPath = HeaderPath + "/GatherAllButton";
        const string GoldPath = HeaderPath + "/GatherGoldLabel";
        const string ClosePath = HeaderPath + "/GatherCloseButton";

        IContent content = live.Content;
        int nodeCount = content.GatheringNodes.Count;

        int ExpectedReady()
        {
            int count = 0;
            for (int i = 0; i < nodeCount; i++)
            {
                if (live.Validate(new Gather(content.GatheringNodes[i].Id)).IsSuccess)
                {
                    count++;
                }
            }

            return count;
        }

        _hud.OpenGathering();
        SettleGatherPanelLayoutForSmoke();
        Control panel = _hud.GetNode<Control>(PanelPath);
        Control title = _hud.GetNode<Control>(TitlePath);
        Button allButton = _hud.GetNode<Button>(AllPath);
        Control goldLabel = _hud.GetNode<Control>(GoldPath);
        Control closeButton = _hud.GetNode<Control>(ClosePath);
        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 allRect = allButton.GetGlobalRect();
        Rect2 titleRect = title.GetGlobalRect();
        Rect2 goldRect = goldLabel.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        bool hitOk = allButton is TouchTarget
            && allRect.Size.X >= 88f
            && allRect.Size.Y > 0f
            && Mathf.Max(allRect.Size.X, TouchTarget.MinHitSize.X) >= 88f
            && Mathf.Max(allRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
            && ((TouchTarget)allButton)._HasPoint(
                new Vector2(allRect.Size.X * 0.5f, allRect.Size.Y * 0.5f - 43f));
        bool insideOk = allRect.Position.X >= panelRect.Position.X - 0.5f
            && allRect.Position.Y >= panelRect.Position.Y - 0.5f
            && allRect.End.X <= panelRect.End.X + 0.5f
            && allRect.End.Y <= panelRect.End.Y + 0.5f;
        bool apartOk = !allRect.Intersects(titleRect)
            && !allRect.Intersects(goldRect)
            && !allRect.Intersects(closeRect);
        bool buttonOk = hitOk && insideOk && apartOk && _hud.GatherAllLabel == "全部采集";

        int expectedReady = ExpectedReady();
        if (expectedReady == 0)
        {
            // 起点无可采点时先推进再生，保证批量分支有真实目标。
            long maxRegrowBoost = 0;
            for (int i = 0; i < nodeCount; i++)
            {
                if (content.GatheringNodes.TryGet(
                        content.GatheringNodes[i].Id,
                        out _,
                        out int boostHandle))
                {
                    long ticks = live.Rules.Production.NodeTicksUntilRegrow(boostHandle);
                    if (ticks > maxRegrowBoost)
                    {
                        maxRegrowBoost = ticks;
                    }
                }
            }

            _simHost.StepTicks((int)maxRegrowBoost + 1);
            _hud.RefreshGathering();
            expectedReady = ExpectedReady();
        }

        string labelOkText = _hud.GatherAllLabel;
        bool labelOk = labelOkText == "全部采集";
        bool readyOk = expectedReady > 0 && _hud.GatherReadyCount == expectedReady;
        bool enabledOk = _hud.GatherAllEnabled == (expectedReady > 0);

        int rowCountBefore = _hud.GatherRowCount;
        long goldBefore = GoldOf(live);
        int unitsPerGather = content.Tuning.Gather.UnitsPerGather;
        int predictedTotal = 0;
        long expectedGold = 0;
        var nodeIds = new List<string>();
        var handles = new List<int>();
        var nodeExpectedUnits = new Dictionary<int, int>();
        var nodeExpectedGold = new Dictionary<int, long>();
        var nodeCropHandle = new Dictionary<int, int>();
        var cropBefore = new Dictionary<int, int>();
        var cropExpectedDelta = new Dictionary<int, int>();
        for (int i = 0; i < nodeCount; i++)
        {
            GatheringNodeDef definition = content.GatheringNodes[i];
            content.GatheringNodes.TryGet(definition.Id, out _, out int handle);
            nodeIds.Add(definition.Id);
            handles.Add(handle);
            bool ready = live.Validate(new Gather(definition.Id)).IsSuccess;
            int remaining = ready ? live.Rules.Production.NodeRemaining(handle) : 0;
            if (ready)
            {
                predictedTotal += remaining;
            }

            expectedGold += (long)remaining * definition.GatherGold;
            nodeExpectedGold[handle] = definition.GatherGold;
            int cropHandle = -1;
            int expectedUnits = 0;
            if (!string.IsNullOrEmpty(definition.Crop)
                && content.Crops.TryGetHandle(definition.Crop, out cropHandle))
            {
                expectedUnits = unitsPerGather;
                if (ready)
                {
                    if (!cropBefore.ContainsKey(cropHandle))
                    {
                        cropBefore[cropHandle] = live.Rules.Inventory.CountUnits(cropHandle);
                        cropExpectedDelta[cropHandle] = 0;
                    }

                    cropExpectedDelta[cropHandle] += remaining * unitsPerGather;
                }
            }

            nodeExpectedUnits[handle] = expectedUnits;
            nodeCropHandle[handle] = cropHandle;
        }

        int eventCount = 0;
        long eventGold = 0;
        bool eventShapeOk = true;
        void OnGathered(int nodeHandle, int cropHandle, int units, long gold)
        {
            eventCount++;
            eventGold += gold;
            eventShapeOk &= nodeExpectedUnits.TryGetValue(nodeHandle, out int expectedUnits)
                && units == expectedUnits
                && nodeCropHandle.TryGetValue(nodeHandle, out int expectedCrop)
                && cropHandle == expectedCrop
                && nodeExpectedGold.TryGetValue(nodeHandle, out long expectedGoldPerEvent)
                && gold == expectedGoldPerEvent;
        }

        long lastGoldSignal = long.MinValue;
        void OnGoldChanged(long gold) => lastGoldSignal = gold;

        _simHost.Gathered += OnGathered;
        _simHost.GoldChanged += OnGoldChanged;
        _hud.PressGatherAll();
        _simHost.GoldChanged -= OnGoldChanged;
        _simHost.Gathered -= OnGathered;

        bool allDisabled = true;
        for (int i = 0; i < nodeCount; i++)
        {
            allDisabled &= !live.Validate(new Gather(nodeIds[i])).IsSuccess;
        }

        string titleAfterBatch = ((Label)title).Text;
        bool batchOk = predictedTotal > 0
            && eventCount == predictedTotal
            && allDisabled
            && !_hud.GatherAllEnabled
            && _hud.GatherReadyCount == 0
            && _hud.GatherPanelOpen
            && _hud.GatherRowCount == rowCountBefore
            && titleAfterBatch == "采集 · 可采 0/" + rowCountBefore;

        bool yieldsOk = eventShapeOk;
        foreach (KeyValuePair<int, int> pair in cropBefore)
        {
            yieldsOk &= live.Rules.Inventory.CountUnits(pair.Key) - pair.Value
                == cropExpectedDelta[pair.Key];
        }

        long goldAfter = GoldOf(live);
        bool goldOk = goldAfter - goldBefore == expectedGold
            && eventGold == expectedGold
            && lastGoldSignal == goldAfter;

        long emptyGoldBefore = GoldOf(live);
        int emptyEventsBefore = eventCount;
        var cropEmptyBefore = new Dictionary<int, int>();
        foreach (int cropHandle in cropBefore.Keys)
        {
            cropEmptyBefore[cropHandle] = live.Rules.Inventory.CountUnits(cropHandle);
        }

        _simHost.Gathered += OnGathered;
        _hud.PressGatherAll();
        _simHost.Gathered -= OnGathered;
        bool emptyInventorySame = true;
        foreach (KeyValuePair<int, int> pair in cropEmptyBefore)
        {
            emptyInventorySame &= live.Rules.Inventory.CountUnits(pair.Key) == pair.Value;
        }

        bool emptyOk = eventCount == emptyEventsBefore
            && GoldOf(live) == emptyGoldBefore
            && emptyInventorySame
            && !_hud.GatherAllEnabled
            && _hud.GatherReadyCount == 0
            && _hud.GatherPanelOpen
            && ((Label)title).Text == "采集 · 可采 0/" + rowCountBefore;

        long maxRegrow = 0;
        for (int i = 0; i < nodeCount; i++)
        {
            long ticks = live.Rules.Production.NodeTicksUntilRegrow(handles[i]);
            if (ticks > maxRegrow)
            {
                maxRegrow = ticks;
            }
        }

        _simHost.StepTicks((int)maxRegrow + 1);
        _hud.RefreshGathering();
        int reopenedReady = ExpectedReady();
        bool reopenedStateOk = _hud.GatherAllEnabled == (reopenedReady > 0)
            && _hud.GatherReadyCount == reopenedReady
            && reopenedReady == expectedReady;
        _hud.CloseGathering();
        _hud.OpenGathering();
        bool reopenedUiOk = _hud.GatherPanelOpen
            && allButton.IsVisibleInTree()
            && allButton.Text == "全部采集"
            && _hud.GatherAllLabel == "全部采集"
            && _hud.GatherReadyCount == reopenedReady
            && _hud.GatherAllEnabled == (reopenedReady > 0)
            && ((Label)title).Text == "采集 · 可采 " + reopenedReady + "/" + nodeCount;
        _hud.CloseGathering();
        bool reopenedOk = reopenedStateOk && reopenedUiOk && !_hud.GatherPanelOpen;

        bool allOk = buttonOk
            && labelOk
            && enabledOk
            && readyOk
            && batchOk
            && yieldsOk
            && goldOk
            && emptyOk
            && reopenedOk;
        report = "gatherAll: button=" + buttonOk
            + " label=" + labelOk
            + " enabled=" + enabledOk
            + " ready=" + readyOk
            + " batch=" + batchOk
            + " yields=" + yieldsOk
            + " gold=" + goldOk
            + " empty=" + emptyOk
            + " reopened=" + reopenedOk
            + " ok=" + allOk + "\n";
        return allOk;
    }

    /// <summary>
    /// 无帧 smoke 环境下强制完成一次采集面板容器布局（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleGatherPanelLayoutForSmoke()
    {
        Control safe = _hud.GetNode<Control>("SafeMargin");
        Control vbox = _hud.GetNode<Control>("SafeMargin/VBox");
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control gatherVBox = panel.GetNode<Control>("GatherVBox");
        Control header = gatherVBox.GetNode<Control>("HeaderRow");
        Control rows = gatherVBox.GetNode<Control>("GatherScroll/GatherRows");
        safe.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        panel.Notification((int)Container.NotificationSortChildren);
        gatherVBox.Notification((int)Container.NotificationSortChildren);
        header.Notification((int)Container.NotificationSortChildren);
        rows.UpdateMinimumSize();
        gatherVBox.UpdateMinimumSize();
        panel.UpdateMinimumSize();
    }
}
