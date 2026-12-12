using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Godot;

namespace Funfun.Game.App;

/// <summary>截图 demo 与 fontcheck 用的槽位布局辅助；不改游戏规则，只走 SaveService 落盘。</summary>
public partial class Main
{
    /// <summary>
    /// --demo=slots：写满三档手动槽位（不同 tick / 金币 / 游戏日期），
    /// 再打开系统面板；自动档不写，避免截图运行污染下一次启动的续档提示。
    /// </summary>
    private void RunSlotsDemo(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        if (_factory is null || _content is null)
        {
            GD.PushWarning("[Funfun] slots 演示缺少模拟层工厂");
            return;
        }

        string baseline = sim.Save();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SaveDemoSlot(0, sim);

        for (int i = 1; i < SaveService.SlotCount; i++)
        {
            SimulationLoadResult loaded = _factory.Load(_content, baseline, now);
            if (!loaded.IsSuccess || loaded.Simulation is null)
            {
                GD.PushWarning("[Funfun] slots 演示读基线失败：" + loaded.Message);
                return;
            }

            ISimulation copy = loaded.Simulation;
            copy.Step(30 * i);
            copy.Execute(new GrantGold(250L * i));
            SaveDemoSlot(i, copy);
        }

        _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
        RefreshSlotPanel();
    }

    private void SaveDemoSlot(int index, ISimulation simulation)
    {
        string slot = SaveService.SlotName(index);
        if (!_saveService.Save(simulation, out _, out string error, slot))
        {
            GD.PushWarning("[Funfun] slots 演示保存 " + slot + " 失败：" + error);
        }
    }

    /// <summary>fontcheck：三行槽位信息、9 个按钮与自动档行都必须落在系统面板矩形内。</summary>
    private bool MeasureSystemSlotLayout(
        Control systemPanel,
        Rect2 systemRect,
        out string detail)
    {
        bool inside = true;
        int controls = 0;
        for (int i = 0; i < SaveService.SlotCount; i++)
        {
            Control info = systemPanel.GetNode<Control>(
                "SystemVBox/SlotGrid/Slot" + (i + 1) + "Info");
            Control save = systemPanel.GetNode<Control>(
                "SystemVBox/SlotGrid/Slot" + (i + 1) + "Save");
            Control load = systemPanel.GetNode<Control>(
                "SystemVBox/SlotGrid/Slot" + (i + 1) + "Load");
            Control delete = systemPanel.GetNode<Control>(
                "SystemVBox/SlotGrid/Slot" + (i + 1) + "Delete");
            inside &= Inside(info, systemRect)
                && Inside(save, systemRect)
                && Inside(load, systemRect)
                && Inside(delete, systemRect);
            // 同一行内：信息标签在按钮左侧，三按钮从左到右不重叠。
            inside &= info.GetGlobalRect().End.X <= save.GetGlobalRect().Position.X + 0.5f
                && save.GetGlobalRect().End.X <= load.GetGlobalRect().Position.X + 0.5f
                && load.GetGlobalRect().End.X <= delete.GetGlobalRect().Position.X + 0.5f;
            controls += 4;
        }

        Control autoInfo = systemPanel.GetNode<Control>("SystemVBox/AutoRow/AutoInfo");
        Control autoLoad = systemPanel.GetNode<Control>("SystemVBox/AutoRow/AutoLoadButton");
        inside &= Inside(autoInfo, systemRect) && Inside(autoLoad, systemRect);
        controls += 2;
        detail = "slot_controls=" + controls;
        return inside;
    }

    /// <summary>fontcheck：续档提示面板与两个按钮都在竖屏内，关闭后不残留模态层。</summary>
    private async System.Threading.Tasks.Task<bool> MeasureResumePromptLayoutAsync()
    {
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        _hud.ShowResumePrompt("自动存档 · 保存时间 12-12 21:05\n金币 1200 · Y1 M1 W1 09:00");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panel = _hud.GetNode<Control>("ResumeOverlay/ResumePanel");
        Control info = _hud.GetNode<Control>("ResumeOverlay/ResumePanel/ResumeVBox/ResumeInfo");
        Control continueButton = _hud.GetNode<Control>(
            "ResumeOverlay/ResumePanel/ResumeVBox/ResumeButtons/ContinueButton");
        Control newGameButton = _hud.GetNode<Control>(
            "ResumeOverlay/ResumePanel/ResumeVBox/ResumeButtons/NewGameButton");
        Rect2 panelRect = panel.GetGlobalRect();
        bool inside = _hud.ResumePromptOpen
            && panelRect.Size.X > 0f
            && panelRect.Size.Y > 0f
            && panelRect.Position.X >= -0.5f
            && panelRect.Position.Y >= -0.5f
            && panelRect.End.X <= viewport.X + 0.5f
            && panelRect.End.Y <= viewport.Y + 0.5f
            && Inside(info, panelRect)
            && Inside(continueButton, panelRect)
            && Inside(newGameButton, panelRect);
        _hud.CloseResumePrompt();
        return inside;
    }

    private static bool Inside(Control control, Rect2 outer)
    {
        Rect2 rect = control.GetGlobalRect();
        return rect.Size.X > 0f
            && rect.Size.Y > 0f
            && rect.Position.X >= outer.Position.X - 0.5f
            && rect.Position.Y >= outer.Position.Y - 0.5f
            && rect.End.X <= outer.End.X + 0.5f
            && rect.End.Y <= outer.End.Y + 0.5f;
    }
}
