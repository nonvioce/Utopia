using System.Collections.Generic;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 世界信息条：地块 / 建筑 / 动物三种互斥模式。
/// 只读 World/Rules 并显示按钮可用性（Validate），实际命令由 Hud 转发给 Main。
/// </summary>
public partial class InfoPanel : PanelContainer
{

    private int PlanIndexOf(string cropId)
    {
        if (string.IsNullOrEmpty(cropId))
        {
            return 0;
        }

        int i = _planCropIds.IndexOf(cropId);
        return i < 0 ? -1 : i + 1;
    }

    /// <summary>
    /// 地块状态色标签：只读 PlotInfo 的契约快照字段（Fallow/Mature/WaterNeeded），
    /// 不推算规则；生长预计时间仍由 State/Value 两行原文案承载。
    /// </summary>
    private void ApplyPlotStatusTag(PlotInfo info)
    {
        if (info.Fallowed && !info.HasCrop)
        {
            ShowStatusTag("撂荒", UiStyles.TagTone.Muted);
            return;
        }

        if (info.HasCrop && info.Mature)
        {
            ShowStatusTag("可收获", UiStyles.TagTone.Gold);
            return;
        }

        if (info.HasCrop && info.WaterNeeded)
        {
            ShowStatusTag("缺水", UiStyles.TagTone.Warning);
            return;
        }

        HideStatusTag();
    }

    private void ShowStatusTag(string text, UiStyles.TagTone tone)
    {
        _statusTag.Text = text;
        UiStyles.ApplyTag(_statusTag, tone);
        _statusTag.Visible = true;
    }

    private void HideStatusTag()
    {
        _statusTag.Text = string.Empty;
        _statusTag.Visible = false;
    }

    /// <summary>
    /// 刷新地块操作区：复耕/撂荒按钮、计划下拉、指定工人下拉。
    /// 可用性全部来自 SimHost 的 Validate 包装；刷新期间屏蔽 ItemSelected，避免回填选中项时误发命令。
    /// </summary>
    private void RefreshPlotOps(PlotInfo info)
    {
        _refreshing = true;
        _tillButton.Disabled = _host is null || !_host.CanTillPlot(info.PlotValue);
        _fallowButton.Disabled = _host is null || !_host.CanFallowPlot(info.PlotValue);

        _planOption.Clear();
        _planCropIds.Clear();
        _planOption.AddItem("计划：不启用", 0);
        _planOption.SetItemDisabled(
            0,
            _host is null || !_host.CanSetPlotPlan(info.PlotValue, string.Empty, false));
        int selectedPlan = 0;
        if (_host is not null)
        {
            IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
            for (int handle = 0; handle < crops.Count; handle++)
            {
                CropDef definition = crops[handle];
                if (!definition.Plantable)
                {
                    continue;
                }

                int index = _planOption.ItemCount;
                _planOption.AddItem("计划：" + definition.Name, index);
                _planOption.SetItemDisabled(
                    index,
                    !_host.CanSetPlotPlan(info.PlotValue, definition.Id, true));
                _planCropIds.Add(definition.Id);
                if (info.PlanEnabled && info.PlanCropId == definition.Id)
                {
                    selectedPlan = index;
                }
            }

            // 契约允许把计划设成任意已知作物；非可种作物也要能显示出来，否则回填会丢状态。
            if (info.PlanEnabled
                && info.PlanCropId.Length > 0
                && _planCropIds.IndexOf(info.PlanCropId) < 0
                && crops.TryGet(info.PlanCropId, out CropDef? planned, out _)
                && planned is not null)
            {
                int index = _planOption.ItemCount;
                _planOption.AddItem("计划：" + planned.Name, index);
                _planOption.SetItemDisabled(index, true);
                _planCropIds.Add(info.PlanCropId);
                selectedPlan = index;
            }
        }

        _planOption.Disabled = _planCropIds.Count == 0;
        _planOption.Selected = selectedPlan;

        var workerIds = new List<int>();
        if (_host is not null)
        {
            foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Worker>())
            {
                workerIds.Add(entity.Value);
            }
        }

        workerIds.Sort();
        _workerOption.Clear();
        _workerIds.Clear();
        _workerOption.AddItem(
            workerIds.Count == 0 ? "工人：无工人（去工人面板雇佣）" : "工人：不限定",
            0);
        _workerOption.TooltipText = workerIds.Count == 0
            ? "无工人：到系统菜单 → 工人里雇佣"
            : string.Empty;
        _workerOption.SetItemDisabled(
            0,
            _host is null || !_host.CanSetPreferredWorker(info.PlotValue, 0));
        int selectedWorker = 0;
        for (int i = 0; i < workerIds.Count; i++)
        {
            int id = workerIds[i];
            int index = _workerOption.ItemCount;
            _workerOption.AddItem("工人：" + WorkerName(id) + " #" + id, index);
            _workerOption.SetItemDisabled(
                index,
                _host is null || !_host.CanSetPreferredWorker(info.PlotValue, id));
            _workerIds.Add(id);
            if (info.PreferredWorkerId == id)
            {
                selectedWorker = index;
            }
        }

        if (info.PreferredWorkerId != 0 && !workerIds.Contains(info.PreferredWorkerId))
        {
            int index = _workerOption.ItemCount;
            _workerOption.AddItem("工人：已离职 #" + info.PreferredWorkerId, index);
            _workerOption.SetItemDisabled(index, true);
            _workerIds.Add(0);
            selectedWorker = index;
        }

        _workerOption.Disabled = _workerIds.Count == 0;
        _workerOption.Selected = selectedWorker;
        _refreshing = false;
    }

    private string WorkerName(int workerId)
    {
        if (_host is not null
            && _host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker)
            && _host.Simulation.Content.Workers.Contains(worker.WorkerHandle))
        {
            return _host.Simulation.Content.Workers[worker.WorkerHandle].Name;
        }

        return "工人";
    }

    private void OnPlanSelected(long index)
    {
        if (_refreshing)
        {
            return;
        }

        int selected = (int)index;
        if (selected < 0 || selected >= _planOption.ItemCount
            || _planOption.IsItemDisabled(selected))
        {
            return;
        }

        string cropId = selected == 0 ? string.Empty : _planCropIds[selected - 1];
        EmitSignal(SignalName.SetPlotPlanRequested, cropId, selected > 0);
    }

    private void OnWorkerSelected(long index)
    {
        if (_refreshing)
        {
            return;
        }

        int selected = (int)index;
        if (selected < 0 || selected >= _workerOption.ItemCount
            || _workerOption.IsItemDisabled(selected))
        {
            return;
        }

        int workerId = selected == 0 ? 0 : _workerIds[selected - 1];
        if (workerId != 0)
        {
            EmitSignal(SignalName.SetPreferredWorkerRequested, workerId);
        }
        else if (selected == 0)
        {
            EmitSignal(SignalName.SetPreferredWorkerRequested, 0);
        }
    }
}
