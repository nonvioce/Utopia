using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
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
    /// <summary>
    /// 第 37 批 smoke：天气/季节详情浮层（本周/下周/当季作物与开合链路）。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunWeatherDetailSmoke(ISimulation sim, out string report)
    {
        // —— 天气/季节详情（第 37 批）——
        // 浮层展示必须与 Calendar/WeatherWeeks/WeatherState 逐项一致；
        // 只读内容与规则，不改天气状态。
        bool weatherEntryClickable = _hud.WeatherEntryClickable;
        _hud.PressWeatherEntry();
        bool weatherOpen = _hud.WeatherDetailOpen;
        GameDate weatherDate = sim.Date;
        IReadOnlyList<SeasonDef> weatherSeasons = sim.Content.Calendar.Seasons;
        string seasonExpected = weatherDate.SeasonIndex >= 0
            && weatherDate.SeasonIndex < weatherSeasons.Count
            ? weatherSeasons[weatherDate.SeasonIndex].Name
            : "--";
        string weatherSeasonText = _hud.WeatherSeasonText;
        string weatherWeekText = _hud.WeatherThisWeekText;
        string weatherNextText = _hud.WeatherNextWeekText;

        string currentWeatherName = "未知";
        if (sim.World.TryFirst<WeatherState>(out EntityId weatherEntity))
        {
            int weatherHandle = sim.World.Get<WeatherState>(weatherEntity).WeatherHandle;
            if (weatherHandle >= 0 && sim.Content.Weathers.Contains(weatherHandle))
            {
                WeatherDef weatherDefinition = sim.Content.Weathers[weatherHandle];
                currentWeatherName = string.IsNullOrEmpty(weatherDefinition.Name)
                    ? weatherDefinition.Id
                    : weatherDefinition.Name;
            }
        }

        bool weatherWeekOk;
        if (sim.Content.TryGetWeatherWeek(
                weatherDate.Month,
                weatherDate.WeekOfMonth,
                out WeatherWeekDef? currentWeek)
            && currentWeek is not null)
        {
            string weekName = string.IsNullOrEmpty(currentWeek.Name)
                ? currentWeek.Weather
                : currentWeek.Name;
            weatherWeekOk = weatherWeekText.Contains(weekName, StringComparison.Ordinal)
                && (!currentWeek.Disaster
                    || weatherWeekText.Contains("灾害周", StringComparison.Ordinal));
        }
        else
        {
            weatherWeekOk = weatherWeekText.Contains("本周天气", StringComparison.Ordinal)
                && weatherWeekText.Contains(currentWeatherName, StringComparison.Ordinal);
        }

        int nextMonth = weatherDate.Month;
        int nextWeek = weatherDate.WeekOfMonth + 1;
        if (nextWeek >= sim.Rules.Calendar.WeeksPerMonth)
        {
            nextWeek = 0;
            nextMonth = (nextMonth + 1) % sim.Rules.Calendar.MonthsPerYear;
        }

        bool weatherNextOk;
        if (sim.Content.TryGetWeatherWeek(nextMonth, nextWeek, out WeatherWeekDef? nextDef)
            && nextDef is not null)
        {
            string nextName = string.IsNullOrEmpty(nextDef.Name) ? nextDef.Weather : nextDef.Name;
            weatherNextOk = weatherNextText.Contains("下周", StringComparison.Ordinal)
                && weatherNextText.Contains(nextName, StringComparison.Ordinal);
        }
        else if (sim.Content.Calendar.HourlyWeather.Count == 0)
        {
            weatherNextOk = weatherNextText.Contains("未配置", StringComparison.Ordinal);
        }
        else
        {
            weatherNextOk = weatherNextText.Contains("下周", StringComparison.Ordinal);
            var expectedWeatherNames = new HashSet<string>();
            for (int hour = 0; hour < sim.Content.Calendar.HourlyWeather.Count; hour++)
            {
                string id = sim.Content.Calendar.HourlyWeather[hour];
                expectedWeatherNames.Add(
                    sim.Content.Weathers.TryGet(id, out WeatherDef? hourlyDef, out _)
                        && hourlyDef is not null
                        && !string.IsNullOrEmpty(hourlyDef.Name)
                        ? hourlyDef.Name
                        : id);
            }

            foreach (string name in expectedWeatherNames)
            {
                weatherNextOk &= weatherNextText.Contains(name, StringComparison.Ordinal);
            }
        }

        int expectedSeasonCrops = 0;
        bool weatherCropsOk = true;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            if (!sim.Rules.Crops.IsPlantable(handle, weatherDate.SeasonIndex))
            {
                continue;
            }

            weatherCropsOk &= expectedSeasonCrops < _hud.WeatherCropCount
                && _hud.WeatherCropText(expectedSeasonCrops)
                    .Contains(sim.Content.Crops[handle].Name, StringComparison.Ordinal);
            expectedSeasonCrops++;
        }

        weatherCropsOk &= _hud.WeatherCropCount == expectedSeasonCrops
            && expectedSeasonCrops > 0;
        bool weatherSeasonOk = weatherSeasonText.Contains(seasonExpected, StringComparison.Ordinal);
        _hud.PressWeatherEntry();
        bool weatherClosed = !_hud.WeatherDetailOpen;
        _hud.OpenWeatherDetail();
        bool weatherApiOpen = _hud.WeatherDetailOpen;
        _hud.CloseWeatherDetail();
        bool weatherAllOk = weatherEntryClickable
            && weatherOpen
            && weatherSeasonOk
            && weatherWeekOk
            && weatherNextOk
            && weatherCropsOk
            && weatherClosed
            && weatherApiOpen
            && !_hud.WeatherDetailOpen;

        report = "weather: entry=" + weatherEntryClickable + " open=" + weatherOpen
            + " close=" + weatherClosed + " api=" + weatherApiOpen + "\n"
            + "weatherData: season=[" + weatherSeasonText + "]"
            + " week=[" + weatherWeekText + "]"
            + " next=[" + weatherNextText + "]"
            + " crops=" + _hud.WeatherCropCount + "/" + expectedSeasonCrops
            + " seasonOk=" + weatherSeasonOk + " weekOk=" + weatherWeekOk
            + " nextOk=" + weatherNextOk + " cropsOk=" + weatherCropsOk
            + " allOk=" + weatherAllOk + "\n";
        return weatherAllOk;
    }
}
