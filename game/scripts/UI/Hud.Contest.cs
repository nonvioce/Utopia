using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的评鉴部分：系统菜单入口、面板开合与报名/提交意图转发。</summary>
public partial class Hud
{
    private ContestPanel _contestPanel = null!;
    private Button _contestButton = null!;

    [Signal]
    public delegate void ContestsRequestedEventHandler();

    [Signal]
    public delegate void EnterContestRequestedEventHandler(string contestId);

    [Signal]
    public delegate void SubmitContestRequestedEventHandler(string contestId);

    public bool ContestsPanelOpen => _contestPanel.Visible;

    public int ContestRowCount => _contestPanel.RowCount;

    public string ContestRowText(string contestId) => _contestPanel.ContestRowText(contestId);

    public bool ContestEnterEnabled(string contestId) =>
        _contestPanel.ContestEnterEnabled(contestId);

    public bool ContestSubmitEnabled(string contestId) =>
        _contestPanel.ContestSubmitEnabled(contestId);

    public string ContestSort => _contestPanel.Sort;

    public string ContestSortLabel => _contestPanel.SortLabel;

    public Button ContestSortButtonNode => _contestPanel.SortButtonNode;

    public string ContestRowIdAt(int index) => _contestPanel.ContestIdAt(index);

    public string ContestSearch => _contestPanel.Search;

    public string ContestSearchText => _contestPanel.SearchText;

    public int ContestSearchMatchCount => _contestPanel.SearchMatchCount;

    public int ContestVisibleRowCount => _contestPanel.VisibleRowCount;

    public bool ContestRowVisible(string contestId) => _contestPanel.RowVisible(contestId);

    public bool ContestSearchEmpty => _contestPanel.SearchEmpty;

    public bool ContestSearchEmptyVisible => _contestPanel.SearchEmptyVisible;

    public string ContestSearchEmptyText => _contestPanel.SearchEmptyText;

    public string ContestSearchEmptyActionText => _contestPanel.SearchEmptyActionText;

    public Button ContestSearchEmptyActionNode => _contestPanel.SearchEmptyActionNode;

    public LineEdit ContestSearchFieldNode => _contestPanel.SearchFieldNode;

    public Button ContestSearchClearButtonNode => _contestPanel.SearchClearButtonNode;

    public HBoxContainer ContestSearchRowNode => _contestPanel.SearchRowNode;

    public void SetContestSearch(string text) => _contestPanel.SetSearch(text);

    public void ClearContestSearch() => _contestPanel.ClearSearch();

    public void PressContestSearchClear() => _contestPanel.PressSearchClear();

    public void SetContestSort(string? sort) => _contestPanel.SetSort(sort);

    public void CycleContestSort() => _contestPanel.CycleSort();

    public void PressContestEnter(string contestId) => _contestPanel.PressContestEnter(contestId);

    public void PressContestSubmit(string contestId) => _contestPanel.PressContestSubmit(contestId);

    public void BindContests(SimHost host) => _contestPanel.Bind(host);

    public void OpenContests()
    {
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
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseLog();
        SetMode(BottomMode.Action);
        _contestPanel.OpenPanel();
    }

    public void CloseContests()
    {
        CloseContestDetail();
        _contestPanel.ClosePanel();
    }

    public void RefreshContests() => _contestPanel.Refresh();

    private void OnContestMenuPressed()
    {
        // 评鉴入口挂在系统面板里：先关模态层，再由 Main 打开评鉴面板。
        CloseSystemPanel();
        EmitSignal(SignalName.ContestsRequested);
    }
}
