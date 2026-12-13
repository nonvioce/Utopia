using System;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// mod features 自测：dev 扫描 → 白名单加载 → 失败隔离 → 面板可开合。
    /// 使用独立的 user://mods_smoke，不触碰正常 user://mods。
    /// </summary>
    private bool RunModSmokeSafe(out string report)
    {
        try
        {
            return RunModSmoke(_simHost.Simulation, out report);
        }
        catch (Exception exception)
        {
            report = "mods: exception=" + exception.Message + "\n";
            return false;
        }
    }

    private bool RunModSmoke(ISimulation sim, out string report)
    {
        IReadOnlyList<ModInfo> mods = sim.Content.Mods;
        bool goodLoaded = false;
        bool typesLoaded = false;
        bool badAbsent = true;
        for (int i = 0; i < mods.Count; i++)
        {
            string id = mods[i].Id;
            goodLoaded |= id == "smoke_good";
            typesLoaded |= id == "smoke_types";
            badAbsent &= id != "smoke_bad";
        }

        bool contentOk = mods.Count == 2 && goodLoaded && typesLoaded && badAbsent;

        bool isolatedLogged = false;
        for (int i = 0; i < _modLog.Count; i++)
        {
            isolatedLogged |= _modLog[i].Contains("smoke_bad", StringComparison.Ordinal);
        }

        bool countersOk = _mods.ModCount == 2
            && _mods.FeatureCount == 3
            && _mods.LoadedCount == 1
            && _mods.SkippedCount == 1
            && _mods.FailedCount == 1
            && _mods.ScriptNodeCount == 1;

        bool scriptReady = false;
        bool configOk = false;
        if (_mods.ScriptNodeCount == 1)
        {
            Node node = _mods.ScriptNodeAt(0);
            scriptReady = node.HasMeta(ModFeatureHost.ReadyMeta)
                && node.GetMeta(ModFeatureHost.ReadyMeta).AsBool();
            string rawConfig = node.GetMeta("mod_config_json").AsString();
            configOk = node.HasMeta("mod_feature_config_ok")
                && node.GetMeta("mod_feature_config_ok").AsBool()
                && rawConfig.Contains("\"hello\"", StringComparison.Ordinal)
                && rawConfig.Contains("\"world\"", StringComparison.Ordinal)
                && node.GetMeta("mod_id").AsString() == "smoke_good"
                && node.GetMeta("mod_feature_id").AsString() == "hello";
        }

        bool statusesOk = false;
        bool sawLoaded = false;
        bool sawSkipped = false;
        bool sawFailed = false;
        bool sawIsolated = false;
        for (int i = 0; i < _mods.Entries.Count; i++)
        {
            ModFeatureHost.ModEntry entry = _mods.Entries[i];
            sawLoaded |= entry.Status == "已加载";
            sawSkipped |= entry.Status == "跳过";
            sawFailed |= entry.Status == "失败";
            sawIsolated |= entry.Status == "隔离";
        }

        statusesOk = sawLoaded && sawSkipped && sawFailed && sawIsolated;

        _hud.OpenMods();
        bool panelOpen = _hud.ModsOpen;
        int rows = _hud.ModsRowCount;
        string summary = _hud.ModsSummaryText;
        bool summaryOk = summary.Contains("Mod 2", StringComparison.Ordinal)
            && summary.Contains("已加载 1", StringComparison.Ordinal)
            && summary.Contains("失败 1", StringComparison.Ordinal);
        _hud.CloseMods();
        bool panelClosed = !_hud.ModsOpen;
        bool panelOk = panelOpen && rows >= 5 && summaryOk && panelClosed;

        bool allOk = contentOk && isolatedLogged && countersOk && scriptReady
            && configOk && statusesOk && panelOk;
        report = "mods: content=" + mods.Count
            + " ids=" + ModIds(mods)
            + " contentOk=" + contentOk
            + " modLog=" + _modLog.Count
            + " isolatedLogged=" + isolatedLogged + "\n"
            + "modFeatures: mods=" + _mods.ModCount
            + " features=" + _mods.FeatureCount
            + " loaded=" + _mods.LoadedCount
            + " skipped=" + _mods.SkippedCount
            + " failed=" + _mods.FailedCount
            + " scripts=" + _mods.ScriptNodeCount
            + " countersOk=" + countersOk + "\n"
            + "modScript: ready=" + scriptReady
            + " configOk=" + configOk
            + " statusesOk=" + statusesOk + "\n"
            + "modPanel: open=" + panelOpen + " rows=" + rows
            + " summaryOk=" + summaryOk + " closed=" + panelClosed
            + " panelOk=" + panelOk + " allOk=" + allOk + "\n";
        return allOk;
    }

    private static string ModIds(IReadOnlyList<ModInfo> mods)
    {
        if (mods.Count == 0)
        {
            return "-";
        }

        var builder = new System.Text.StringBuilder();
        for (int i = 0; i < mods.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append(mods[i].Id);
        }

        return builder.ToString();
    }
}
