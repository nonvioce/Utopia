using System.Collections.Generic;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 图鉴条目详情浮层：只读 BibleDef / BibleEntry.Count 与 CropDef，
/// 作物行只做显示格式化（GrowTicks → 天/小时换算也只在表现层做），
/// 发现判定与累计次数全部来自模拟层，面板不自行推导。
/// </summary>
public partial class BibleDetailPanel : PanelContainer
{
    /// <summary>浮层宽度（设计像素）；高度由场景固定 420，内容超出走滚动。</summary>
    public const float PanelWidth = 760f;

    private const float FadeSeconds = 0.12f;

    // 复用 HUD 正文金与说明灰，不引入新配色。
    private static readonly Color TextColor = new(0.97f, 0.91f, 0.79f);
    private static readonly Color MutedColor = new(0.85f, 0.82f, 0.74f);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private readonly List<Label> _bodyRows = new();
    private Label _title = null!;
    private Label _kind = null!;
    private Label _count = null!;
    private Button _closeButton = null!;
    private VBoxContainer _body = null!;
    private Tween? _tween;

    public bool IsOpen => Visible;

    public string TitleText => _title.Text;

    public string KindText => _kind.Text;

    public string CountText => _count.Text;

    public int BodyRowCount => _bodyRows.Count;

    public string BodyTextAt(int index) =>
        index >= 0 && index < _bodyRows.Count ? _bodyRows[index].Text : string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("BibleDetailVBox/BibleDetailHeader/BibleDetailTitle");
        _kind = GetNode<Label>("BibleDetailVBox/BibleDetailHeader/BibleDetailKind");
        _closeButton = GetNode<Button>("BibleDetailVBox/BibleDetailHeader/BibleDetailCloseButton");
        _body = GetNode<VBoxContainer>("BibleDetailVBox/BibleDetailScroll/BibleDetailBody");
        _count = GetNode<Label>("BibleDetailVBox/BibleDetailCount");
        Modulate = new Color(1f, 1f, 1f, 0f);
        // 尺寸在 tscn 里固定为 760×420，缩放锚点直接用常量，避免首帧 Size 为 0。
        PivotOffset = new Vector2(PanelWidth, 420f) * 0.5f;
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    /// <summary>HUD 主题统一入口：只设字号/颜色与换行，不引入新字体。</summary>
    public void ApplyStyles()
    {
        _title.AddThemeColorOverride("font_color", TextColor);
        _title.AddThemeFontSizeOverride("font_size", 32);
        _kind.AddThemeColorOverride("font_color", TextColor);
        _kind.AddThemeFontSizeOverride("font_size", 26);
        _count.AddThemeColorOverride("font_color", MutedColor);
        _count.AddThemeFontSizeOverride("font_size", 22);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);
    }

    /// <summary>
    /// 显示条目详情：标题/类别/累计次数取内容与状态；正文只做文案组装。
    /// 作物条目显示关联作物与生长数值，其余条目只显示「暂无更多资料」，不编数值。
    /// </summary>
    public void Show(
        BibleDef definition,
        CropDef? crop,
        int discoveredCount,
        int ticksPerDay,
        int ticksPerHour)
    {
        bool animate = !Visible;
        _title.Text = definition.Name ?? string.Empty;
        _kind.Text = KindName(definition.Kind);
        _count.Text = "累计发现：" + discoveredCount + " 次";
        RebuildBody(BuildLines(definition, crop, ticksPerDay, ticksPerHour));

        if (!animate)
        {
            return;
        }

        Visible = true;
        Modulate = new Color(1f, 1f, 1f, 0f);
        Scale = new Vector2(0.98f, 0.98f);
        _tween?.Kill();
        _tween = CreateTween();
        _tween.SetParallel(true);
        _tween.TweenProperty(this, "modulate:a", 1f, FadeSeconds);
        _tween.TweenProperty(this, "scale", Vector2.One, FadeSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>隐藏浮层；遮罩由 Hud 同步隐藏，下次 Show 重新播入场动画。</summary>
    public new void Hide()
    {
        _tween?.Kill();
        _tween = null;
        Scale = Vector2.One;
        Modulate = new Color(1f, 1f, 1f, 0f);
        Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressClose() => _closeButton.EmitSignal(BaseButton.SignalName.Pressed);

    private static IReadOnlyList<string> BuildLines(
        BibleDef definition,
        CropDef? crop,
        int ticksPerDay,
        int ticksPerHour)
    {
        var lines = new List<string>();
        if (definition.Kind != "crop")
        {
            lines.Add("暂无更多资料");
            return lines;
        }

        // 关联优先查作物表；查不到时原样显示 Target，不猜测名称。
        lines.Add("关联：" + (crop is not null ? crop.Name : definition.Target));
        if (crop is null)
        {
            return lines;
        }

        lines.Add("可播种：" + (crop.Plantable ? "是" : "否"));
        lines.Add("生长时长：" + FormatDuration(crop.GrowTicks, ticksPerDay, ticksPerHour));
        lines.Add("每次产出：" + crop.YieldUnits + " 单位");
        lines.Add("可收获次数：" + crop.MaxHarvests);
        lines.Add("每单位售价：" + crop.SellPrice + " 金");
        lines.Add("种子成本：" + crop.SeedCost + " 金");
        lines.Add("适宜水分：" + crop.WaterRangeMin + "–" + crop.WaterRangeMax);
        return lines;
    }

    /// <summary>tick → 「X 天 Y 小时」只用于显示；用日历给的一日/一小时 tick 数换算。</summary>
    private static string FormatDuration(long growTicks, int ticksPerDay, int ticksPerHour)
    {
        int dayTicks = ticksPerDay > 0 ? ticksPerDay : 1;
        int hourTicks = ticksPerHour > 0 ? ticksPerHour : dayTicks;
        long days = growTicks / dayTicks;
        long hours = growTicks % dayTicks / hourTicks;
        return days + " 天 " + hours + " 小时";
    }

    /// <summary>类别文案：作物条目显示「作物」，其余原样输出，不翻译不猜测。</summary>
    private static string KindName(string kind) => kind == "crop" ? "作物" : kind;

    private void RebuildBody(IReadOnlyList<string> lines)
    {
        foreach (Label row in _bodyRows)
        {
            _body.RemoveChild(row);
            row.QueueFree();
        }

        _bodyRows.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            AddBodyRow(lines[i]);
        }
    }

    private void AddBodyRow(string text)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", TextColor);
        _body.AddChild(label);
        _bodyRows.Add(label);
    }
}
