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

public partial class Main
{

    /// <summary>截图演示模式：log-unread。</summary>
    private void RunDemoLogUnread(ISimulation sim)
    {
        // 未读红点：收 1 株 + 卖 1 单位（鸡可喂时再喂一次），不开面板；
        // 顶栏「日志」按钮右上角显示未读条数。
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: true, out int unreadPlot, out _))
        {
            string unreadCropId = string.Empty;
            if (sim.World.TryGet(new EntityId(unreadPlot), out Crop unreadCrop)
                && sim.Content.Crops.Contains(unreadCrop.CropHandle))
            {
                unreadCropId = sim.Content.Crops[unreadCrop.CropHandle].Id;
            }

            _simHost.TryHarvest(unreadPlot);
            if (unreadCropId.Length > 0)
            {
                _simHost.TrySell(unreadCropId, 1);
            }
        }

        bool unreadFed = TryFindAnimal(sim, "chicken", out _, out _)
            && _simHost.CanFeedAnimals("chicken")
            && _simHost.TryFeedAnimals("chicken");
        if (!unreadFed)
        {
            // 开局鸡有 FeedCycles、饲料不一定够：用一条真实买道具命令补第 3 条未读，
            // 保证截图里红点稳定为 3（仍然只走命令，不直接写世界）。
            _simHost.TryBuyItem("watering_can");
        }

        _hud.CloseLog();
        _hud.RefreshLogBadge();
        return;
    }

    /// <summary>截图演示模式：nightrain。</summary>
    private void RunDemoNightrain(ISimulation sim)
    {
        // 20:00 既是夜晚又落在 dev 日历的雨天时段；只推进 tick，不手改天气。
        StepToHour(sim, 20);
        if (TryFindCropPlot(sim, matureOnly: true, out int nightPlot, out _))
        {
            _world.SelectPlot(nightPlot);
        }

        return;
    }

    /// <summary>截图演示模式：mods。</summary>
    private void RunDemoMods(ISimulation sim)
    {
        // mod 面板：启动前已由 SetupModsRoot 在 user://mods_demo 写入演示包，
        // 这里只打开面板，展示已加载/跳过/失败/隔离四种状态。
        AdvanceToDaytime(sim);
        _hud.OpenMods();
        return;
    }

    /// <summary>截图演示模式：help。</summary>
    private void RunDemoHelp(ISimulation sim)
    {
        // 帮助浮层：四段操作说明与滚动区同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenHelp();
        return;
    }

    /// <summary>截图演示模式：onboarding。</summary>
    private void RunDemoOnboarding(ISimulation sim)
    {
        // 新手引导：第 1 步（点地块）高亮区域、一行说明与下一步/跳过同帧可见。
        // 只开表现层引导，不写 settings.json、不改模拟状态。
        AdvanceToDaytime(sim);
        _hud.OpenOnboarding();
        // 截图确定性：遮罩淡入/脉冲立即落终态（有效 0.45、固定相位），不等真实时间。
        _hud.SettleOnboardingMotion();
        return;
    }

    /// <summary>截图演示模式：quick-water。</summary>
    private void RunDemoQuickWater(ISimulation sim)
    {
        // 快捷操作证据：推进 430 tick 后收/喂/浇三徽标同帧，选中一块缺水未成熟地块。
        _simHost.StepTicks(430);
        AdvanceToDaytime(sim);
        _hud.RefreshHarvestBadge();
        _hud.RefreshFeedBadge();
        _hud.RefreshWaterBadge();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (!sim.World.TryGet(entity, out Crop dryCrop)
                || dryCrop.Mature
                || dryCrop.WateredUntilTick > sim.Tick)
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            _world.SelectPlot(entity.Value);
            _cameraRig.FocusOn(
                new Vector2(
                    (grid.X + 0.5f) * WorldRoot.CellSize,
                    (grid.Y + 0.5f) * WorldRoot.CellSize),
                3.2f);
            RevealSelection(instant: true);
            _hud.ShowPlotActionHoldPreview("water", 0.6f);
            break;
        }

        return;
    }

    /// <summary>截图演示模式：anim-crop。</summary>
    private void RunDemoAnimCrop(ISimulation sim)
    {
        // 动画证据：推进到成熟，定格在作物阶段弹跳峰值 + 成熟淡金闪烁帧。
        _simHost.StepTicks(600);
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: true, out _, out Vector2 animCropPosition))
        {
            _cameraRig.FocusOn(animCropPosition, 3.6f);
        }

        _world.AdvanceAnimations(0.06f);
        _world.AnimationsFrozen = true;
        _shotFramesLeft = 3;
        return;
    }

    /// <summary>截图演示模式：anim-harvest。</summary>
    private void RunDemoAnimHarvest(ISimulation sim)
    {
        // 动画证据：真实收获一株成熟作物，定格在粒子飞散 + 数量飘字同帧。
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: true, out int animHarvestPlot, out Vector2 animHarvestPosition))
        {
            _cameraRig.FocusOn(animHarvestPosition, 3.6f);
            _simHost.TryHarvest(animHarvestPlot);
            _world.AdvanceAnimations(0.18f);
        }

        _world.AnimationsFrozen = true;
        _shotFramesLeft = 3;
        return;
    }

    /// <summary>截图演示模式：anim-build。</summary>
    private void RunDemoAnimBuild(ISimulation sim)
    {
        // 动画证据：真实放置一栋建筑，定格在落地烟尘帧（震动由 smoke 断言）。
        AdvanceToDaytime(sim);
        if (TryFindBuildCell(sim, out string animBuildId, out int animBuildX, out int animBuildY)
            && sim.Content.Buildings.TryGet(animBuildId, out BuildingDef? animBuildDef, out _)
            && animBuildDef is not null)
        {
            var animBuildCenter = new Vector2(
                (animBuildX + animBuildDef.WidthCells * 0.5f) * WorldRoot.CellSize,
                (animBuildY + animBuildDef.HeightCells * 0.5f) * WorldRoot.CellSize);
            _cameraRig.FocusOn(animBuildCenter, 2.6f);
            _simHost.TryPlaceBuilding(animBuildId, animBuildX, animBuildY);
            _world.AdvanceAnimations(0.08f);
        }

        _world.AnimationsFrozen = true;
        _shotFramesLeft = 3;
        return;
    }

    /// <summary>截图演示模式：anim-animal。</summary>
    private void RunDemoAnimAnimal(ISimulation sim)
    {
        // 动画证据：推进到鸡第一次产出，定格在头顶产品图标气泡帧。
        AdvanceToDaytime(sim);
        _simHost.StepTicks(430);
        AdvanceToDaytime(sim);
        if (TryFindAnimal(sim, "chicken", out _, out Vector2 animChickenPosition))
        {
            _cameraRig.FocusOn(animChickenPosition, 3.2f);
        }

        _world.AdvanceAnimations(0.1f);
        _world.AnimationsFrozen = true;
        _shotFramesLeft = 3;
        return;
    }

    /// <summary>截图演示模式：stress。</summary>
    private void RunDemoStress(ISimulation sim)
    {
        // 压测画面：推进固定 tick 让工人/动物动起来，并打开调试 HUD。
        _simHost.StepTicks(120);
        _debugHud.SetEnabled(true);
        return;
    }
}
