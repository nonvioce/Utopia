using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 天气 / 季节详情浮层：展示本周天气、下周预告、当季作物与天气效果。
/// 只读 Content.Weathers / Calendar / WeatherWeeks、WeatherState 与
/// Rules.Crops.IsPlantable；不预测天气、不改状态、不重算生长或水分。
/// </summary>
public partial class WeatherPanel : Control
{
    private static readonly Color TextColor = new(0.97f, 0.91f, 0.79f);
    private static readonly Color MutedColor = new(0.78f, 0.74f, 0.66f);

    private Label _thisWeek = null!;
    private Label _nextWeek = null!;
    private Label _season = null!;
    private Label _cropsTitle = null!;
    private VBoxContainer _cropList = null!;
    private Label _hint = null!;
    private Button _closeButton = null!;
    private ColorRect _dim = null!;
    private SimHost? _host;

    public bool IsOpen => Visible;

    public string ThisWeekText => _thisWeek?.Text ?? string.Empty;

    public string NextWeekText => _nextWeek?.Text ?? string.Empty;

    public string SeasonText => _season?.Text ?? string.Empty;

    public string CropsTitle => _cropsTitle?.Text ?? string.Empty;

    public int CropCount => _cropList?.GetChildCount() ?? 0;

    public string CropTextAt(int index) =>
        index >= 0 && _cropList is not null && index < _cropList.GetChildCount()
            && _cropList.GetChild(index) is Label label
            ? label.Text
            : string.Empty;

    public override void _Ready()
    {
        _dim = GetNode<ColorRect>("WeatherDim");
        _thisWeek = GetNode<Label>("WeatherPanel/WeatherVBox/WeatherThisWeek");
        _nextWeek = GetNode<Label>("WeatherPanel/WeatherVBox/WeatherNextWeek");
        _season = GetNode<Label>("WeatherPanel/WeatherVBox/WeatherSeason");
        _cropsTitle = GetNode<Label>("WeatherPanel/WeatherVBox/WeatherCropsTitle");
        _cropList = GetNode<VBoxContainer>(
            "WeatherPanel/WeatherVBox/WeatherCropScroll/WeatherCropList");
        _hint = GetNode<Label>("WeatherPanel/WeatherVBox/WeatherHint");
        _closeButton = GetNode<Button>(
            "WeatherPanel/WeatherVBox/HeaderRow/WeatherCloseButton");
        _closeButton.Pressed += Close;
        _dim.GuiInput += OnBackdropInput;
        Visible = false;
    }

    /// <summary>HUD 主题统一入口：字号/颜色/换行与关闭按钮样式。</summary>
    public void ApplyStyles()
    {
        _thisWeek.AddThemeColorOverride("font_color", TextColor);
        _thisWeek.AddThemeFontSizeOverride("font_size", 26);
        _thisWeek.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nextWeek.AddThemeColorOverride("font_color", TextColor);
        _nextWeek.AddThemeFontSizeOverride("font_size", 24);
        _nextWeek.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _season.AddThemeColorOverride("font_color", TextColor);
        _season.AddThemeFontSizeOverride("font_size", 24);
        _cropsTitle.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
        _cropsTitle.AddThemeFontSizeOverride("font_size", 26);
        _hint.AddThemeColorOverride("font_color", MutedColor);
        _hint.AddThemeFontSizeOverride("font_size", 18);
        Control title = GetNode<Control>("WeatherPanel/WeatherVBox/HeaderRow/WeatherTitle");
        title.AddThemeColorOverride("font_color", TextColor);
        title.AddThemeFontSizeOverride("font_size", 32);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        Refresh();
    }

    public void Toggle()
    {
        if (Visible)
        {
            Close();
            return;
        }

        Open();
    }

    public void Open()
    {
        Refresh();
        Visible = true;
    }

    public void Close() => Visible = false;

    /// <summary>重新读取日期、天气与内容表；浮层没打开时也可安全调用。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        ISimulation sim = _host.Simulation;
        IContent content = sim.Content;
        GameDate date = sim.Date;
        int season = date.SeasonIndex;
        IReadOnlyList<SeasonDef> seasons = content.Calendar.Seasons;

        string seasonName = season >= 0 && season < seasons.Count
            ? seasons[season].Name
            : "--";
        _season.Text = "当前季节：" + seasonName
            + (season >= 0 && season < seasons.Count ? "（第 " + (season + 1) + " 季）" : string.Empty);

        WeatherDef? current = CurrentWeather(sim, out string currentName);
        if (content.TryGetWeatherWeek(date.Month, date.WeekOfMonth, out WeatherWeekDef? week)
            && week is not null)
        {
            _thisWeek.Text = "本周天气：" + WeekLabel(content, week)
                + "\n当前 " + currentName
                + (current is null ? string.Empty : EffectText(current));
        }
        else
        {
            _thisWeek.Text = "本周天气：" + currentName + "（无周硬表，按日历逐时天气）"
                + (current is null ? string.Empty : "\n" + EffectText(current));
        }

        int nextMonth = date.Month;
        int nextWeek = date.WeekOfMonth + 1;
        ICalendar calendar = sim.Rules.Calendar;
        if (nextWeek >= calendar.WeeksPerMonth)
        {
            nextWeek = 0;
            nextMonth = (nextMonth + 1) % calendar.MonthsPerYear;
        }

        string nextLabel = "下周（M" + (nextMonth + 1) + " W" + (nextWeek + 1) + "）：";
        _nextWeek.Text = content.TryGetWeatherWeek(nextMonth, nextWeek, out WeatherWeekDef? next)
            && next is not null
            ? nextLabel + WeekLabel(content, next)
            : nextLabel + HourlySummary(content);

        RebuildCrops(sim, season);
    }

    private void RebuildCrops(ISimulation sim, int season)
    {
        foreach (Node child in _cropList.GetChildren())
        {
            _cropList.RemoveChild(child);
            child.QueueFree();
        }

        IContentTable<CropDef> crops = sim.Content.Crops;
        ICropRules rules = sim.Rules.Crops;
        int count = 0;
        for (int handle = 0; handle < crops.Count; handle++)
        {
            CropDef definition = crops[handle];
            if (!rules.IsPlantable(handle, season))
            {
                continue;
            }

            string text = "· " + definition.Name;
            if (!string.IsNullOrEmpty(definition.RequiresResearch))
            {
                text += "（需研究）";
            }

            var row = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            row.AddThemeFontSizeOverride("font_size", 22);
            row.AddThemeColorOverride("font_color", TextColor);
            _cropList.AddChild(row);
            count++;
        }

        if (count == 0)
        {
            var empty = new Label
            {
                Text = "当前季节没有可种作物",
                MouseFilter = MouseFilterEnum.Ignore,
            };
            empty.AddThemeFontSizeOverride("font_size", 22);
            empty.AddThemeColorOverride("font_color", MutedColor);
            _cropList.AddChild(empty);
        }

        _cropsTitle.Text = "当季可种作物 " + count + " 种";
    }

    /// <summary>本周当前天气；只读 WeatherState，缺组件时返回「未知」。</summary>
    private static WeatherDef? CurrentWeather(ISimulation sim, out string name)
    {
        name = "未知";
        if (!sim.World.TryFirst<WeatherState>(out EntityId entity))
        {
            return null;
        }

        int handle = sim.World.Get<WeatherState>(entity).WeatherHandle;
        if (handle < 0 || !sim.Content.Weathers.Contains(handle))
        {
            return null;
        }

        WeatherDef definition = sim.Content.Weathers[handle];
        name = string.IsNullOrEmpty(definition.Name) ? definition.Id : definition.Name;
        return definition;
    }

    private static string WeekLabel(IContent content, WeatherWeekDef week)
    {
        string name = string.IsNullOrEmpty(week.Name) ? WeatherName(content, week.Weather) : week.Name;
        return name + (week.Disaster ? " · 灾害周" : string.Empty);
    }

    private static string WeatherName(IContent content, string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return "未配置";
        }

        return content.Weathers.TryGet(id, out WeatherDef? definition, out _)
            && definition is not null
            && !string.IsNullOrEmpty(definition.Name)
            ? definition.Name
            : id;
    }

    private static string EffectText(WeatherDef definition)
    {
        string text = "生长 " + (definition.GrowBp / 100.0).ToString("0.#") + "%"
            + " · 水分 " + (definition.WaterPoints >= 0 ? "+" : string.Empty)
            + definition.WaterPoints;
        return definition.Rain ? text + " · 雨天" : text;
    }

    /// <summary>
    /// 把 Calendar.HourlyWeather 的连续同 id 时段合并成一行摘要；
    /// 只是内容展示，不推断未来天气。
    /// </summary>
    private static string HourlySummary(IContent content)
    {
        IReadOnlyList<string> hourly = content.Calendar.HourlyWeather;
        if (hourly.Count == 0)
        {
            return "日历未配置逐时天气";
        }

        var text = new StringBuilder();
        int start = 0;
        for (int index = 1; index <= hourly.Count; index++)
        {
            bool boundary = index == hourly.Count || hourly[index] != hourly[start];
            if (!boundary)
            {
                continue;
            }

            if (text.Length > 0)
            {
                text.Append(" · ");
            }

            text.Append(start).Append('-').Append(index - 1).Append(" 时 ")
                .Append(WeatherName(content, hourly[start]));
            start = index;
        }

        return text.ToString();
    }

    private void OnBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            Close();
        }
    }
}
