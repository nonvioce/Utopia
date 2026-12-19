using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

/// <summary>唯一装配点：创建模拟、绑定各层、连接信号、处理 headless 自测。</summary>
public partial class Main : Node
{

    /// <summary>金币增加时补一声金币音；减少（买地/买东西）保持安静。</summary>
    private void OnGoldChanged(long gold)
    {
        if (_lastAudioGold != long.MinValue && gold > _lastAudioGold)
        {
            _audioService.PlayCoin();
        }

        _lastAudioGold = gold;
        _hud.SetGold(gold);
    }

    private void OnCommandRejected(string text)
    {
        _hud.ShowNotice(text, ToastKind.Failure);
        _audioService.PlayFailure();
    }

    /// <summary>设置里的减少动效开关：立即作用到 UI 门控，并防抖落盘。</summary>
    private void OnMotionPreferenceChanged(bool reduced)
    {
        UiMotion.ReducedMotion = reduced;
        _particles?.RefreshMotionState();
        _rainSplash?.RefreshMotionState();
        _audioService.SetReducedMotion(reduced);
    }

    /// <summary>屏幕震动开关：立即作用到 UiMotion 门控，并防抖落盘。</summary>
    private void OnScreenShakePreferenceChanged(bool enabled)
    {
        UiMotion.ScreenShakeEnabled = enabled;
        _audioService.SetScreenShake(enabled);
    }

    /// <summary>切步成功：把当前步写入 settings.json（断点续看），立即落盘。</summary>
    private void OnOnboardingStepChanged(int step)
    {
        _audioService.SetOnboardingStep(step);
        _audioService.FlushSave();
    }

    /// <summary>完成或跳过引导都记为已见并清分步进度，立即写 user://settings.json。</summary>
    private void OnOnboardingClosed(bool skipped)
    {
        _audioService.SetOnboardingDone(true);
        _audioService.SetOnboardingStep(0);
        _audioService.FlushSave();
        if (!skipped)
        {
            _audioService.PlayConfirm();
        }
    }

    /// <summary>
    /// 仅新档首次进入弹引导：老档（任一存档存在）直接记完成不弹且清分步进度；
    /// 新档从上次保存的步数续看；截图/自检/压测与续档提示期间不触发。只写 settings，不碰模拟状态。
    /// </summary>
    private void MaybeShowOnboarding()
    {
        if (!_autoSaveEnabled || _stressMode)
        {
            return;
        }

        bool hasAnySave = _saveService.HasAnySave();
        if (!_audioService.OnboardingDone && hasAnySave)
        {
            _audioService.SetOnboardingDone(true);
            _audioService.SetOnboardingStep(0);
            _audioService.FlushSave();
            return;
        }

        if (_hud.ResumePromptOpen)
        {
            return;
        }

        if (!OnboardingText.ShouldShow(_audioService.OnboardingDone, hasAnySave))
        {
            return;
        }

        _hud.OpenOnboarding(_audioService.OnboardingStep);
    }

    private void OnSystemMenuRequested()
    {
        _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
        RefreshSlotPanel();
    }

    private void OnShopRequested() => _hud.OpenShop();

    private void OnRequestsRequested() => _hud.OpenRequests();

    private void OnSkillShopRequested() => _hud.OpenSkillShop();

    /// <summary>
    /// 图鉴发现：面板只读刷新；首次发现由 Main 入队一条飘字，名称按 handle 从内容表取。
    /// </summary>
    private void OnBibleDiscovered(int bibleHandle, bool firstTime, int count)
    {
        _hud.RefreshBible();
        if (!firstTime)
        {
            return;
        }

        IContentTable<BibleDef> bibles = _simHost.Simulation.Content.Bibles;
        string name = bibles.Contains(bibleHandle) ? bibles[bibleHandle].Name : "图鉴";
        _hud.ShowNotice("新图鉴：" + name, ToastKind.Success);
    }

    /// <summary>买道具成功：刷新面板与金币（GoldChanged），飘字文案由 Main 按内容名拼。</summary>
    /// <summary>剧情上架：打开弹窗并聚焦这一条；面板自己只发选择意图，不执行命令。</summary>
    private void OnStoryAvailable(int storyHandle)
    {
        if (_content is not null && _content.Stories.Contains(storyHandle))
        {
            // 截图/字体/像素审计/性能长跑只采集固定演示状态：不自动弹剧情盖住画面或污染长跑；
            // 正常启动、smoke 与 --demo=story 的显式入口保持原行为。
            bool suppressed = _shotPath.Length > 0 || _fontCheckRequested
                || _uiAuditRequested || _emptyCheckRequested || _soakMode;
            if (!suppressed)
            {
                _hud.OpenStory(_content.Stories[storyHandle].Id);
            }

            _hud.RefreshOpportunities();
        }
    }

    private void OnItemBought(int itemHandle, int units)
    {
        _hud.RefreshItems();
        _hud.ShowNotice("已买 " + ItemName(itemHandle) + " ×1", ToastKind.Success);
    }

    /// <summary>
    /// 单地块点击前的校验：失败按契约错误码给本批专用文案；成功后由 ItemUsed 事件出飘字，
    /// 避免走通用 CommandRejected 文案。
    /// </summary>
    private void OnItemUseAtRequested(string itemId, int plotValue)
    {
        CommandResult check = _simHost.ValidateUseItemAt(itemId, plotValue);
        if (!check.IsSuccess)
        {
            _hud.ShowNotice(ItemUseAtFailureText(check.Error), ToastKind.Failure);
            return;
        }

        _simHost.TryUseItemAt(itemId, plotValue);
    }

    private static string ItemUseAtFailureText(CommandError error)
    {
        return error switch
        {
            CommandError.NotAPlot => "目标不是地块",
            CommandError.NoCropInField => "这块地没有作物",
            CommandError.ItemOutOfStock => "道具用完了",
            CommandError.UnknownContent => "内容缺失",
            _ => CommandErrorText.Describe(CommandResult.Fail(error)),
        };
    }

    /// <summary>
    /// 用道具成功：Plot 为 None 时沿用全田文案；否则按目标地块报告单地块使用。
    /// </summary>
    private void OnItemUsed(int itemHandle, int plotValue, int affectedPlots)
    {
        _hud.RefreshItems();
        _hud.RefreshWaterBadge();
        _hud.ShowNotice(
            plotValue == EntityId.None.Value
                ? "使用 " + ItemName(itemHandle) + "（" + affectedPlots + " 块地）"
                : "在 #" + plotValue + " 用了 " + ItemName(itemHandle),
            ToastKind.Success);
    }

    private string ItemName(int itemHandle)
    {
        IContentTable<ItemDef> items = _simHost.Simulation.Content.Items;
        return items.Contains(itemHandle) ? items[itemHandle].Name : "道具";
    }

    /// <summary>
    /// 需求行「交 1」：成功补一条交付飘字；失败文案由 SimHost.Run 的 CommandRejected 通道统一给出，
    /// 这里不重复播报，避免两套口径。
    /// </summary>
    private void OnDeliverOneRequested(string requestId, string cropId)
    {
        if (_simHost.TryDeliverRequest(requestId, cropId, 1))
        {
            _hud.ShowNotice("交付 " + CropNameOf(cropId) + " 1", ToastKind.Success);
        }
    }

    private string CropNameOf(string cropId)
    {
        IContentTable<CropDef> crops = _simHost.Simulation.Content.Crops;
        return crops.TryGet(cropId, out CropDef? crop, out _) && crop is not null
            ? crop.Name
            : cropId;
    }

    /// <summary>
    /// 购买成功：补动物节点并刷新商店已养数；金币由 SimHost 的 GoldChanged 统一刷新，
    /// 飘字由 SimHost 翻译 AnimalBought 时发出，这里不重复算任何东西。
    /// </summary>
    private void OnAnimalBought(int animalValue, int animalHandle)
    {
        _world.RefreshAnimals();
        _hud.RefreshShop();
    }

    /// <summary>工人雇佣/解雇后：世界层补/回收 actor 节点，面板重读 Worker 集合。</summary>
    private void OnWorkersChanged()
    {
        _world.RefreshWorkers();
        _hud.RefreshWorkers();
    }

    /// <summary>面板头像定位：只移动相机到工人的逻辑格，不改选中、不发命令。</summary>
    private void FocusWorker(int workerValue)
    {
        if (!_simHost.Simulation.World.TryGet(new EntityId(workerValue), out Worker worker))
        {
            return;
        }

        _cameraRig.SkipIntro();
        float cell = WorldRoot.CellSize;
        _cameraRig.FocusOn(
            new Vector2((worker.GridX + 0.5f) * cell, (worker.GridY + 0.5f) * cell),
            3.6f);
    }
}
