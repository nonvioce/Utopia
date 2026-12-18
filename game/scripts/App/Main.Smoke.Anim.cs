using System;
using System.IO;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Camera;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 60 批 smoke：作物阶段弹跳 / 成熟淡金闪 / 收获粒子飘字、
    /// 建造拆除烟尘与可关闭屏幕震动、动物产出气泡、减少动效门控与
    /// settings.json.screenShake 往返。只通过真实命令/事件与世界层公开读数断言。
    /// </summary>
    private bool RunAnimationSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "anim: factoryUnavailable\n";
            return false;
        }

        bool previousReduced = UiMotion.ReducedMotion;
        bool previousShake = UiMotion.ScreenShakeEnabled;

        // 1) 屏幕震动开关：UI 信号 → UiMotion 门控 → settings.json 往返。
        string settingsPath = _audioService.SettingsFilePath;
        string? settingsBackup = File.Exists(settingsPath)
            ? File.ReadAllText(settingsPath)
            : null;
        _hud.SetScreenShakePreference(false);
        bool toggleOffOk = !UiMotion.ScreenShakeEnabled
            && _hud.ScreenShakeToggleReady
            && !_hud.ScreenShakeEnabled
            && _hud.ScreenShakeText == "屏幕震动：关";
        _audioService.FlushSave();
        bool fileOffOk = _audioService.TryReadSavedScreenShake(out bool savedOff) && !savedOff;
        _hud.SetScreenShakePreference(true);
        bool toggleOnOk = UiMotion.ScreenShakeEnabled
            && _hud.ScreenShakeEnabled
            && _hud.ScreenShakeText == "屏幕震动：开";
        _audioService.FlushSave();
        bool fileOnOk = _audioService.TryReadSavedScreenShake(out bool savedOn) && savedOn;
        if (settingsBackup is not null)
        {
            File.WriteAllText(settingsPath, settingsBackup);
        }
        else if (File.Exists(settingsPath))
        {
            File.Delete(settingsPath);
        }

        _audioService.ReloadSettings();
        _hud.BindScreenShake(_audioService.ScreenShakeEnabled);
        bool shakePrefOk = toggleOffOk && toggleOnOk && fileOffOk && fileOnOk;

        bool cropBounceOk = false;
        bool cropFlashOk = false;
        bool harvestFxOk = false;
        bool reducedCropOk = false;
        bool dustPlaceOk = false;
        bool dustDemolishOk = false;
        bool shakeOk = false;
        bool shakeOffOk = false;
        bool reducedBuildingOk = false;
        bool animalBubbleOk = false;
        bool reducedAnimalOk = false;
        int harvestParticles = 0;
        string harvestText = string.Empty;
        int bubbleCount = 0;

        UiMotion.ReducedMotion = false;
        UiMotion.ScreenShakeEnabled = true;
        _cameraRig.StopShake();

        ISimulation animSim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        ApplyLoadedSimulation(animSim);

        // 2) 作物：真实播种 → 推进到阶段切换 → 弹跳缩放；再推进到成熟 → 淡金闪一次。
        int plot = TryPlantOnFirstUsablePlot(animSim);
        _simHost.StepTicks(0);
        bool cropReady = plot != 0 && animSim.World.Has<Crop>(new EntityId(plot));
        int bounceCountBefore = _world.CropStageBounceTriggeredCount;
        int guard = 0;
        while (cropReady && !_world.CropIsBouncing(plot) && guard < 400)
        {
            _simHost.StepTicks(10);
            guard++;
        }

        bool bounceStarted = cropReady
            && _world.CropIsBouncing(plot)
            && _world.CropStageBounceTriggeredCount > bounceCountBefore;
        float bounceStartScale = _world.CropScaleOf(plot);
        bool bounceStartOk = bounceStarted
            && Mathf.Abs(bounceStartScale - WorldMetrics.Scale * CropLayerView.BounceStartFactor) < 0.05f;
        _world.AdvanceAnimations(CropLayerView.StageBounceSeconds * 0.5f);
        float bouncePeakScale = _world.CropScaleOf(plot);
        bool bouncePeakOk = bouncePeakScale > WorldMetrics.Scale * 1.05f;
        _world.AdvanceAnimations(CropLayerView.StageBounceSeconds);
        bool bounceEndOk = !_world.CropIsBouncing(plot)
            && Mathf.Abs(_world.CropScaleOf(plot) - WorldMetrics.Scale) < 0.001f;
        cropBounceOk = bounceStartOk && bouncePeakOk && bounceEndOk;

        int flashCountBefore = _world.MatureFlashTriggeredCount;
        guard = 0;
        while (!(_world.GetPlotInfo(plot).Mature && _world.CropIsFlashing(plot)) && guard < 400)
        {
            _simHost.StepTicks(10);
            guard++;
        }

        bool matured = _world.GetPlotInfo(plot).Mature;
        Color flashTint = _world.CropModulateOf(plot);
        bool flashStarted = matured
            && _world.CropIsFlashing(plot)
            && _world.CropHasFlashed(plot)
            && _world.MatureFlashTriggeredCount > flashCountBefore
            && flashTint.B < 0.75f;
        int triggeredAfterFlash = _world.MatureFlashTriggeredCount;
        bool retriggerRefused = !_world.OnCropMatured(plot)
            && _world.MatureFlashTriggeredCount == triggeredAfterFlash;
        _world.AdvanceAnimations(CropLayerView.MatureFlashSeconds + 0.05f);
        Color settledTint = _world.CropModulateOf(plot);
        bool flashSettled = !_world.CropIsFlashing(plot)
            && Mathf.Abs(settledTint.R - 1f) < 0.001f
            && Mathf.Abs(settledTint.G - 1f) < 0.001f
            && Mathf.Abs(settledTint.B - 0.86f) < 0.01f;
        cropFlashOk = flashStarted && retriggerRefused && flashSettled;

        // 3) 收获：真实 HarvestPlot → 4–6 粒像素粒子 + 「+N」数量飘字 → 生命周期结束清空。
        int harvestUnits = _world.GetPlotInfo(plot).HarvestUnits;
        bool harvested = _simHost.TryHarvest(plot);
        harvestParticles = _world.HarvestParticleCount;
        harvestText = _world.HarvestFloatText;
        bool harvestStarted = harvested
            && harvestUnits > 0
            && harvestParticles >= WorldFxLayer.HarvestMinParticles
            && harvestParticles <= WorldFxLayer.HarvestMaxParticles
            && harvestText == "+" + harvestUnits;
        _world.AdvanceAnimations(0.2f);
        bool harvestMid = _world.HarvestParticleCount == harvestParticles
            && _world.HarvestFloatText == "+" + harvestUnits;
        _world.AdvanceAnimations(WorldFxLayer.HarvestFloatLife + 0.05f);
        bool harvestEnd = _world.HarvestParticleCount == 0
            && _world.HarvestFloatText.Length == 0;
        harvestFxOk = harvestStarted && harvestMid && harvestEnd;

        // 4) 减少动效：作物弹跳/成熟闪/收获粒子全部不创建。
        UiMotion.ReducedMotion = true;
        int plot2 = TryPlantOnFirstUsablePlot(animSim);
        _simHost.StepTicks(0);
        int bounceAfterReduced = _world.CropStageBounceTriggeredCount;
        guard = 0;
        while (plot2 != 0 && !_world.GetPlotInfo(plot2).Mature && guard < 400)
        {
            _simHost.StepTicks(10);
            guard++;
        }

        bool reducedNoCropFx = plot2 != 0
            && _world.GetPlotInfo(plot2).Mature
            && _world.CropStageBounceTriggeredCount == bounceAfterReduced
            && !_world.CropIsBouncing(plot2)
            && !_world.CropIsFlashing(plot2)
            && _world.HarvestParticleCount == 0;
        int units2 = plot2 == 0 ? 0 : _world.GetPlotInfo(plot2).HarvestUnits;
        bool harvest2 = plot2 != 0 && _simHost.TryHarvest(plot2);
        reducedCropOk = reducedNoCropFx
            && harvest2
            && units2 > 0
            && _world.HarvestParticleCount == 0
            && _world.HarvestFloatText.Length == 0;

        // 5) 建造/拆除：落地烟尘 + 屏幕震动；关闭震动后只留烟尘；减少动效两者都不出。
        UiMotion.ReducedMotion = false;
        UiMotion.ScreenShakeEnabled = true;
        animSim.Execute(new GrantGold(5000));
        animSim.DrainEvents();
        _simHost.StepTicks(0);
        _cameraRig.StopShake();
        if (TryFindBuildCell(animSim, out string animBuildingId, out int buildX, out int buildY))
        {
            bool placed = _simHost.TryPlaceBuilding(animBuildingId, buildX, buildY);
            dustPlaceOk = placed && _world.DustParticleCount > 0;
            bool shakePlace = _cameraRig.ShakeActive && _cameraRig.ShakeOffset != Vector2.Zero;
            _world.AdvanceAnimations(WorldFxLayer.DustLife + 0.05f);
            bool dustCleared = _world.DustParticleCount == 0;
            _cameraRig.AdvanceShake(0.05f);
            bool shakeStillActive = _cameraRig.ShakeActive && _cameraRig.ShakeOffset != Vector2.Zero;
            _cameraRig.AdvanceShake(CameraRig.ShakeDuration + 0.05f);
            bool shakeCleared = !_cameraRig.ShakeActive && _cameraRig.ShakeOffset == Vector2.Zero;

            bool demolished = _simHost.TryDemolishBuilding(buildX, buildY);
            dustDemolishOk = demolished && _world.DustParticleCount > 0;
            bool shakeDemolish = _cameraRig.ShakeActive && _cameraRig.ShakeOffset != Vector2.Zero;
            shakeOk = dustCleared && shakePlace && shakeStillActive && shakeCleared
                && dustDemolishOk && shakeDemolish;
            _world.AdvanceAnimations(WorldFxLayer.DustLife + 0.05f);
            _cameraRig.AdvanceShake(CameraRig.ShakeDuration + 0.05f);

            // 关闭「屏幕震动」：烟尘仍在（动画仍开），震动不启动。
            UiMotion.ScreenShakeEnabled = false;
            _cameraRig.StopShake();
            bool placedMuted = _simHost.TryPlaceBuilding(animBuildingId, buildX, buildY);
            shakeOffOk = placedMuted
                && _world.DustParticleCount > 0
                && !_cameraRig.ShakeActive
                && _cameraRig.ShakeOffset == Vector2.Zero;
            _world.AdvanceAnimations(WorldFxLayer.DustLife + 0.05f);

            // 减少动效：烟尘与震动都不创建。
            UiMotion.ReducedMotion = true;
            bool reducedDemolish = _simHost.TryDemolishBuilding(buildX, buildY);
            bool reducedDustGone = _world.DustParticleCount == 0 && !_cameraRig.ShakeActive;
            bool reducedPlace = _simHost.TryPlaceBuilding(animBuildingId, buildX, buildY);
            bool reducedPlaceQuiet = _world.DustParticleCount == 0 && !_cameraRig.ShakeActive;
            _simHost.TryDemolishBuilding(buildX, buildY);
            reducedBuildingOk = reducedDemolish && reducedDustGone && reducedPlace && reducedPlaceQuiet;

            UiMotion.ReducedMotion = false;
            UiMotion.ScreenShakeEnabled = true;
            _cameraRig.StopShake();
        }

        // 6) 动物产出：喂鸡 → 推进到下一次产出 → 头顶产品图标气泡 0.8s；
        //    减少动效下同一事件不显示气泡。
        if (animSim.Content.Animals.TryGet("chicken", out AnimalDef? chickenDef, out int chickenHandle)
            && chickenDef is not null)
        {
            bool fed = _simHost.CanFeedAnimals("chicken")
                && _simHost.TryFeedAnimals("chicken");
            int wait = 0;
            foreach (EntityId entity in animSim.World.EntitiesWith<Animal>())
            {
                Animal animal = animSim.World.Get<Animal>(entity);
                if (animal.AnimalHandle == chickenHandle)
                {
                    wait = Math.Max(wait, (int)Math.Max(0L, animal.NextProduceTick - animSim.Tick));
                }
            }

            if (fed)
            {
                _simHost.StepTicks(wait + 5);
            }

            bubbleCount = _world.ActiveAnimalBubbleCount;
            int bubbleIcons = _world.AnimalBubbleIconCount;
            bool bubbleShown = fed && bubbleCount > 0 && bubbleIcons == bubbleCount;
            _world.AdvanceAnimations(ProductBubble.DurationSeconds - 0.01f);
            bool bubbleStillVisible = _world.ActiveAnimalBubbleCount == bubbleCount;
            _world.AdvanceAnimations(0.02f);
            bool bubbleExpired = _world.ActiveAnimalBubbleCount == 0;

            UiMotion.ReducedMotion = true;
            int eggHandle = animSim.Content.Crops.TryGetHandle("egg", out int egg) ? egg : -1;
            bool reducedSuppressed = !_world.OnAnimalProduced(chickenHandle, eggHandle, 1)
                && _world.ActiveAnimalBubbleCount == 0;
            UiMotion.ReducedMotion = false;
            animalBubbleOk = bubbleShown && bubbleStillVisible && bubbleExpired;
            reducedAnimalOk = reducedSuppressed;
        }

        UiMotion.ReducedMotion = previousReduced;
        UiMotion.ScreenShakeEnabled = previousShake;
        _hud.BindScreenShake(previousShake);
        _cameraRig.StopShake();

        bool ok = shakePrefOk
            && cropBounceOk
            && cropFlashOk
            && harvestFxOk
            && reducedCropOk
            && dustPlaceOk
            && dustDemolishOk
            && shakeOk
            && shakeOffOk
            && reducedBuildingOk
            && animalBubbleOk
            && reducedAnimalOk;
        detail = "anim: shakePref=" + shakePrefOk
            + " cropBounce=" + cropBounceOk
            + " cropFlash=" + cropFlashOk
            + " harvestFx=" + harvestFxOk
            + "(particles=" + harvestParticles + " text=[" + harvestText + "])"
            + " reducedCrop=" + reducedCropOk
            + " dust=" + dustPlaceOk + "/" + dustDemolishOk
            + " shake=" + shakeOk + "/" + shakeOffOk
            + " reducedBuilding=" + reducedBuildingOk
            + " animalBubble=" + animalBubbleOk + "(count=" + bubbleCount + ")"
            + " reducedAnimal=" + reducedAnimalOk
            + " allOk=" + ok + "\n";
        return ok;
    }
}
