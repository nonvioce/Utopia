using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的技能商店部分：面板引用、开合与底部面板互斥。</summary>
public partial class Hud
{
    private SkillShopPanel _skillShopPanel = null!;
    private Button _skillShopButton = null!;

    public bool SkillShopOpen => _skillShopPanel.Visible;

    public int SkillShopRowCount => _skillShopPanel.RowCount;

    /// <summary>打开技能商店；与信息/商店/委托/仓库面板互斥。</summary>
    public void OpenSkillShop()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _biblePanel.ClosePanel();
        CloseLog();
        SetMode(BottomMode.Action);
        _skillShopPanel.OpenPanel();
    }

    public void CloseSkillShop() => _skillShopPanel.ClosePanel();

    public void RefreshSkillShop() => _skillShopPanel.Refresh();

    private void OnSkillShopMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.SkillShopRequested);
    }
}
