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

    /// <summary>归一后的委托名称搜索词。</summary>
    public string RequestSearch => _requestPanel.ActiveSearch;

    public string RequestSearchText => _requestPanel.SearchText;

    public bool RequestSearchEmpty => _requestPanel.SearchEmpty;

    public bool RequestSearchEmptyVisible => _requestPanel.SearchEmptyVisible;

    public string RequestSearchEmptyText => _requestPanel.SearchEmptyText;

    public string RequestSearchEmptyActionText => _requestPanel.SearchEmptyActionText;

    public LineEdit RequestSearchField => _requestPanel.SearchFieldNode;

    public Button RequestSearchClearButton => _requestPanel.SearchClearButtonNode;

    public int RequestVisibleRowCount => _requestPanel.VisibleRowCount;

    public bool RequestRowVisible(string requestId) => _requestPanel.RowVisible(requestId);

    public void SetRequestSearch(string text) => _requestPanel.SetSearch(text);

    public void ClearRequestSearch() => _requestPanel.ClearSearch();

    public void PressRequestSearchClear() => _requestPanel.PressSearchClear();

    /// <summary>当前委托状态筛选（"" / "pending" / "accepted"）。</summary>
    public string RequestStatusFilter => _requestPanel.Filter;

    public int RequestStatusFilterTabs => _requestPanel.FilterTabCount;

    public Button RequestStatusFilterButton(int index) => _requestPanel.FilterButtonNodeAt(index);

    public string RequestStatusFilterTextAt(int index) => _requestPanel.FilterButtonTextAt(index);

    public bool RequestStatusFilterPressedAt(int index) => _requestPanel.FilterButtonPressedAt(index);

    public bool RequestStatusFilterEmpty => _requestPanel.FilterEmpty;

    public bool RequestStatusFilterEmptyVisible => _requestPanel.FilterEmptyVisible;

    public string RequestStatusFilterEmptyText => _requestPanel.FilterEmptyText;

    public string RequestStatusFilterEmptyActionText => _requestPanel.FilterEmptyActionText;

    public Button RequestStatusFilterEmptyActionNode => _requestPanel.FilterEmptyActionNode;

    public int RequestSearchMatchCount => _requestPanel.SearchMatchCount;

    public void SetRequestStatusFilter(string key) => _requestPanel.SetFilter(key);

    public void ResetRequestStatusFilter() => _requestPanel.ResetFilterToAll();

    public void PressRequestStatusFilter(int index) => _requestPanel.PressFilter(index);

    public void PressRequestStatusFilterEmptyAction() => _requestPanel.PressFilterEmptyAction();

    public string RequestSort => _requestPanel.Sort;

    public string RequestSortLabel => _requestPanel.SortLabel;

    public Button RequestSortButtonNode => _requestPanel.SortButtonNode;

    public string RequestRowRequestIdAt(int index) => _requestPanel.RowRequestIdAt(index);

    public void SetRequestSort(string? sort) => _requestPanel.SetSort(sort);

    public void CycleRequestSort() => _requestPanel.CycleSort();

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
