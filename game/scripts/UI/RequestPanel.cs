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
    /// <summary>固定面板高度（设计像素）：与信息面板/商店一致，底部停靠、不挤压操作栏。</summary>
    public const float PanelHeight = 324f;

    [Signal]
    public delegate void AcceptRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverAllRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverOneRequestedEventHandler(string requestId, string cropId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void RequestDetailRequestedEventHandler(string requestId);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class CropRow
    {
        public string CropId = string.Empty;
        public int RequiredUnits;
        public Label Progress = null!;
        public Button HandIn = null!;
    }

    private sealed class Row
    {
        public string RequestId = string.Empty;
        public int RequestHandle;
        public Label Info = null!;
        public Label Status = null!;
        public Button Action = null!;
        public Button Detail = null!;
        public readonly List<CropRow> Crops = new();
    }

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Button _closeButton = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>需求行总数（每条委托的每种需求作物各一行）。</summary>
    public int CropRowCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                count += _rows[i].Crops.Count;
            }

            return count;
        }
    }

    /// <summary>断言入口：某需求行「交 1」按钮当前是否可用（只读控件状态，不重算规则）。</summary>
    public bool HandInEnabled(string requestId, string cropId)
    {
        return TryFindCropRow(requestId, cropId, out CropRow? crop) && !crop!.HandIn.Disabled;
    }

    /// <summary>断言入口：某需求行左侧进度文案（如「胡萝卜 3/6」）。</summary>
    public string HandInText(string requestId, string cropId)
    {
        return TryFindCropRow(requestId, cropId, out CropRow? crop) ? crop!.Progress.Text : string.Empty;
    }

    private Row? FindRow(string requestId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (string.Equals(row.RequestId, requestId, System.StringComparison.Ordinal))
            {
                return row;
            }
        }

        return null;
    }

    public bool RequestDetailEnabled(string requestId) => FindRow(requestId) is not null;

    public void PressRequestDetail(string requestId)
    {
        if (FindRow(requestId) is null)
        {
            return;
        }

        EmitSignal(SignalName.RequestDetailRequested, requestId);
    }

    private bool TryFindCropRow(string requestId, string cropId, out CropRow? crop)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!string.Equals(row.RequestId, requestId, System.StringComparison.Ordinal))
            {
                continue;
            }

            for (int j = 0; j < row.Crops.Count; j++)
            {
                if (string.Equals(row.Crops[j].CropId, cropId, System.StringComparison.Ordinal))
                {
                    crop = row.Crops[j];
                    return true;
                }
            }
        }

        crop = null;
        return false;
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("RequestVBox/HeaderRow/RequestTitle");
        _goldLabel = GetNode<Label>("RequestVBox/HeaderRow/RequestGoldLabel");
        _closeButton = GetNode<Button>("RequestVBox/HeaderRow/RequestCloseButton");
        _rowBox = GetNode<VBoxContainer>("RequestVBox/RequestScroll/RequestRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题、金币与关闭按钮。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyPanelChrome(_title, _goldLabel, _closeButton);
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>刷新需求进度、剩余月数与按钮；金币数值只显示，不参与规则判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Requests.Contains(row.RequestHandle))
            {
                continue;
            }

            RequestDef definition = content.Requests[row.RequestHandle];
            int progress = _host.Simulation.Rules.Economy.RequestProgressPercent(row.RequestHandle);
            int remainingMonths = _host.Simulation.Rules.Economy.RequestRemainingMonths(row.RequestHandle);
            bool completed = _host.Simulation.Rules.Economy.IsRequestCompleted(row.RequestHandle);
            row.Info.Text = BuildInfo(content, definition, row.RequestHandle);

            bool canAccept = _host.CanAcceptRequest(definition.Id);
            bool canDeliver = _host.CanDeliverRequestAll(definition.Id);
            string text;
            bool disabled;
            if (canAccept)
            {
                text = "接单";
                disabled = false;
            }
            else if (canDeliver)
            {
                text = "交付";
                disabled = false;
            }
            else if (completed)
            {
                text = "已完成";
                disabled = true;
            }
            else if (remainingMonths == 0)
            {
                text = "已过期";
                disabled = true;
            }
            else
            {
                text = "缺货";
                disabled = true;
            }

            row.Action.Text = text;
            row.Action.Disabled = disabled;
            row.Status.Text = canAccept
                ? "待接单"
                : completed
                    ? "进度 100%"
                    : remainingMonths > 0
                        ? "进度 " + progress + "% · 剩 " + remainingMonths + " 月"
                        : "进度 " + progress + "%";

            // 每条需求作物一行：进度数字与可用性都从 Rules/Validate 取，不在表现层判库存。
            for (int r = 0; r < row.Crops.Count; r++)
            {
                CropRow crop = row.Crops[r];
                int cropHandle = CropHandleOf(content, crop.CropId);
                int remaining = cropHandle >= 0
                    ? _host.Simulation.Rules.Economy.RequestRemaining(row.RequestHandle, cropHandle)
                    : crop.RequiredUnits;
                int delivered = Math.Clamp(crop.RequiredUnits - remaining, 0, crop.RequiredUnits);
                crop.Progress.Text = CropName(content, crop.CropId) + " " + delivered + "/" + crop.RequiredUnits;
                crop.HandIn.Disabled = !_host.CanDeliverRequest(row.RequestId, crop.CropId, 1);
            }
        }
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        Refresh();
        if (_shown)
        {
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }


}
