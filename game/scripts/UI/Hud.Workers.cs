using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的工人部分：系统菜单入口、面板开合与雇佣/解雇/装备/定位意图转发。</summary>
public partial class Hud
{
    private WorkerPanel _workerPanel = null!;
    private Button _workerButton = null!;

    [Signal]
    public delegate void WorkerRequestedEventHandler();

    [Signal]
    public delegate void HireWorkerRequestedEventHandler(string workerId);

    [Signal]
    public delegate void FireWorkerRequestedEventHandler(int workerId);

    [Signal]
    public delegate void BuyEquipmentRequestedEventHandler(int workerId, string equipmentId);

    [Signal]
    public delegate void WorkerLocateRequestedEventHandler(int workerId);

    public bool WorkerPanelOpen => _workerPanel.Visible;

    public int WorkerRowCount => _workerPanel.WorkerRowCount;

    public int WorkerHireRowCount => _workerPanel.HireRowCount;

    public bool WorkerHireEnabled(string workerId) => _workerPanel.HireEnabled(workerId);

    public bool WorkerFireEnabled(int workerId) => _workerPanel.FireEnabled(workerId);

    public string WorkerRowName(int workerId) => _workerPanel.RowName(workerId);

    public string WorkerRowStatus(int workerId) => _workerPanel.RowStatus(workerId);

    public string WorkerRowEquipment(int workerId) => _workerPanel.RowEquipment(workerId);

    public string WorkerSearch => _workerPanel.Search;

    public string WorkerSearchText => _workerPanel.SearchText;

    public int WorkerSearchMatchCount => _workerPanel.SearchMatchCount;

    public bool WorkerSearchEmpty => _workerPanel.SearchEmpty;

    public bool WorkerSearchEmptyVisible => _workerPanel.SearchEmptyVisible;

    public string WorkerSearchEmptyText => _workerPanel.SearchEmptyText;

    public string WorkerSearchEmptyActionText => _workerPanel.SearchEmptyActionText;

    public Button WorkerSearchEmptyActionNode => _workerPanel.SearchEmptyActionNode;

    public LineEdit WorkerSearchField => _workerPanel.SearchFieldNode;

    public Button WorkerSearchClearButton => _workerPanel.SearchClearButtonNode;

    public HBoxContainer WorkerSearchRowNode => _workerPanel.SearchRowNode;

    public string WorkerFilter => _workerPanel.Filter;

    public int WorkerFilterTabs => _workerPanel.FilterTabCount;

    public string WorkerFilterTextAt(int index) => _workerPanel.FilterButtonTextAt(index);

    public bool WorkerFilterPressedAt(int index) => _workerPanel.FilterButtonPressedAt(index);

    public Button WorkerFilterButtonAt(int index) => _workerPanel.FilterButtonNodeAt(index);

    public HBoxContainer WorkerFilterRowNode => _workerPanel.FilterRowNode;

    public string WorkerSort => _workerPanel.Sort;

    public string WorkerSortLabel => _workerPanel.SortLabel;

    public Button WorkerSortButtonNode => _workerPanel.SortButtonNode;

    public string WorkerHireIdAt(int index) => _workerPanel.HireIdAt(index);

    public int WorkerIdAt(int index) => _workerPanel.WorkerIdAt(index);

    public void SetWorkerSort(string? sort) => _workerPanel.SetSort(sort);

    public void CycleWorkerSort() => _workerPanel.CycleSort();

    public bool WorkerFilterEmpty => _workerPanel.FilterEmpty;

    public bool WorkerFilterEmptyVisible => _workerPanel.FilterEmptyVisible;

    public string WorkerFilterEmptyText => _workerPanel.FilterEmptyText;

    public string WorkerFilterEmptyActionText => _workerPanel.FilterEmptyActionText;

    public Button WorkerFilterEmptyActionNode => _workerPanel.FilterEmptyActionNode;

    public int VisibleWorkerHireRowCount => _workerPanel.VisibleHireRowCount;

    public int VisibleWorkerRowCount => _workerPanel.VisibleWorkerRowCount;

    public int WorkerVisibleRowCount => _workerPanel.VisibleRowCount;

    public bool WorkerHireRowVisible(string workerId) =>
        _workerPanel.HireRowVisible(workerId);

    public bool WorkerRowVisible(int workerId) => _workerPanel.WorkerRowVisible(workerId);

    public bool WorkerHireTitleVisible => _workerPanel.HireTitleVisible;

    public bool WorkerListTitleVisible => _workerPanel.WorkerListTitleVisible;

    public void SetWorkerSearch(string text) => _workerPanel.SetSearch(text);

    public void ClearWorkerSearch() => _workerPanel.ClearSearch();

    public void PressWorkerSearchClear() => _workerPanel.PressSearchClear();

    public void SetWorkerFilter(string? key) => _workerPanel.SetFilter(key);

    public void ResetWorkerFilter() => _workerPanel.ResetFilterToAll();

    public void PressWorkerFilter(int index) => _workerPanel.PressFilter(index);

    public void PressWorkerFilterEmptyAction() => _workerPanel.PressFilterEmptyAction();

    public void PressWorkerHire(string workerId) => _workerPanel.PressHire(workerId);

    public void PressWorkerFire(int workerId) => _workerPanel.PressFire(workerId);

    public void PressWorkerEquip(int workerId, string equipmentId) =>
        _workerPanel.PressEquip(workerId, equipmentId);

    public void PressWorkerPortrait(int workerId) => _workerPanel.PressPortrait(workerId);

    public void BindWorkers(SimHost host) => _workerPanel.Bind(host);

    public void OpenWorkers()
    {
        CloseWorkerDetail();
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        _workerPanel.OpenPanel();
    }

    public void CloseWorkers()
    {
        CloseWorkerDetail();
        _workerPanel.ClosePanel();
    }

    public void RefreshWorkers() => _workerPanel.Refresh();

    private void OnWorkerMenuPressed()
    {
        // 工人入口挂在系统面板里：先关模态层，再由 Main 打开工人面板。
        CloseSystemPanel();
        EmitSignal(SignalName.WorkerRequested);
    }
}
