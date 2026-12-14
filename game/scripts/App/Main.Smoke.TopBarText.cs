using System;
using System.Collections.Generic;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 57 批 smoke：顶栏极限文案兜底。
    /// 徽标 0 / 9 / 99 / 100 / 999 / 1000 / 99999 的显示文本必须按同一规则收口，
    /// 完整数字始终保留在 Tooltip；天气单行 1 字原样、2 字截首字，完整名进 Tooltip 且
    /// WeatherPanel 不受预览影响。所有预览只改显示，结束时从当前模拟恢复现场。
    /// </summary>
    private bool RunTopBarTextSmoke(out string detail)
    {
        int[] counts = { 0, 9, 99, 100, 999, 1000, 99999 };
        bool harvestOk = true;
        bool feedOk = true;
        var parts = new List<string>();
        foreach (int count in counts)
        {
            _hud.PreviewHarvestBadge(count);
            string expectedHarvestText = count > TopBarText.CompactCountLimit
                ? "收" + TopBarText.CompactOverflowText
                : "收" + count;
            string expectedHarvestTip = "待收获 " + count + " 块地";
            string harvestText = _hud.HarvestBadgeText;
            string harvestTip = _hud.HarvestBadgeTooltip;
            bool oneHarvest = harvestText == expectedHarvestText
                && harvestTip == expectedHarvestTip
                && harvestTip.Contains(count.ToString(), StringComparison.Ordinal);
            harvestOk &= oneHarvest;

            int heads = count * 2 + 1;
            _hud.PreviewFeedBadge(count, heads);
            string expectedFeedText = count > TopBarText.CompactCountLimit
                ? "喂" + TopBarText.CompactOverflowText
                : "喂" + count;
            string expectedFeedTip =
                "待喂食 " + count + " 种 · 共 " + heads + " 头饥饿动物";
            string feedText = _hud.FeedBadgeText;
            string feedTip = _hud.FeedBadgeTooltip;
            bool oneFeed = feedText == expectedFeedText
                && feedTip == expectedFeedTip
                && feedTip.Contains(count.ToString(), StringComparison.Ordinal)
                && feedTip.Contains(heads.ToString(), StringComparison.Ordinal);
            feedOk &= oneFeed;
            parts.Add(count + ":[" + harvestText + "|" + harvestTip + "]/["
                + feedText + "|" + feedTip + "]=" + (oneHarvest && oneFeed));
        }

        // 单字天气原样；2 字名单行只留首字，完整名进 Tooltip。
        _hud.PreviewWeatherName("雨");
        bool oneCharWeather = _hud.WeatherLabelText == "天气 雨"
            && _hud.WeatherChipTooltip == "天气 雨";
        string panelBefore = _hud.WeatherThisWeekText;
        _hud.PreviewWeatherName("多云");
        bool twoCharWeather = _hud.WeatherLabelText == "天气 多"
            && _hud.WeatherChipTooltip == "天气 多云";
        bool panelUntouched = _hud.WeatherThisWeekText == panelBefore;

        // 内容表里现有的每个天气名都走同一确定性规则，完整名不丢。
        ISimulation sim = _simHost.Simulation;
        bool contentWeatherOk = true;
        var weatherParts = new List<string>();
        for (int handle = 0; handle < sim.Content.Weathers.Count; handle++)
        {
            string name = sim.Content.Weathers[handle].Name;
            _hud.PreviewWeatherName(name);
            string expectedLabel = "天气 " + TopBarText.WeatherInline(name);
            string expectedTip = "天气 " + name;
            bool one = _hud.WeatherLabelText == expectedLabel
                && _hud.WeatherChipTooltip == expectedTip;
            contentWeatherOk &= one;
            weatherParts.Add(name + ":[" + _hud.WeatherLabelText + "|"
                + _hud.WeatherChipTooltip + "]=" + one);
        }

        string? actualWeather = null;
        if (sim.World.TryFirst<WeatherState>(out EntityId weather))
        {
            int handle = sim.World.Get<WeatherState>(weather).WeatherHandle;
            if (handle >= 0 && sim.Content.Weathers.Contains(handle))
            {
                actualWeather = sim.Content.Weathers[handle].Name;
            }
        }

        bool panelFullName = actualWeather is null
            || panelBefore.Contains(actualWeather, StringComparison.Ordinal);
        _hud.RefreshWeather();
        string restoredLabel = _hud.WeatherLabelText;
        string restoredTip = _hud.WeatherChipTooltip;
        bool weatherRestored = restoredLabel == "天气 " + TopBarText.WeatherInline(actualWeather)
            && restoredTip == TopBarText.WeatherTooltip(actualWeather);

        // 恢复徽标到真实世界计数，别把预览态留给后续截图 / uiaudit。
        _hud.RefreshHarvestBadge();
        _hud.RefreshFeedBadge();

        bool ok = harvestOk && feedOk && oneCharWeather && twoCharWeather
            && panelUntouched && contentWeatherOk && panelFullName && weatherRestored;
        detail = "topBarText: harvestOk=" + harvestOk
            + " feedOk=" + feedOk
            + " counts=[" + string.Join(", ", parts) + "]\n"
            + "topBarWeather: oneChar=" + oneCharWeather
            + " twoChar=" + twoCharWeather
            + " label=[" + restoredLabel + "] tip=[" + restoredTip + "]"
            + " content=[" + string.Join(", ", weatherParts) + "]"
            + " panelUntouched=" + panelUntouched
            + " panelFullName=" + panelFullName
            + " restored=" + weatherRestored
            + " allOk=" + ok + "\n";
        return ok;
    }
}
