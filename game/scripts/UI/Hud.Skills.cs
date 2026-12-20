using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的技能商店部分：面板引用、开合、底部面板互斥与只读详情浮层。</summary>
public partial class Hud
{
    private SkillShopPanel _skillShopPanel = null!;
    private Button _skillShopButton = null!;
    private Control _skillDetailOverlay = null!;
    private SkillDetailPanel _skillDetailPanel = null!;
    private ColorRect _skillDetailBackdrop = null!;
    private bool _skillDetailOpen;

    public bool SkillShopOpen => _skillShopPanel.Visible;

    public int SkillShopRowCount => _skillShopPanel.RowCount;

    public string SkillShopRarityText(int slot) => _skillShopPanel.RowRarityText(slot);

    public string SkillShopRarityVariation(int slot) => _skillShopPanel.RowRarityVariation(slot);

    public string SkillShopMode => _skillShopPanel.Mode;

    public int SkillShopTabCount => _skillShopPanel.TabCount;

    public string SkillShopShelfTabLabel => _skillShopPanel.ShelfTabLabel;

    public string SkillShopOwnedTabLabel => _skillShopPanel.OwnedTabLabel;

    public bool SkillShopShelfTabPressed => _skillShopPanel.ShelfTabPressed;

    public bool SkillShopOwnedTabPressed => _skillShopPanel.OwnedTabPressed;

    public HBoxContainer SkillShopTabRow => _skillShopPanel.TabRow;

    public string SkillShopOwnedSort => _skillShopPanel.OwnedSort;

    public string SkillShopOwnedSortLabel => _skillShopPanel.OwnedSortLabel;

    public Control SkillShopOwnedSortButton => _skillShopPanel.OwnedSortButtonNode;

    public string SkillShopOwnedSearch => _skillShopPanel.OwnedSearch;

    public string SkillShopOwnedSearchText => _skillShopPanel.OwnedSearchText;

    public bool SkillShopOwnedSearchEmpty => _skillShopPanel.OwnedSearchEmpty;

    public Control SkillShopOwnedSearchRow => _skillShopPanel.OwnedSearchRowNode;

    public LineEdit SkillShopOwnedSearchField => _skillShopPanel.OwnedSearchFieldNode;

    public Button SkillShopOwnedSearchClearButton => _skillShopPanel.OwnedSearchClearButtonNode;

    public string SkillShopOwnedRarity => _skillShopPanel.OwnedRarity;

    public string SkillShopOwnedRarityOptionText => _skillShopPanel.OwnedRarityOptionText;

    public int SkillShopOwnedRarityOptionCount => _skillShopPanel.OwnedRarityOptionCount;

    public string SkillShopOwnedRarityOptionTextAt(int index) =>
        _skillShopPanel.OwnedRarityOptionTextAt(index);

    public Control SkillShopOwnedRarityOption => _skillShopPanel.OwnedRarityOptionNode;

    public bool SkillShopOwnedRarityEmpty => _skillShopPanel.OwnedRarityEmpty;

    public int SkillShopOwnedRowCount => _skillShopPanel.OwnedRowCount;

    public string SkillShopOwnedHandlesText => _skillShopPanel.OwnedHandlesText;

    public string SkillShopOwnedRowName(int index) => _skillShopPanel.OwnedRowName(index);

    public string SkillShopOwnedRarityVariation(int index) =>
        _skillShopPanel.OwnedRowRarityVariation(index);

    public bool SkillShopOwnedRowDetailDisabled(int index) =>
        _skillShopPanel.OwnedRowDetailDisabled(index);

    public bool SkillShopOwnedEmptyVisible => _skillShopPanel.OwnedEmptyVisible;

    public string SkillShopOwnedEmptyText => _skillShopPanel.OwnedEmptyText;

    public string SkillShopOwnedEmptyActionText => _skillShopPanel.OwnedEmptyActionText;

    public void SetSkillShopMode(string mode) => _skillShopPanel.SetMode(mode);

    public void SetSkillShopOwnedSort(string sort) => _skillShopPanel.SetOwnedSort(sort);

    public void CycleSkillShopOwnedSort() => _skillShopPanel.CycleOwnedSort();

    public void SetSkillShopOwnedSearch(string text) => _skillShopPanel.SetOwnedSearch(text);

    public void ClearSkillShopOwnedSearch() => _skillShopPanel.ClearOwnedSearch();

    public void PressSkillShopOwnedSearchClear() => _skillShopPanel.PressOwnedSearchClear();

    public void SetSkillShopOwnedRarity(string rarity) => _skillShopPanel.SetOwnedRarity(rarity);

    public void ResetSkillShopOwnedRarity() => _skillShopPanel.ResetOwnedRarity();

    public void SelectSkillShopOwnedRarityOption(int index) =>
        _skillShopPanel.SelectOwnedRarityOption(index);

    public bool PressSkillShopOwnedEmptyAction() => _skillShopPanel.PressOwnedEmptyAction();

    public bool PressSkillShopOwnedDetail(int index) => _skillShopPanel.PressOwnedDetail(index);

    public bool SkillDetailOpen => _skillDetailOpen;

    public string SkillDetailTitle => _skillDetailPanel.TitleText;

    public string SkillDetailRarity => _skillDetailPanel.RarityText;

    public string SkillDetailPrice => _skillDetailPanel.PriceText;

    public int SkillDetailEffectRows => _skillDetailPanel.EffectRowCount;

    public string SkillDetailEffectText(int index) => _skillDetailPanel.EffectTextAt(index);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadySkills()
    {
        _skillDetailOverlay = GetNode<Control>("SkillDetailOverlay");
        _skillDetailBackdrop = GetNode<ColorRect>("SkillDetailOverlay/SkillDetailBackdrop");
        _skillDetailPanel = GetNode<SkillDetailPanel>("SkillDetailOverlay/SkillDetailPanel");
        _skillDetailOverlay.Visible = false;
        _skillDetailOpen = false;
        _skillDetailPanel.Hide();
        _skillDetailPanel.ApplyStyles();
        _skillDetailPanel.CloseRequested += CloseSkillDetail;
        _skillDetailBackdrop.GuiInput += OnSkillDetailBackdropInput;
        _skillShopPanel.DetailRequested += OnSkillDetailRequested;
    }

    /// <summary>
    /// 从 Content.Skills 按 id 取定义，售价优先用货架锁定价（Rules.Skills），
    /// 不在货架时退回 SkillDef.Price；找不到内容直接返回，不崩。
    /// </summary>
    public void OpenSkillDetail(string skillId)
    {
        if (_host is null || string.IsNullOrEmpty(skillId))
        {
            return;
        }

        IContent content = _host.Simulation.Content;
        if (!content.Skills.TryGet(skillId, out SkillDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        ISkillRules rules = _host.Simulation.Rules.Skills;
        long price = definition.Price;
        for (int slot = 0; slot < rules.ShopSlotCount; slot++)
        {
            if (rules.ShopSkillAt(slot) == handle)
            {
                price = rules.ShopPriceAt(slot);
                break;
            }
        }

        bool first = !_skillDetailOpen;
        _skillDetailOpen = true;
        _skillDetailPanel.Show(
            definition.Name,
            definition.Rarity,
            price,
            definition.Description,
            definition.Effects);
        _skillDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_skillDetailOverlay).ShowOverlay(
                _skillDetailOverlay,
                _skillDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；关技能商店时也走这里。</summary>
    public void CloseSkillDetail()
    {
        if (!_skillDetailOpen && !_skillDetailOverlay.Visible)
        {
            return;
        }

        _skillDetailOpen = false;
        if (_skillDetailOverlay.Visible)
        {
            UiMotionHost.For(_skillDetailOverlay).HideOverlay(
                _skillDetailOverlay,
                _skillDetailPanel,
                () =>
                {
                    _skillDetailPanel.Hide();
                    _skillDetailOverlay.Visible = false;
                });
            return;
        }

        _skillDetailPanel.Hide();
        _skillDetailOverlay.Visible = false;
    }

    private void OnSkillDetailRequested(string skillId) => OpenSkillDetail(skillId);

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnSkillDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseSkillDetail();
        }
    }

    /// <summary>打开技能商店；与信息/商店/委托/仓库面板互斥。</summary>
    public void OpenSkillShop()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        CloseBible();
        CloseLog();
        SetMode(BottomMode.Action);
        _skillShopPanel.OpenPanel();
    }

    public void CloseSkillShop()
    {
        CloseSkillDetail();
        _skillShopPanel.ClosePanel();
    }

    public void RefreshSkillShop() => _skillShopPanel.Refresh();

    private void OnSkillShopMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.SkillShopRequested);
    }
}
