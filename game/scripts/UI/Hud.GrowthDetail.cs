using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的成长详情部分：成长面板行内「详情」入口与只读浮层，不改模拟状态。</summary>
public partial class Hud
{
    private Control _growthDetailOverlay = null!;
    private GrowthDetailPanel _growthDetailPanel = null!;
    private ColorRect _growthDetailBackdrop = null!;
    private bool _growthDetailOpen;

    public bool GrowthDetailOpen => _growthDetailOpen;

    public string GrowthDetailTitle => _growthDetailPanel.TitleText;

    public string GrowthDetailKind => _growthDetailPanel.KindText;

    public int GrowthDetailRowCount => _growthDetailPanel.RowCount;

    public string GrowthDetailRowText(int index) => _growthDetailPanel.RowTextAt(index);

    public bool LicenseDetailEnabled(string licenseId) =>
        _growthPanel.LicenseDetailEnabled(licenseId);

    public bool ResearchDetailEnabled(string researchId) =>
        _growthPanel.ResearchDetailEnabled(researchId);

    public void PressLicenseDetail(string licenseId) =>
        _growthPanel.PressLicenseDetail(licenseId);

    public void PressResearchDetail(string researchId) =>
        _growthPanel.PressResearchDetail(researchId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyGrowthDetail()
    {
        _growthDetailOverlay = GetNode<Control>("GrowthDetailOverlay");
        _growthDetailBackdrop = GetNode<ColorRect>(
            "GrowthDetailOverlay/GrowthDetailBackdrop");
        _growthDetailPanel = GetNode<GrowthDetailPanel>(
            "GrowthDetailOverlay/GrowthDetailPanel");
        _growthDetailOverlay.Visible = false;
        _growthDetailOpen = false;
        _growthDetailPanel.Hide();
        _growthDetailPanel.ApplyStyles();
        _growthDetailPanel.CloseRequested += CloseGrowthDetail;
        _growthDetailBackdrop.GuiInput += OnGrowthDetailBackdropInput;
        _growthPanel.LicenseDetailRequested += OpenGrowthDetailLicense;
        _growthPanel.ResearchDetailRequested += OpenGrowthDetailResearch;
    }

    /// <summary>
    /// 打开执照详情：只在成长面板已开且内容表命中时打开；解锁态只读
    /// Rules.Unlocks，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenGrowthDetailLicense(string licenseId)
    {
        if (!GrowthPanelOpen || _host is null || string.IsNullOrEmpty(licenseId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Licenses.TryGet(licenseId, out LicenseDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        bool unlocked = simulation.Rules.Unlocks.IsLicenseUnlocked(handle);
        var targetNames = new List<string>(definition.Targets.Count);
        for (int i = 0; i < definition.Targets.Count; i++)
        {
            targetNames.Add(GrowthPanel.TargetName(
                content,
                definition.Kind,
                definition.Targets[i]));
        }

        GrowthDetailText.DetailRow[] rows = GrowthDetailText.LicenseRows(
            definition,
            targetNames,
            unlocked);
        bool first = !_growthDetailOpen;
        _growthDetailOpen = true;
        _growthDetailPanel.Show(
            definition.Name ?? string.Empty,
            GrowthDetailText.KindLicense,
            rows);
        _growthDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_growthDetailOverlay).ShowOverlay(
                _growthDetailOverlay,
                _growthDetailPanel);
        }
    }

    /// <summary>
    /// 打开研究详情：只在成长面板已开且内容表命中时打开；完成/前置状态只读
    /// Rules.Unlocks，前置与目标名只查内容表，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenGrowthDetailResearch(string researchId)
    {
        if (!GrowthPanelOpen || _host is null || string.IsNullOrEmpty(researchId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Research.TryGet(researchId, out ResearchDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        bool done = simulation.Rules.Unlocks.IsResearchUnlocked(handle);
        bool prereqMet = simulation.Rules.Unlocks.IsResearchPrerequisiteMet(handle);
        string prereqName = string.Empty;
        if (!string.IsNullOrWhiteSpace(definition.Requires))
        {
            prereqName = content.Research.TryGet(
                    definition.Requires,
                    out ResearchDef? required,
                    out _)
                && required is not null
                    ? required.Name
                    : definition.Requires;
        }

        string targetName = string.Empty;
        if (!string.IsNullOrWhiteSpace(definition.Target))
        {
            targetName = GrowthPanel.TargetName(
                content,
                LicenseKind.Crop,
                definition.Target);
        }

        GrowthDetailText.DetailRow[] rows = GrowthDetailText.ResearchRows(
            definition,
            done,
            prereqMet,
            prereqName,
            targetName);
        bool first = !_growthDetailOpen;
        _growthDetailOpen = true;
        _growthDetailPanel.Show(
            definition.Name ?? string.Empty,
            GrowthDetailText.KindResearch,
            rows);
        _growthDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_growthDetailOverlay).ShowOverlay(
                _growthDetailOverlay,
                _growthDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；成长面板保持原样。</summary>
    public void CloseGrowthDetail()
    {
        if (!_growthDetailOpen && !_growthDetailOverlay.Visible)
        {
            return;
        }

        _growthDetailOpen = false;
        if (_growthDetailOverlay.Visible)
        {
            UiMotionHost.For(_growthDetailOverlay).HideOverlay(
                _growthDetailOverlay,
                _growthDetailPanel,
                () =>
                {
                    _growthDetailPanel.Hide();
                    _growthDetailOverlay.Visible = false;
                });
            return;
        }

        _growthDetailPanel.Hide();
        _growthDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressGrowthDetailClose() => _growthDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressGrowthDetailBackdrop() =>
        OnGrowthDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnGrowthDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseGrowthDetail();
        }
    }
}
