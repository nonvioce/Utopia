using System;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.State;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 66 批 smoke：季节 0.5s 过渡、丰收季装饰可见性、雨天湿润 2s 淡出与
    /// 水岸静态高光/波纹。只通过真实 tick 推进与公开只读探针断言，不写模拟状态。
    /// </summary>
    private bool RunEnvironmentSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "environment: factoryUnavailable\n";
            return false;
        }

        bool previousReduced = UiMotion.ReducedMotion;
        ISimulation envSim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        ApplyLoadedSimulation(envSim);
        UiMotion.ReducedMotion = false;
        _particles.RefreshMotionState();
        _rainSplash.RefreshMotionState();

        Color spring = WorldTint.SeasonTint(0);
        Color summer = WorldTint.SeasonTint(1);
        Color autumn = WorldTint.SeasonTint(2);
        Color winter = WorldTint.SeasonTint(3);
        bool paletteOk = ColorsDiffer(spring, summer)
            && ColorsDiffer(spring, autumn)
            && ColorsDiffer(spring, winter)
            && ColorsDiffer(summer, autumn)
            && ColorsDiffer(summer, winter)
            && ColorsDiffer(autumn, winter)
            && spring.G >= spring.R && spring.G >= spring.B
            && summer.R < spring.R && summer.B < spring.B
            && autumn.R > autumn.B + 0.15f && autumn.G > autumn.B
            && winter.B >= winter.G && winter.B >= winter.R;

        _tint.RefreshNow();
        int splashNodesAtStart = _rainSplash.NodeCount;
        bool splashDry = !_rainSplash.IsRainingNow
            && !_rainSplash.Visible
            && _rainSplash.ActiveSplashCount == 0
            && _rainSplash.ConfiguredSplashCount == 0
            && _rainSplash.NodeCount == 1
            && _rainSplash.GetChildCount() == 0
            && _rainSplash.MouseFilter == Control.MouseFilterEnum.Ignore
            && _rainSplash.SplashCapacity == RainSplashFx.MaxSplashes
            && RainSplashFx.RainCount > 0
            && RainSplashFx.RainCount <= RainSplashFx.MaxSplashes
            && !_rainSplash.IsFrozen
            && Mathf.Abs(_rainSplash.FxTime) < 0.0001f;
        int decorNodesAtStart = _world.DecorNodeCount;
        int accentTotal = _world.SeasonAccentTotal;
        int particleNodesAtStart = _particles.NodeCount;
        bool particlesSpring = envSim.Date.SeasonIndex == 0
            && _particles.SeasonIndex == 0
            && _particles.ActiveParticleCount == SeasonParticles.SpringCount
            && _particles.ConfiguredParticleCount == SeasonParticles.SpringCount
            && SeasonParticles.SpringCount > 0
            && _particles.Visible
            && !_particles.IsMotionSuppressed
            && _particles.ParticleCapacity == SeasonParticles.MaxParticles
            && SeasonParticles.SpringCount <= SeasonParticles.MaxParticles
            && SeasonParticles.SummerCount == 0
            && SeasonParticles.AutumnCount > 0
            && SeasonParticles.AutumnCount <= SeasonParticles.MaxParticles
            && SeasonParticles.WinterCount > 0
            && SeasonParticles.WinterCount <= SeasonParticles.MaxParticles
            && _particles.NodeCount == 1
            && _particles.GetChildCount() == 0
            && _particles.MouseFilter == Control.MouseFilterEnum.Ignore;

        // AdvanceFx 只推进时间与重绘：不增节点、不生成子节点、不改变粒子数。
        float particleTimeBefore = _particles.ParticleTime;
        int treeNodesBefore = GetTree().GetNodeCount();
        int activeParticlesBefore = _particles.ActiveParticleCount;
        _particles.AdvanceFx(0.5f);
        bool particleAdvanceOk = _particles.ActiveParticleCount == activeParticlesBefore
            && _particles.ConfiguredParticleCount == SeasonParticles.SpringCount
            && _particles.NodeCount == particleNodesAtStart
            && _particles.GetChildCount() == 0
            && GetTree().GetNodeCount() == treeNodesBefore
            && Mathf.Abs(_particles.ParticleTime - (particleTimeBefore + 0.5f)) < 0.001f;
        bool springOk = envSim.Date.SeasonIndex == 0
            && _tint.SeasonIndex == 0
            && _world.SeasonIndex == 0
            && !_tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, spring)
            && ColorsNear(_tint.SeasonTargetColor, spring)
            && accentTotal > 0
            && _world.VisibleSeasonAccentCount == 0;

        // 春 → 夏：4320 tick = 3 个月（12 天 × 360 tick），仍停在 09:00 晴天。
        _simHost.StepTicks(4320);
        _tint.RefreshNow();
        bool summerSwitched = envSim.Date.SeasonIndex == 1
            && _tint.SeasonIndex == 1
            && _world.SeasonIndex == 1
            && _tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, spring)
            && ColorsNear(_tint.SeasonTargetColor, summer);
        bool particlesSummer = envSim.Date.SeasonIndex == 1
            && _particles.SeasonIndex == 1
            && _particles.ConfiguredParticleCount == SeasonParticles.SummerCount
            && _particles.ActiveParticleCount == 0
            && !_particles.Visible
            && _particles.NodeCount == particleNodesAtStart;
        _tint.AdvanceSeasonTransition(WorldTint.SeasonTransitionSeconds * 0.5f);
        Color expectedMid = spring.Lerp(summer, 0.5f);
        bool summerMid = _tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, expectedMid, 0.015f);
        _tint.AdvanceSeasonTransition(WorldTint.SeasonTransitionSeconds * 0.5f + 0.01f);
        bool summerDone = !_tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, summer)
            && ColorsNear(_tint.SeasonTargetColor, summer);

        // 夏 → 秋：丰收季装饰从隐藏变可见，节点数不增；秋叶粒子可见。
        _simHost.StepTicks(4320);
        _tint.RefreshNow();
        bool autumnSwitched = envSim.Date.SeasonIndex == 2
            && _tint.SeasonIndex == 2
            && _world.SeasonIndex == 2
            && _tint.SeasonTransitionActive
            && _world.VisibleSeasonAccentCount == accentTotal;
        bool particlesAutumn = envSim.Date.SeasonIndex == 2
            && _particles.SeasonIndex == 2
            && _particles.ActiveParticleCount == SeasonParticles.AutumnCount
            && _particles.ActiveParticleCount > 0
            && _particles.Visible
            && _particles.NodeCount == particleNodesAtStart;
        bool decorStable = _world.DecorNodeCount == decorNodesAtStart;
        _tint.AdvanceSeasonTransition(WorldTint.SeasonTransitionSeconds + 0.01f);
        bool autumnDone = !_tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, autumn)
            && ColorsNear(_tint.SeasonTargetColor, autumn);

        // 秋 → 冬：秋季装饰隐藏，冬淡目标色落定；飘雪粒子可见。
        _simHost.StepTicks(4320);
        _tint.RefreshNow();
        bool winterSwitched = envSim.Date.SeasonIndex == 3
            && _tint.SeasonIndex == 3
            && _world.SeasonIndex == 3
            && _tint.SeasonTransitionActive
            && _world.VisibleSeasonAccentCount == 0;
        bool particlesWinter = envSim.Date.SeasonIndex == 3
            && _particles.SeasonIndex == 3
            && _particles.ActiveParticleCount == SeasonParticles.WinterCount
            && _particles.ActiveParticleCount > 0
            && _particles.Visible
            && _particles.NodeCount == particleNodesAtStart;
        _tint.AdvanceSeasonTransition(WorldTint.SeasonTransitionSeconds + 0.01f);
        bool winterDone = !_tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, winter)
            && ColorsNear(_tint.SeasonTargetColor, winter);

        // 减少动效：冬 → 春切换直接落终态，不进入过渡帧；粒子隐藏且时间不推进。
        UiMotion.ReducedMotion = true;
        _simHost.StepTicks(4320);
        _tint.RefreshNow();
        bool reducedSnap = envSim.Date.SeasonIndex == 0
            && _tint.SeasonIndex == 0
            && _world.SeasonIndex == 0
            && !_tint.SeasonTransitionActive
            && ColorsNear(_tint.Color, spring)
            && _world.VisibleSeasonAccentCount == 0;
        bool particlesReduced = envSim.Date.SeasonIndex == 0
            && _particles.SeasonIndex == 0
            && !_particles.Visible
            && _particles.ActiveParticleCount == 0
            && _particles.IsMotionSuppressed
            && _particles.NodeCount == particleNodesAtStart;
        float reducedTimeBefore = _particles.ParticleTime;
        _particles.AdvanceFx(0.5f);
        particlesReduced &= Mathf.Abs(_particles.ParticleTime - reducedTimeBefore) < 0.0001f;
        UiMotion.ReducedMotion = false;
        _particles.RefreshMotionState();
        bool particlesRestored = _particles.Visible
            && _particles.ActiveParticleCount == SeasonParticles.SpringCount;

        // 雨天湿润：09:00 晴 → 19:00 雨（未入夜）湿润度 1 → 次日 00:00 晴后 2s 淡出。
        _atmosphere.RefreshNow(snapWetness: true);
        bool dryOk = !_atmosphere.IsRainingNow
            && _atmosphere.Wetness <= 0.001f
            && !_tint.IsRainNow;
        StepToHour(envSim, 19);
        _tint.RefreshNow();
        _atmosphere.RefreshNow();
        bool rainStarted = envSim.Date.Hour == 19
            && _atmosphere.IsRainingNow
            && Mathf.Abs(_atmosphere.Wetness - 1f) < 0.001f
            && _tint.IsRainNow
            && !_tint.IsNightNow;
        bool splashRain = _rainSplash.IsRainingNow
            && _rainSplash.Visible
            && _rainSplash.ConfiguredSplashCount == RainSplashFx.RainCount
            && _rainSplash.ActiveSplashCount == _rainSplash.ConfiguredSplashCount
            && RainSplashFx.RainCount > 0
            && RainSplashFx.RainCount <= _rainSplash.SplashCapacity
            && _rainSplash.NodeCount == splashNodesAtStart;
        float splashTimeBefore = _rainSplash.FxTime;
        int splashTreeNodesBefore = GetTree().GetNodeCount();
        _rainSplash.AdvanceFx(0.25f);
        bool splashAdvance = Mathf.Abs(_rainSplash.FxTime - (splashTimeBefore + 0.25f)) < 0.001f
            && _rainSplash.ActiveSplashCount == RainSplashFx.RainCount
            && _rainSplash.NodeCount == splashNodesAtStart
            && _rainSplash.GetChildCount() == 0
            && GetTree().GetNodeCount() == splashTreeNodesBefore;

        UiMotion.ReducedMotion = true;
        _rainSplash.RefreshMotionState();
        float splashReducedTime = _rainSplash.FxTime;
        _rainSplash.AdvanceFx(0.5f);
        bool splashReduced = _rainSplash.IsMotionSuppressed
            && !_rainSplash.Visible
            && _rainSplash.ActiveSplashCount == 0
            && _rainSplash.ConfiguredSplashCount == RainSplashFx.RainCount
            && Mathf.Abs(_rainSplash.FxTime - splashReducedTime) < 0.0001f;
        UiMotion.ReducedMotion = false;
        _rainSplash.RefreshMotionState();
        bool splashRestored = !_rainSplash.IsMotionSuppressed
            && _rainSplash.Visible
            && _rainSplash.ActiveSplashCount == _rainSplash.ConfiguredSplashCount
            && _rainSplash.ActiveSplashCount == RainSplashFx.RainCount;

        _rainSplash.FreezeForShot(0.28f);
        float splashFrozenTime = _rainSplash.FxTime;
        _rainSplash.AdvanceFx(0.5f);
        bool splashFrozen = _rainSplash.IsFrozen
            && Mathf.Abs(splashFrozenTime - 0.28f) < 0.0001f
            && Mathf.Abs(_rainSplash.FxTime - splashFrozenTime) < 0.0001f
            && _rainSplash.Visible
            && _rainSplash.ActiveSplashCount == RainSplashFx.RainCount
            && _rainSplash.NodeCount == splashNodesAtStart;

        _atmosphere.AdvanceFx(0.5f);
        bool rainHeld = Mathf.Abs(_atmosphere.Wetness - 1f) < 0.001f;
        _simHost.StepTicks(75);
        _tint.RefreshNow();
        _atmosphere.RefreshNow();
        bool rainStopped = !_atmosphere.IsRainingNow
            && !_tint.IsRainNow
            && envSim.Date.Hour == 0
            && Mathf.Abs(_atmosphere.Wetness - 1f) < 0.001f;
        bool splashStopped = !_rainSplash.IsRainingNow
            && !_rainSplash.Visible
            && _rainSplash.ConfiguredSplashCount == 0
            && _rainSplash.ActiveSplashCount == 0
            && _rainSplash.NodeCount == splashNodesAtStart;
        _atmosphere.AdvanceFx(1.0f);
        float wetAfterOne = _atmosphere.Wetness;
        _atmosphere.AdvanceFx(1.0f);
        float wetAfterTwo = _atmosphere.Wetness;
        _atmosphere.AdvanceFx(0.5f);
        float wetAfterExtra = _atmosphere.Wetness;
        bool fadeOk = Mathf.Abs(wetAfterOne - 0.5f) < 0.03f
            && wetAfterTwo <= 0.001f
            && wetAfterExtra <= 0.001f;

        bool waterOk = _world.WaterCellCount == 6
            && _world.WaterShoreEdgeCount > 0
            && _world.WaterRippleCount == _world.WaterCellCount * 2
            && _world.WaterFxNodeCount == 1
            && !_world.WaterFxAnimated;

        bool transitionOk = summerSwitched && summerMid && summerDone
            && autumnSwitched && decorStable && autumnDone
            && winterSwitched && winterDone && reducedSnap;
        bool rainOk = dryOk && rainStarted && rainHeld && rainStopped && fadeOk;
        bool particlesOk = particlesSpring && particleAdvanceOk
            && particlesSummer && particlesAutumn && particlesWinter
            && particlesReduced && particlesRestored
            && particleNodesAtStart == 1;
        bool splashOk = splashDry && splashRain && splashAdvance
            && splashReduced && splashRestored && splashFrozen && splashStopped;
        bool ok = paletteOk && springOk && transitionOk && rainOk && waterOk
            && particlesOk && splashOk;

        UiMotion.ReducedMotion = previousReduced;

        detail = "environment: paletteOk=" + paletteOk
            + " springOk=" + springOk
            + " accentTotal=" + accentTotal
            + " summer=" + summerSwitched + "/" + summerMid + "/" + summerDone
            + " autumn=" + autumnSwitched + "/" + autumnDone + " decorStable=" + decorStable
            + " winter=" + winterSwitched + "/" + winterDone
            + " reducedSnap=" + reducedSnap
            + " transitionOk=" + transitionOk + "\n"
            + "seasonParticles: spring=" + particlesSpring
            + " advance=" + particleAdvanceOk
            + " summer=" + particlesSummer
            + " autumn=" + particlesAutumn
            + " winter=" + particlesWinter
            + " reduced=" + particlesReduced
            + " restored=" + particlesRestored
            + " nodes=" + particleNodesAtStart
            + " counts=" + SeasonParticles.SpringCount + "/" + SeasonParticles.SummerCount
            + "/" + SeasonParticles.AutumnCount + "/" + SeasonParticles.WinterCount
            + " cap=" + SeasonParticles.MaxParticles
            + " particlesOk=" + particlesOk + "\n"
            + "weatherFx: dry=" + dryOk + " rain=" + rainStarted + " held=" + rainHeld
            + " stopped=" + rainStopped
            + " wet=" + wetAfterOne.ToString("0.00") + "->"
            + wetAfterTwo.ToString("0.00") + "->" + wetAfterExtra.ToString("0.00")
            + " fadeOk=" + fadeOk + " rainOk=" + rainOk + "\n"
            + "waterFx: cells=" + _world.WaterCellCount
            + " edges=" + _world.WaterShoreEdgeCount
            + " ripples=" + _world.WaterRippleCount
            + " nodes=" + _world.WaterFxNodeCount
            + " animated=" + _world.WaterFxAnimated
            + " waterOk=" + waterOk + " ok=" + ok + "\n"
            + "rainSplash: dry=" + splashDry
            + " rain=" + splashRain
            + " advance=" + splashAdvance
            + " reduced=" + splashReduced
            + " restored=" + splashRestored
            + " frozen=" + splashFrozen
            + " stopped=" + splashStopped
            + " t=" + splashFrozenTime.ToString("0.00")
            + " nodes=" + splashNodesAtStart
            + " cap=" + _rainSplash.SplashCapacity
            + " count=" + RainSplashFx.RainCount
            + " ok=" + splashOk + "\n";
        return ok;
    }

    private static bool ColorsNear(Color a, Color b, float tolerance = 0.002f)
    {
        return Mathf.Abs(a.R - b.R) <= tolerance
            && Mathf.Abs(a.G - b.G) <= tolerance
            && Mathf.Abs(a.B - b.B) <= tolerance;
    }

    private static bool ColorsDiffer(Color a, Color b)
    {
        return Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B) >= 0.08f;
    }
}
