using System.Collections.Generic;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 技能详情浮层：只显示 SkillDef 的名称/稀有度/说明/效果与规则给出的售价，
/// 不判断买得起或已拥有，也不把效果数值二次换算成业务规则。
/// </summary>
public partial class SkillDetailPanel : PanelContainer
{
    /// <summary>浮层宽度（设计像素）；高度由场景固定 420，内容超出走滚动。</summary>
    public const float PanelWidth = 760f;

    private const float FadeSeconds = 0.12f;

    // 复用 HUD 正文金与说明灰，不引入新配色。
    private static readonly Color TextColor = new(0.97f, 0.91f, 0.79f);
    private static readonly Color MutedColor = new(0.85f, 0.82f, 0.74f);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private readonly List<Label> _effectRows = new();
    private Label _title = null!;
    private Label _rarity = null!;
    private Label _price = null!;
    private Label _description = null!;
    private Button _closeButton = null!;
    private VBoxContainer _body = null!;
    private Tween? _tween;

    public bool IsOpen => Visible;

    public string TitleText => _title.Text;

    public string RarityText => _rarity.Text;

    public string PriceText => _price.Text;

    /// <summary>效果行数；无效果时也有一行「（无附加效果）」。</summary>
    public int EffectRowCount => _effectRows.Count;

    public string EffectTextAt(int index) =>
        index >= 0 && index < _effectRows.Count ? _effectRows[index].Text : string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("DetailVBox/DetailHeader/DetailTitle");
        _rarity = GetNode<Label>("DetailVBox/DetailHeader/DetailRarity");
        _price = GetNode<Label>("DetailVBox/DetailHeader/DetailPrice");
        _closeButton = GetNode<Button>("DetailVBox/DetailHeader/DetailCloseButton");
        _body = GetNode<VBoxContainer>("DetailVBox/DetailScroll/DetailBody");
        _description = GetNode<Label>("DetailVBox/DetailScroll/DetailBody/DetailDescription");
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
        _rarity.AddThemeFontSizeOverride("font_size", 26);
        _price.AddThemeColorOverride("font_color", TextColor);
        _price.AddThemeFontSizeOverride("font_size", 26);
        _description.AddThemeColorOverride("font_color", MutedColor);
        _description.AddThemeFontSizeOverride("font_size", 22);
        _description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);
    }

    /// <summary>显示技能详情；首次打开 0.12 秒淡入 + 缩放，已可见时只刷新内容。</summary>
    public void Show(
        string name,
        SkillRarity rarity,
        long price,
        string description,
        IReadOnlyList<SkillEffectDef> effects)
    {
        bool animate = !Visible;
        _title.Text = name ?? string.Empty;
        _rarity.Text = RarityName(rarity);
        _rarity.AddThemeColorOverride("font_color", UiStyles.RarityColor(rarity));
        _price.Text = price + " 金";
        _description.Text = string.IsNullOrEmpty(description) ? "—" : description;
        RebuildEffects(effects);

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

    private void RebuildEffects(IReadOnlyList<SkillEffectDef> effects)
    {
        foreach (Label row in _effectRows)
        {
            _body.RemoveChild(row);
            row.QueueFree();
        }

        _effectRows.Clear();
        if (effects is null || effects.Count == 0)
        {
            AddEffectRow("（无附加效果）");
            return;
        }

        for (int i = 0; i < effects.Count; i++)
        {
            AddEffectRow(FormatEffect(effects[i]));
        }
    }

    private void AddEffectRow(string text)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", TextColor);
        _body.AddChild(label);
        _effectRows.Add(label);
    }

    /// <summary>效果文案只做显示格式化；未收录的枚举值原样输出，不翻译不猜测。</summary>
    private static string FormatEffect(SkillEffectDef effect) => effect.Type switch
    {
        SkillEffectType.YieldFlat => "收获产量 " + Signed(effect.Value) + " 单位",
        SkillEffectType.YieldBp => "产量加成 " + SignedPercent(effect.Value),
        SkillEffectType.SellBp => "售价加成 " + SignedPercent(effect.Value),
        SkillEffectType.WaterWindowBp => "浇水窗口 " + SignedPercent(effect.Value),
        SkillEffectType.ShopWeightBp => "商店权重 " + SignedPercent(effect.Value),
        SkillEffectType.GrowBp => "生长速度 " + SignedPercent(effect.Value),
        SkillEffectType.AutoWater => "自动浇水",
        SkillEffectType.AutoHarvest => "自动收获",
        SkillEffectType.ExtraPlot => "额外开垦 " + Signed(effect.Value) + " 块",
        _ => effect.Type.ToString(),
    };

    private static string Signed(int value) => value >= 0 ? "+" + value : value.ToString();

    /// <summary>万分比 → 百分比只用于显示（÷100），不参与任何规则计算。</summary>
    private static string SignedPercent(int value) =>
        (value / 100.0).ToString("+0.#;-0.#;0") + "%";

    private static string RarityName(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Common => "普通",
        SkillRarity.Rare => "稀有",
        SkillRarity.Legendary => "传说",
        _ => string.Empty,
    };
}
