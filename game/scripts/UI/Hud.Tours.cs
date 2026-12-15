using System;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的观光部分：系统菜单入口、面板开合、发现/执行意图转发与只读详情浮层。</summary>
public partial class Hud
{
    private TourPanel _tourPanel = null!;
    private Button _tourButton = null!;
    private Control _tourDetailOverlay = null!;
    private TourDetailPanel _tourDetailPanel = null!;
    private ColorRect _tourDetailBackdrop = null!;
    private bool _tourDetailOpen;

    [Signal]
    public delegate void ToursRequestedEventHandler();

    [Signal]
    public delegate void DiscoverToursRequestedEventHandler();

    [Signal]
    public delegate void ExecuteTourRequestedEventHandler(string tourId);

    public bool ToursPanelOpen => _tourPanel.Visible;

    public int TourRowCount => _tourPanel.RowCount;

    public bool TourDiscoverEnabled => _tourPanel.DiscoverEnabled;

    public string TourRowText(string tourId) => _tourPanel.TourRowText(tourId);

    public bool TourActionEnabled(string tourId) => _tourPanel.TourActionEnabled(tourId);

    public bool TourDetailEnabled(string tourId) => _tourPanel.TourDetailEnabled(tourId);

    public bool TourDetailOpen => _tourDetailOpen;

    public string TourDetailTitle => _tourDetailPanel.TitleText;

    public string TourDetailKind => _tourDetailPanel.KindText;

    public int TourDetailRowCount => _tourDetailPanel.RowCount;

    public string TourDetailRowText(int index) => _tourDetailPanel.RowTextAt(index);

    public void PressTourDiscover() => _tourPanel.PressDiscover();

    public void PressTourExecute(string tourId) => _tourPanel.PressTour(tourId);

    public void PressTourDetail(string tourId) => _tourPanel.PressTourDetail(tourId);

    public void BindTours(SimHost host) => _tourPanel.Bind(host);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyTourDetail()
    {
        _tourDetailOverlay = GetNode<Control>("TourDetailOverlay");
        _tourDetailBackdrop = GetNode<ColorRect>("TourDetailOverlay/TourDetailBackdrop");
        _tourDetailPanel = GetNode<TourDetailPanel>("TourDetailOverlay/TourDetailPanel");
        _tourDetailOverlay.Visible = false;
        _tourDetailOpen = false;
        _tourDetailPanel.Hide();
        _tourDetailPanel.ApplyStyles();
        _tourDetailPanel.CloseRequested += CloseTourDetail;
        _tourDetailBackdrop.GuiInput += OnTourDetailBackdropInput;
        _tourPanel.TourDetailRequested += OpenTourDetail;
    }

    public void OpenTours()
    {
        CloseTourDetail();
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
        CloseContests();
        CloseLog();
        SetMode(BottomMode.Action);
        _tourPanel.OpenPanel();
    }

    public void CloseTours()
    {
        CloseTourDetail();
        _tourPanel.ClosePanel();
    }

    public void RefreshTours() => _tourPanel.Refresh();

    /// <summary>
    /// 打开观光点详情：只在观光面板已开时可开；评分/发现/冷却全部读 Rules.Tours，
    /// 次数/最佳评分读 TourState；找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenTourDetail(string tourId)
    {
        if (!ToursPanelOpen || _host is null || string.IsNullOrEmpty(tourId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Tours.TryGet(tourId, out TourDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        ITourRules tours = simulation.Rules.Tours;
        bool discovered = tours.IsTourDiscovered(handle);
        bool onCooldown = tours.IsTourOnCooldown(handle);
        int currentScore = tours.TourScore(handle);
        TourState state = TourPanel.StateOf(simulation, handle);
        string characterName = string.Empty;
        if (!string.IsNullOrEmpty(definition.CharacterId)
            && content.Characters.TryGet(
                definition.CharacterId,
                out CharacterDef? character,
                out _)
            && character is not null)
        {
            characterName = character.Name ?? string.Empty;
        }

        string dropText = TourDetailText.DropText(
            definition.DropItems,
            itemId => content.Items.TryGet(itemId, out ItemDef? item, out _)
                && item is not null
                ? item.Name ?? itemId
                : itemId);
        TourDetailText.DetailRow[] rows = TourDetailText.Rows(
            definition,
            characterName,
            TourPanel.ConditionText(content, definition),
            discovered,
            onCooldown,
            currentScore,
            state.ExecNum,
            state.BestScore,
            dropText);

        bool first = !_tourDetailOpen;
        _tourDetailOpen = true;
        _tourDetailPanel.Show(definition, rows);
        _tourDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_tourDetailOverlay).ShowOverlay(
                _tourDetailOverlay,
                _tourDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；观光面板保持原样。</summary>
    public void CloseTourDetail()
    {
        if (!_tourDetailOpen && !_tourDetailOverlay.Visible)
        {
            return;
        }

        _tourDetailOpen = false;
        if (_tourDetailOverlay.Visible)
        {
            UiMotionHost.For(_tourDetailOverlay).HideOverlay(
                _tourDetailOverlay,
                _tourDetailPanel,
                () =>
                {
                    _tourDetailPanel.Hide();
                    _tourDetailOverlay.Visible = false;
                });
            return;
        }

        _tourDetailPanel.Hide();
        _tourDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressTourDetailClose() => _tourDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressTourDetailBackdrop() =>
        OnTourDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnTourDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseTourDetail();
        }
    }

    private void OnToursMenuPressed()
    {
        // 观光入口挂在系统面板里：先关模态层，再由 Main 打开观光面板。
        CloseSystemPanel();
        EmitSignal(SignalName.ToursRequested);
    }
}
