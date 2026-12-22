using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的成长部分：系统菜单入口、面板开合与执照/研究购买意图转发。</summary>
public partial class Hud
{
    private GrowthPanel _growthPanel = null!;
    private Button _growthButton = null!;

    [Signal]
    public delegate void GrowthRequestedEventHandler();

    [Signal]
    public delegate void BuyLicenseRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void BuyResearchRequestedEventHandler(string researchId);

    public bool GrowthPanelOpen => _growthPanel.Visible;

    public int LicenseRowCount => _growthPanel.LicenseRowCount;

    public int ResearchRowCount => _growthPanel.ResearchRowCount;

    public string LicenseRowText(string licenseId) => _growthPanel.LicenseRowText(licenseId);

    public string ResearchRowText(string researchId) => _growthPanel.ResearchRowText(researchId);

    public bool LicenseBuyEnabled(string licenseId) => _growthPanel.LicenseBuyEnabled(licenseId);

    public bool ResearchBuyEnabled(string researchId) => _growthPanel.ResearchBuyEnabled(researchId);

    public string GrowthFilter => _growthPanel.Filter;

    public int GrowthFilterTabs => _growthPanel.FilterTabCount;

    public Button GrowthFilterButton(int index) => _growthPanel.FilterButtonNodeAt(index);

    public string GrowthFilterTextAt(int index) => _growthPanel.FilterButtonTextAt(index);

    public bool GrowthFilterPressedAt(int index) => _growthPanel.FilterButtonPressedAt(index);

    public HBoxContainer GrowthFilterRowNode => _growthPanel.FilterRowNode;

    public bool GrowthFilterEmpty => _growthPanel.FilterEmpty;

    public bool GrowthFilterEmptyVisible => _growthPanel.FilterEmptyVisible;

    public string GrowthFilterEmptyText => _growthPanel.FilterEmptyText;

    public string GrowthFilterEmptyActionText => _growthPanel.FilterEmptyActionText;

    public Button GrowthFilterEmptyActionNode => _growthPanel.FilterEmptyActionNode;

    public string GrowthSearch => _growthPanel.Search;

    public string GrowthSearchText => _growthPanel.SearchText;

    public int GrowthSearchMatchCount => _growthPanel.SearchMatchCount;

    public bool GrowthSearchEmpty => _growthPanel.SearchEmpty;

    public bool GrowthSearchEmptyVisible => _growthPanel.SearchEmptyVisible;

    public string GrowthSearchEmptyText => _growthPanel.SearchEmptyText;

    public string GrowthSearchEmptyActionText => _growthPanel.SearchEmptyActionText;

    public Button GrowthSearchEmptyActionNode => _growthPanel.SearchEmptyActionNode;

    public LineEdit GrowthSearchField => _growthPanel.SearchFieldNode;

    public Button GrowthSearchClearButton => _growthPanel.SearchClearButtonNode;

    public HBoxContainer GrowthSearchRowNode => _growthPanel.SearchRowNode;

    public void SetGrowthSearch(string text) => _growthPanel.SetSearch(text);

    public void ClearGrowthSearch() => _growthPanel.ClearSearch();

    public void PressGrowthSearchClear() => _growthPanel.PressSearchClear();

    public int VisibleLicenseRowCount => _growthPanel.VisibleLicenseRowCount;

    public int VisibleResearchRowCount => _growthPanel.VisibleResearchRowCount;

    public int GrowthVisibleRowCount => _growthPanel.VisibleRowCount;

    public bool LicenseRowVisible(string licenseId) => _growthPanel.LicenseRowVisible(licenseId);

    public bool ResearchRowVisible(string researchId) =>
        _growthPanel.ResearchRowVisible(researchId);

    public bool LicenseTitleVisible => _growthPanel.LicenseTitleVisible;

    public bool ResearchTitleVisible => _growthPanel.ResearchTitleVisible;

    public void SetGrowthFilter(string key) => _growthPanel.SetFilter(key);

    public void ResetGrowthFilter() => _growthPanel.ResetFilterToAll();

    public void PressGrowthFilter(int index) => _growthPanel.PressFilter(index);

    public void PressGrowthFilterEmptyAction() => _growthPanel.PressFilterEmptyAction();

    public string GrowthSort => _growthPanel.Sort;

    public string GrowthSortLabel => _growthPanel.SortLabel;

    public Button GrowthSortButtonNode => _growthPanel.SortButtonNode;

    public string GrowthLicenseIdAt(int index) => _growthPanel.LicenseIdAt(index);

    public string GrowthResearchIdAt(int index) => _growthPanel.ResearchIdAt(index);

    public void SetGrowthSort(string? sort) => _growthPanel.SetSort(sort);

    public void CycleGrowthSort() => _growthPanel.CycleSort();

    public void PressLicenseBuy(string licenseId) => _growthPanel.PressLicenseBuy(licenseId);

    public void PressResearchBuy(string researchId) => _growthPanel.PressResearchBuy(researchId);

    public void BindGrowth(SimHost host) => _growthPanel.Bind(host);

    public void ScrollGrowthToResearch() => _growthPanel.ScrollToResearch();

    public void OpenGrowth()
    {
        CloseGrowthDetail();
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        SetMode(BottomMode.Action);
        _growthPanel.OpenPanel();
    }

    public void CloseGrowth()
    {
        CloseGrowthDetail();
        _growthPanel.ClosePanel();
    }

    public void RefreshGrowth() => _growthPanel.Refresh();

    private void OnGrowthMenuPressed()
    {
        // 成长入口挂在系统面板里：先关模态层，再由 Main 打开成长面板。
        CloseSystemPanel();
        EmitSignal(SignalName.GrowthRequested);
    }
}
