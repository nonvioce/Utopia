using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的图鉴部分：面板引用、开合与底部面板互斥。</summary>
public partial class Hud
{
    private BiblePanel _biblePanel = null!;
    private Button _bibleButton = null!;

    public bool BibleOpen => _biblePanel.Visible;

    public int BibleRowCount => _biblePanel.RowCount;

    /// <summary>打开图鉴；与信息/仓库/商店/委托/技能面板互斥。</summary>
    public void OpenBible()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseLog();
        // 切回操作栏会顺带收起底部浮层；随后再打开，保证同一时刻只有一个底部面板。
        SetMode(BottomMode.Action);
        _biblePanel.OpenPanel();
    }

    public void CloseBible() => _biblePanel.ClosePanel();

    public void RefreshBible() => _biblePanel.Refresh();

    private void OnBibleMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.BibleRequested);
    }
}
