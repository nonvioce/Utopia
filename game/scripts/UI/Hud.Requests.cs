using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的委托部分：面板引用、开合与底部面板互斥。</summary>
public partial class Hud
{
    private RequestPanel _requestPanel = null!;
    private Button _requestButton = null!;

    public bool RequestPanelOpen => _requestPanel.Visible;

    public int RequestRowCount => _requestPanel.RowCount;

    /// <summary>打开委托面板；与信息面板、商店、仓库面板互斥。</summary>
    public void OpenRequests()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        _biblePanel.ClosePanel();
        // 切回操作栏会顺带收起委托；随后再打开，保证同一时刻只有一个底部面板。
        SetMode(BottomMode.Action);
        _requestPanel.OpenPanel();
    }

    public void CloseRequests() => _requestPanel.ClosePanel();

    public void RefreshRequests() => _requestPanel.Refresh();

    private void OnRequestMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.RequestsRequested);
    }
}
