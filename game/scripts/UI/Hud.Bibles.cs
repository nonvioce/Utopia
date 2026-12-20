using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的图鉴部分：面板引用、开合、底部面板互斥与只读条目详情浮层。</summary>
public partial class Hud
{
    private BiblePanel _biblePanel = null!;
    private Button _bibleButton = null!;
    private Control _bibleDetailOverlay = null!;
    private BibleDetailPanel _bibleDetailPanel = null!;
    private ColorRect _bibleDetailBackdrop = null!;
    private bool _bibleDetailOpen;

    public bool BibleOpen => _biblePanel.IsOpen;

    public int BibleRowCount => _biblePanel.RowCount;

    public string BibleKindText(int handle) => _biblePanel.KindTextAt(handle);

    public string BibleKindVariation(int handle) => _biblePanel.KindVariationAt(handle);

    public string BibleFilter => _biblePanel.Filter;

    public int BibleFilterTabs => _biblePanel.FilterTabCount;

    public Control BibleFilterRow => _biblePanel.FilterRowNode;

    public int BibleVisibleRowCount => _biblePanel.VisibleRowCount;

    public string BibleVisibleHandlesText => _biblePanel.VisibleHandlesText;

    public bool BibleRowVisible(int handle) => _biblePanel.RowVisible(handle);

    public void SetBibleFilter(string kind) => _biblePanel.SetFilter(kind);

    public string BibleSort => _biblePanel.Sort;

    public string BibleSortLabel => _biblePanel.SortLabel;

    public string BibleHandlesText => _biblePanel.HandlesText;

    public Control BibleSortButton => _biblePanel.SortButtonNode;

    public void SetBibleSort(string sort) => _biblePanel.SetSort(sort);

    public void CycleBibleSort() => _biblePanel.CycleSort();

    public bool BibleOnlyUndiscovered => _biblePanel.OnlyUndiscovered;

    public bool BibleUndiscoveredButtonPressed => _biblePanel.UndiscoveredButtonPressed;

    public string BibleUndiscoveredButtonLabel => _biblePanel.UndiscoveredButtonLabel;

    public Control BibleUndiscoveredButton => _biblePanel.UndiscoveredButtonNode;

    public bool BibleFilterEmptyVisible => _biblePanel.FilterEmptyVisible;

    public string BibleFilterEmptyText => _biblePanel.FilterEmptyText;

    public string BibleSearch => _biblePanel.ActiveSearch;

    public string BibleSearchText => _biblePanel.SearchText;

    public bool BibleSearchEmptyVisible => _biblePanel.SearchEmptyVisible;

    public string BibleSearchEmptyText => _biblePanel.SearchEmptyText;

    public LineEdit BibleSearchField => _biblePanel.SearchFieldNode;

    public Button BibleSearchClearButton => _biblePanel.SearchClearButtonNode;

    public void SetBibleSearch(string text) => _biblePanel.SetSearch(text);

    public void ClearBibleSearch() => _biblePanel.ClearSearch();

    public void PressBibleSearchClear() => _biblePanel.PressSearchClear();

    public void SetBibleOnlyUndiscovered(bool on) => _biblePanel.SetOnlyUndiscovered(on);

    public void ToggleBibleOnlyUndiscovered() => _biblePanel.ToggleOnlyUndiscovered();

    public void ResetBibleFilters() => _biblePanel.ResetFiltersToAll();

    public bool BibleDetailOpen => _bibleDetailOpen;

    public string BibleDetailTitle => _bibleDetailPanel.TitleText;

    public string BibleDetailKind => _bibleDetailPanel.KindText;

    public string BibleDetailCount => _bibleDetailPanel.CountText;

    public int BibleDetailRowCount => _bibleDetailPanel.BodyRowCount;

    public string BibleDetailRowText(int index) => _bibleDetailPanel.BodyTextAt(index);

    /// <summary>smoke 用：未发现条目的详情按钮禁用态。</summary>
    public bool BibleDetailButtonDisabled(int handle) => _biblePanel.DetailButtonDisabled(handle);

    /// <summary>_Ready 期间取图鉴与详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyBibles()
    {
        _biblePanel.Visible = false;
        _biblePanel.CloseRequested += CloseBible;
        _biblePanel.DetailRequested += OpenBibleDetail;
        _bibleDetailOverlay = GetNode<Control>("BibleDetailOverlay");
        _bibleDetailBackdrop = GetNode<ColorRect>("BibleDetailOverlay/BibleDetailBackdrop");
        _bibleDetailPanel = GetNode<BibleDetailPanel>("BibleDetailOverlay/BibleDetailPanel");
        _bibleDetailOverlay.Visible = false;
        _bibleDetailOpen = false;
        _bibleDetailPanel.Hide();
        _bibleDetailPanel.ApplyStyles();
        _bibleDetailPanel.CloseRequested += CloseBibleDetail;
        _bibleDetailBackdrop.GuiInput += OnBibleDetailBackdropInput;
    }

    /// <summary>打开图鉴；与信息/仓库/商店/委托/技能面板互斥。</summary>
    public void OpenBible()
    {
        CloseBibleDetail();
        CloseTownDetail();
        CloseTourDetail();
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseLog();
        // 切回操作栏会顺带收起底部浮层；随后再打开，保证同一时刻只有一个底部面板。
        SetMode(BottomMode.Action);
        _biblePanel.OpenPanel();
    }

    public void CloseBible()
    {
        CloseBibleDetail();
        _biblePanel.ClosePanel();
    }

    public void RefreshBible() => _biblePanel.Refresh();

    /// <summary>
    /// 打开已发现条目的详情：只读 Content.Bibles / Content.Crops / World 的 BibleEntry，
    /// 未发现或找不到内容时直接返回，不弹空浮层。
    /// </summary>
    public void OpenBibleDetail(int handle)
    {
        if (_host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Bibles.Contains(handle)
            || !simulation.World.TryFind<BibleEntry>(handle, out EntityId entity)
            || !simulation.World.Get<BibleEntry>(entity).Discovered)
        {
            return;
        }

        BibleDef definition = content.Bibles[handle];
        CropDef? crop = null;
        if (definition.Kind == "crop"
            && content.Crops.TryGet(definition.Target, out CropDef? found, out _))
        {
            crop = found;
        }

        bool first = !_bibleDetailOpen;
        _bibleDetailOpen = true;
        _bibleDetailPanel.Show(
            definition,
            crop,
            simulation.World.Get<BibleEntry>(entity).Count,
            simulation.Calendar.TicksPerDay,
            simulation.Calendar.TicksPerHour);
        _bibleDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_bibleDetailOverlay).ShowOverlay(
                _bibleDetailOverlay,
                _bibleDetailPanel);
        }
    }

    /// <summary>关闭条目详情浮层与遮罩；图鉴面板保持原样。</summary>
    public void CloseBibleDetail()
    {
        if (!_bibleDetailOpen && !_bibleDetailOverlay.Visible)
        {
            return;
        }

        _bibleDetailOpen = false;
        if (_bibleDetailOverlay.Visible)
        {
            UiMotionHost.For(_bibleDetailOverlay).HideOverlay(
                _bibleDetailOverlay,
                _bibleDetailPanel,
                () =>
                {
                    _bibleDetailPanel.Hide();
                    _bibleDetailOverlay.Visible = false;
                });
            return;
        }

        _bibleDetailPanel.Hide();
        _bibleDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressBibleDetailClose() => _bibleDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressBibleDetailBackdrop() =>
        OnBibleDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnBibleDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseBibleDetail();
        }
    }

    private void OnBibleMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.BibleRequested);
    }
}
