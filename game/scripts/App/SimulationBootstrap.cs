using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Funfun.Sim;
using Funfun.Sim.Content;
#if DEBUG
using Funfun.Game.DevSim;
#endif

namespace Funfun.Game.App;

/// <summary>
/// 模拟层入口装配。Debug 用 dev 假模拟器喂数据；Release 等待正式 Funfun.Sim 实现。
/// 正式实现交付后，只需要替换这里的工厂创建。
/// </summary>
public static class SimulationBootstrap
{
    public static bool TryCreate(
        bool stress,
        bool emptyLists,
        string? modsRoot,
        [NotNullWhen(true)] out IContent? content,
        out ISimulationFactory? factory,
        [NotNullWhen(true)] out ISimulation? simulation,
        out IReadOnlyList<string> modLog,
        out string error)
    {
#if DEBUG
        var devFactory = new DevSimulationFactory(stress, emptyLists);
        ContentLoadResult loaded = devFactory.LoadContent(new ContentLoadOptions("dev://builtin", modsRoot));
        if (!loaded.IsSuccess || loaded.Content is null)
        {
            content = null;
            factory = null;
            simulation = null;
            modLog = Array.Empty<string>();
            error = "dev 内容加载失败。";
            return false;
        }

        content = loaded.Content;
        factory = devFactory;
        modLog = loaded.ModLog;
        simulation = devFactory.CreateNew(content, new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        error = string.Empty;
        return true;
#else
        content = null;
        factory = null;
        simulation = null;
        modLog = Array.Empty<string>();
        error = "正式模拟层 Funfun.Sim 尚未交付；Release 构建不注入 dev 假数据。";
        return false;
#endif
    }
}
