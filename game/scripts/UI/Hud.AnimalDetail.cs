using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的动物详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _animalDetailOverlay = null!;
    private AnimalDetailPanel _animalDetailPanel = null!;
    private ColorRect _animalDetailBackdrop = null!;
    private bool _animalDetailOpen;

    public bool AnimalDetailOpen => _animalDetailOpen;

    public string AnimalDetailTitle => _animalDetailPanel.TitleText;

    public string AnimalDetailKind => _animalDetailPanel.KindText;

    public int AnimalDetailRowCount => _animalDetailPanel.RowCount;

    public string AnimalDetailRowText(int index) => _animalDetailPanel.RowTextAt(index);

    public bool AnimalDetailEnabled(string animalId) =>
        _shopPanel.AnimalDetailEnabled(animalId);

    public void PressAnimalDetail(string animalId) =>
        _shopPanel.PressAnimalDetail(animalId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyAnimalDetail()
    {
        InitDetailOverlay(
            "Animal",
            ref _animalDetailOverlay,
            ref _animalDetailBackdrop,
            ref _animalDetailPanel);
        _animalDetailPanel.CloseRequested += CloseAnimalDetail;
        _animalDetailBackdrop.GuiInput += OnAnimalDetailBackdropInput;
        _shopPanel.AnimalDetailRequested += OpenAnimalDetail;
    }

    /// <summary>
    /// 打开动物详情：只在动物商店已开时可开；定义取 Content.Animals，
    /// 当前状态取 ValidateBuyAnimal，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenAnimalDetail(string animalId)
    {
        if (!ShopOpen || _host is null || string.IsNullOrEmpty(animalId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Animals.TryGet(animalId, out AnimalDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        string productName = CropNameOrId(content, definition.Product);
        string feedName = CropNameOrId(content, definition.FeedCrop);
        int ownedCount = simulation.Rules.Production.AnimalCount(handle);
        CommandResult check = _host.ValidateBuyAnimal(definition.Id);
        bool canBuy = check.IsSuccess;
        string errorText = canBuy ? string.Empty : CommandErrorText.Describe(check);
        DetailRow[] rows = AnimalDetailText.Rows(
            definition,
            productName,
            feedName,
            ownedCount,
            simulation.Calendar.TicksPerHour,
            canBuy,
            errorText);

        _animalDetailPanel.Show(
            definition.Name ?? string.Empty,
            AnimalDetailText.KindText,
            rows);
        ShowDetailOverlay(_animalDetailOverlay, _animalDetailPanel, ref _animalDetailOpen);
    }

    /// <summary>关闭详情浮层与遮罩；动物商店保持原样。</summary>
    public void CloseAnimalDetail() =>
        HideDetailOverlay(_animalDetailOverlay, _animalDetailPanel, ref _animalDetailOpen);

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressAnimalDetailClose() => _animalDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressAnimalDetailBackdrop() =>
        OnAnimalDetailBackdropInput(BackdropClickEvent());

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnAnimalDetailBackdropInput(InputEvent @event) =>
        HandleDetailBackdrop(@event, CloseAnimalDetail);

    private static string CropNameOrId(IContent content, string cropId)
    {
        if (string.IsNullOrEmpty(cropId))
        {
            return string.Empty;
        }

        return content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
            ? crop.Name
            : cropId;
    }
}
