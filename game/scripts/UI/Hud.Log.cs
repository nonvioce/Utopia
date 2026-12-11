using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的事件日志部分：面板引用、开合与底部面板互斥。</summary>
public partial class Hud
{
    private EventLogPanel _logPanel = null!;
    private Button _logButton = null!;

    [Signal]
    public delegate void LogRequestedEventHandler();

    /// <summary>逻辑开合状态（淡出动画期间 Visible 仍为 true，断言用这个）。</summary>
    public bool LogOpen => _logPanel.IsOpen;

    public int LogRowCount => _logPanel.RowCount;

    public string LogTopText => _logPanel.TopText;

    /// <summary>打开日志；与信息/仓库/商店/委托/技能/图鉴面板互斥。</summary>
    public void OpenLog()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        _biblePanel.ClosePanel();
        SetMode(BottomMode.Action);
        _logPanel.OpenPanel();
    }

    public void CloseLog() => _logPanel.ClosePanel();

    public void RefreshLog() => _logPanel.Refresh();

    private void OnLogMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.LogRequested);
    }
}
