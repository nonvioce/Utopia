using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的委托部分：面板引用、开合与底部面板互斥。</summary>
public partial class Hud
{
    private RequestPanel _requestPanel = null!;
    private Button _requestButton = null!;

    public bool RequestPanelOpen => _requestPanel.Visible;

    /// <summary>逻辑开合状态（动画淡出期间 Visible 仍为 true，断言用这个）。</summary>
    public bool RequestPanelShown => _requestPanel.IsOpen;

    public int RequestRowCount => _requestPanel.RowCount;

    /// <summary>需求作物行总数（断言用）：等于所有委托需求条目之和。</summary>
    public int RequestCropRowCount => _requestPanel.CropRowCount;

    /// <summary>断言入口：某需求行「交 1」按钮是否可用。</summary>
    public bool RequestHandInEnabled(string requestId, string cropId) =>
        _requestPanel.HandInEnabled(requestId, cropId);

    /// <summary>断言入口：某需求行左侧进度文案。</summary>
    public string RequestHandInText(string requestId, string cropId) =>
        _requestPanel.HandInText(requestId, cropId);

    /// <summary>打开委托面板；与信息面板、商店、仓库面板互斥。</summary>
    public void OpenRequests()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        CloseLog();
        // 切回操作栏会顺带收起委托；随后再打开，保证同一时刻只有一个底部面板。
        SetMode(BottomMode.Action);
        _requestPanel.OpenPanel();
    }

    public void CloseRequests()
    {
        CloseRequestDetail();
        _requestPanel.ClosePanel();
    }

    public void RefreshRequests() => _requestPanel.Refresh();

    private void OnRequestMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.RequestsRequested);
    }
}
