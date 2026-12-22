using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 工人面板：上半区按 <c>Content.Workers</c> 列出可雇模板与价格，下半区按当前 <see cref="Worker"/>
/// 实体列出在岗工人（模板名/状态/力量/装备）。所有按钮可用性走 SimHost 的 Validate 包装，
/// 点按钮只发信号，不直接执行命令、不改工人状态。
/// </summary>
public partial class WorkerPanel : PanelContainer
{

    private void BuildHireRows()
    {
        foreach (Node child in _hireBox.GetChildren())
        {
            if (child == _hireEmpty)
            {
                continue;
            }

            _hireBox.RemoveChild(child);
            child.QueueFree();
        }

        _hireRows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<WorkerDef> workers = _host.Simulation.Content.Workers;
        for (int handle = 0; handle < workers.Count; handle++)
        {
            WorkerDef definition = workers[handle];
            _hireBox.AddChild(MakeHireRow(definition));
        }

        _hireBox.MoveChild(_hireEmpty, _hireBox.GetChildCount() - 1);
        _hireEmpty.Visible = workers.Count == 0;
    }

    private HBoxContainer MakeHireRow(WorkerDef definition)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 40) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = MakeLabel(0, 20);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 40) };
        string workerId = definition.Id;
        detail.Pressed += () => PressDetail(workerId);
        var hire = new TouchTarget { Text = "雇", CustomMinimumSize = new Vector2(96, 40) };
        hire.Pressed += () => PressHire(workerId);

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(hire);
        _hireRows.Add(new HireRow
        {
            WorkerId = workerId,
            Info = info,
            Detail = detail,
            Hire = hire,
            NameText = definition.Name ?? string.Empty,
            Power = definition.Power,
        });
        return parent;
    }

    private void RebuildWorkerRows()
    {
        foreach (Node child in _workerBox.GetChildren())
        {
            if (child == _workerEmpty)
            {
                continue;
            }

            _workerBox.RemoveChild(child);
            child.QueueFree();
        }

        _workerRows.Clear();
        if (_host is null)
        {
            return;
        }

        for (int i = 0; i < _workerIds.Count; i++)
        {
            int workerId = _workerIds[i];
            if (!_host.Simulation.World.TryGet(new EntityId(workerId), out Worker _))
            {
                continue;
            }

            _workerBox.AddChild(MakeWorkerRow(workerId));
        }

        _workerBox.MoveChild(_workerEmpty, _workerBox.GetChildCount() - 1);
        _workerEmpty.Visible = _workerIds.Count == 0 && _hireRows.Count > 0;
    }

    private HBoxContainer MakeWorkerRow(int workerId)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 68) };
        parent.AddThemeConstantOverride("separation", 8);

        var portrait = new TouchTarget
        {
            CustomMinimumSize = new Vector2(64, 64),
            ExpandIcon = true,
        };
        if (_host is not null
            && _host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker)
            && _host.Simulation.Content.Workers.Contains(worker.WorkerHandle))
        {
            portrait.Icon = ResourceCatalog.Instance.WorkerPortrait(
                _host.Simulation.Content.Workers[worker.WorkerHandle]);
        }

        portrait.Pressed += () => PressPortrait(workerId);

        var info = MakeLabel(0, 20);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 56) };
        detail.Pressed += () => PressEntityDetail(workerId);

        var equip = new TouchOptionTarget { CustomMinimumSize = new Vector2(180, 56) };
        equip.AddItem("装备", 0);
        equip.SetItemDisabled(0, true);
        var equipmentIds = new List<string>();
        if (_host is not null)
        {
            IContentTable<EquipmentDef> equipment = _host.Simulation.Content.Equipment;
            for (int handle = 0; handle < equipment.Count; handle++)
            {
                EquipmentDef definition = equipment[handle];
                equip.AddItem(
                    definition.Name + " +" + (definition.WorkBonusBp / 100) + "%",
                    handle + 1);
                equipmentIds.Add(definition.Id);
            }
        }

        equip.ItemSelected += index =>
        {
            int selected = (int)index;
            if (_refreshing || selected <= 0 || selected > equipmentIds.Count)
            {
                return;
            }

            EmitSignal(SignalName.BuyEquipmentRequested, workerId, equipmentIds[selected - 1]);
        };

        var fire = new TouchTarget { Text = "解雇", CustomMinimumSize = new Vector2(96, 56) };
        fire.Pressed += () => PressFire(workerId);

        ApplyCompactLabel(info, 20);
        UiStyles.ApplyCompactButtonStyle(portrait);
        UiStyles.ApplyCompactButtonStyle(detail);
        UiStyles.ApplyCompactButtonStyle(equip);
        UiStyles.ApplyCompactButtonStyle(fire);

        parent.AddChild(portrait);
        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(equip);
        parent.AddChild(fire);

        var row = new WorkerRow
        {
            WorkerId = workerId,
            Info = info,
            Detail = detail,
            Equip = equip,
            Fire = fire,
        };
        row.EquipmentIds.AddRange(equipmentIds);
        _workerRows.Add(row);
        return parent;
    }

    private void UpdateWorkerRow(WorkerRow row, IContent content)
    {
        if (_host is null || !_host.Simulation.World.TryGet(new EntityId(row.WorkerId), out Worker worker))
        {
            row.NameText = string.Empty;
            row.Power = 0;
            return;
        }

        string name = content.Workers.Contains(worker.WorkerHandle)
            ? content.Workers[worker.WorkerHandle].Name
            : "工人";
        bool robot = content.Workers.Contains(worker.WorkerHandle)
            && content.Workers[worker.WorkerHandle].IsRobot;
        string equipment = worker.EquipmentHandle >= 0 && content.Equipment.Contains(worker.EquipmentHandle)
            ? content.Equipment[worker.EquipmentHandle].Name
                + " +" + (worker.WorkBonusBp / 100) + "%"
            : "无装备";

        row.Info.Text = name
            + (robot ? " · 机器人" : string.Empty)
            + " · " + ActivityText(worker.Activity)
            + " · 力量 " + worker.Power
            + " · " + equipment;
        row.NameText = name;
        row.Power = worker.Power;
        row.Fire.Disabled = !_host.CanFireWorker(row.WorkerId);

        int selectedIndex = worker.EquipmentHandle >= 0
            && content.Equipment.Contains(worker.EquipmentHandle)
            ? worker.EquipmentHandle + 1
            : 0;
        _refreshing = true;
        row.Equip.Selected = selectedIndex;
        for (int i = 0; i < row.EquipmentIds.Count; i++)
        {
            row.Equip.SetItemDisabled(i + 1, !_host.CanBuyEquipment(row.WorkerId, row.EquipmentIds[i]));
        }

        _refreshing = false;
    }

    private bool SameIds(List<int> ids)
    {
        if (ids.Count != _workerIds.Count)
        {
            return false;
        }

        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] != _workerIds[i])
            {
                return false;
            }
        }

        return true;
    }

    private HireRow? FindHireRow(string workerId)
    {
        for (int i = 0; i < _hireRows.Count; i++)
        {
            if (_hireRows[i].WorkerId == workerId)
            {
                return _hireRows[i];
            }
        }

        return null;
    }

    private WorkerRow? FindWorkerRow(int workerId)
    {
        for (int i = 0; i < _workerRows.Count; i++)
        {
            if (_workerRows[i].WorkerId == workerId)
            {
                return _workerRows[i];
            }
        }

        return null;
    }

    private string StatusText(int workerId)
    {
        if (_host is null || !_host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker))
        {
            return string.Empty;
        }

        return ActivityText(worker.Activity);
    }

    private static string ActivityText(WorkerActivity activity) => activity switch
    {
        WorkerActivity.Working => "作业中",
        WorkerActivity.Resting => "休息",
        WorkerActivity.Moving => "移动",
        _ => "空闲",
    };

    private static Label MakeLabel(float minWidth, int fontSize)
    {
        var label = new Label
        {
            CustomMinimumSize = new Vector2(minWidth, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyLabel(label, fontSize <= 22 ? UiStyles.LabelTier.Dense : UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(label);
        return label;
    }

    private static void ApplyCompactLabel(Label label, int fontSize)
    {
        UiStyles.ApplyLabel(label, fontSize <= 22 ? UiStyles.LabelTier.Dense : UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(label);
    }
}
