using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 委托面板：名称、需求、期限与奖励全部来自 Content.Requests；
/// 进度与剩余月数只调 Rules.Economy，按钮可用性只走 SimHost 的 Validate 包装。
/// </summary>
public partial class RequestPanel : PanelContainer
{

    private string BuildInfo(IContent content, RequestDef definition, int requestHandle)
    {
        var info = new StringBuilder();
        info.Append(definition.Name).Append(" · ");
        for (int i = 0; i < definition.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = definition.Requirements[i];
            int remaining = _host!.Simulation.Rules.Economy.RequestRemaining(requestHandle, CropHandleOf(content, requirement.Crop));
            int delivered = requirement.Units - remaining;
            info.Append(CropName(content, requirement.Crop))
                .Append(' ')
                .Append(delivered)
                .Append('/')
                .Append(requirement.Units);
            if (i + 1 < definition.Requirements.Count)
            {
                info.Append(" · ");
            }
        }

        info.Append(" · ").Append(definition.Months).Append(" 月 · ")
            .Append(definition.RewardGold).Append(" 金");
        return info.ToString();
    }

    private static int CropHandleOf(IContent content, string cropId) =>
        content.Crops.TryGetHandle(cropId, out int handle) ? handle : -1;

    private static string CropName(IContent content, string cropId) =>
        content.Crops.TryGet(cropId, out CropDef? crop, out _) && crop is not null
            ? crop.Name
            : cropId;

    private void BuildRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<RequestDef> requests = _host.Simulation.Content.Requests;
        for (int i = 0; i < requests.Count; i++)
        {
            _rowBox.AddChild(MakeRow(requests[i], i));
        }

        if (requests.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "log",
                "还没有可接的委托",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private VBoxContainer MakeRow(RequestDef definition, int handle)
    {
        // 外层改纵向：header（名称/状态/操作）在上，每个需求作物各占一行在下。
        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 88),
        };
        box.AddThemeConstantOverride("separation", 8);

        var row = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 88),
        };
        row.AddThemeConstantOverride("separation", 8);
        box.AddChild(row);

        var info = new Label
        {
            Text = definition.Name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyCaptionLabel(info);
        UiStyles.ApplyEllipsis(info);
        row.AddChild(info);

        var status = new Label
        {
            Text = "待接单",
            CustomMinimumSize = new Vector2(230, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyCaptionLabel(status);
        UiStyles.ApplyEllipsis(status);
        row.AddChild(status);

        var action = new TouchTarget
        {
            Text = "接单",
            CustomMinimumSize = new Vector2(150, 72),
        };
        UiStyles.ApplyDenseButtonStyle(action);
        string requestId = definition.Id;
        action.Pressed += () => OnActionPressed(requestId);
        row.AddChild(action);

        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(96, 48),
        };
        UiStyles.ApplyCompactButtonStyle(detail);
        detail.Pressed += () => EmitSignal(SignalName.RequestDetailRequested, requestId);
        row.AddChild(detail);

        var entry = new Row
        {
            Box = box,
            RequestId = definition.Id,
            RequestHandle = handle,
            Name = definition.Name ?? string.Empty,
            Reward = definition.RewardGold,
            Info = info,
            Status = status,
            Action = action,
            Detail = detail,
        };

        for (int i = 0; i < definition.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = definition.Requirements[i];
            var cropLine = new HBoxContainer
            {
                CustomMinimumSize = new Vector2(0, 56),
            };
            cropLine.AddThemeConstantOverride("separation", 8);

            var progress = new Label
            {
                Text = requirement.Crop,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                ClipText = true,
            };
            UiStyles.ApplyDenseLabel(progress);
            UiStyles.ApplyEllipsis(progress);
            cropLine.AddChild(progress);

            var handIn = new TouchTarget
            {
                Text = "交 1",
                CustomMinimumSize = new Vector2(110, 56),
            };
            UiStyles.ApplyCompactButtonStyle(handIn);
            string cropRequestId = definition.Id;
            string cropId = requirement.Crop;
            handIn.Pressed += () => EmitSignal(SignalName.DeliverOneRequested, cropRequestId, cropId);
            cropLine.AddChild(handIn);

            box.AddChild(cropLine);
            entry.Crops.Add(new CropRow
            {
                CropId = cropId,
                RequiredUnits = requirement.Units,
                Progress = progress,
                HandIn = handIn,
            });
        }

        _rows.Add(entry);
        return box;
    }

    /// <summary>按钮意图只按 Validate 结果选择命令；两个都不可用时什么也不做。</summary>
    private void OnActionPressed(string requestId)
    {
        if (_host is null)
        {
            return;
        }

        if (_host.CanAcceptRequest(requestId))
        {
            EmitSignal(SignalName.AcceptRequested, requestId);
        }
        else if (_host.CanDeliverRequestAll(requestId))
        {
            EmitSignal(SignalName.DeliverAllRequested, requestId);
        }
    }
}
