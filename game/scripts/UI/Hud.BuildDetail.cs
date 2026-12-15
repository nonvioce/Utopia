using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的建筑详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _buildDetailOverlay = null!;
    private BuildDetailPanel _buildDetailPanel = null!;
    private ColorRect _buildDetailBackdrop = null!;
    private bool _buildDetailOpen;

    public bool BuildDetailOpen => _buildDetailOpen;

    public string BuildDetailTitle => _buildDetailPanel.TitleText;

    public string BuildDetailKind => _buildDetailPanel.KindText;

    public int BuildDetailRowCount => _buildDetailPanel.RowCount;

    public string BuildDetailRowText(int index) => _buildDetailPanel.RowTextAt(index);

    public bool BuildDetailEnabled(string buildingId) =>
        _buildPanel.BuildDetailEnabled(buildingId);

    public void PressBuildDetail(string buildingId) =>
        _buildPanel.PressBuildDetail(buildingId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyBuildDetail()
    {
        _buildDetailOverlay = GetNode<Control>("BuildDetailOverlay");
        _buildDetailBackdrop = GetNode<ColorRect>(
            "BuildDetailOverlay/BuildDetailBackdrop");
        _buildDetailPanel = GetNode<BuildDetailPanel>(
            "BuildDetailOverlay/BuildDetailPanel");
        _buildDetailOverlay.Visible = false;
        _buildDetailOpen = false;
        _buildDetailPanel.Hide();
        _buildDetailPanel.ApplyStyles();
        _buildDetailPanel.CloseRequested += CloseBuildDetail;
        _buildDetailBackdrop.GuiInput += OnBuildDetailBackdropInput;
        _buildPanel.BuildDetailRequested += OpenBuildDetail;
    }

    /// <summary>
    /// 打开建筑详情：只在建造面板已开且未进入放置模式时可开；
    /// 定义取 Content.Buildings，内置物件名取 Content.ChipItems，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenBuildDetail(string buildingId)
    {
        if (!BuildPanelOpen || BuildModeActive || _host is null || string.IsNullOrEmpty(buildingId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Buildings.TryGet(buildingId, out BuildingDef? definition, out _)
            || definition is null)
        {
            return;
        }

        var chipItemNames = new List<string>();
        for (int i = 0; i < definition.ChipItems.Count; i++)
        {
            string id = definition.ChipItems[i];
            chipItemNames.Add(
                content.ChipItems.TryGet(id, out ChipItemDef? item, out _)
                && item is not null
                && !string.IsNullOrEmpty(item.Name)
                    ? item.Name
                    : id);
        }

        BuildDetailText.DetailRow[] rows = BuildDetailText.Rows(
            definition,
            simulation.Calendar.TicksPerHour,
            chipItemNames);

        bool first = !_buildDetailOpen;
        _buildDetailOpen = true;
        _buildDetailPanel.Show(
            definition.Name ?? string.Empty,
            BuildDetailText.KindText,
            rows);
        _buildDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_buildDetailOverlay).ShowOverlay(
                _buildDetailOverlay,
                _buildDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；建造面板保持原样。</summary>
    public void CloseBuildDetail()
    {
        if (!_buildDetailOpen && !_buildDetailOverlay.Visible)
        {
            return;
        }

        _buildDetailOpen = false;
        if (_buildDetailOverlay.Visible)
        {
            UiMotionHost.For(_buildDetailOverlay).HideOverlay(
                _buildDetailOverlay,
                _buildDetailPanel,
                () =>
                {
                    _buildDetailPanel.Hide();
                    _buildDetailOverlay.Visible = false;
                });
            return;
        }

        _buildDetailPanel.Hide();
        _buildDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressBuildDetailClose() => _buildDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressBuildDetailBackdrop() =>
        OnBuildDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnBuildDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseBuildDetail();
        }
    }
}
