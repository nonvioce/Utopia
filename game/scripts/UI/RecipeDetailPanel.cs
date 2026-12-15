using System.Collections.Generic;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 加工/组合配方详情浮层：只读配方定义与 Validate 结果，文案全部来自 RecipeDetailText；
/// 面板只负责节点重建与单行显示，不改模拟状态。
/// </summary>
public partial class RecipeDetailPanel : PanelContainer
{
    /// <summary>浮层宽度（设计像素）；高度由场景固定 420，内容超出走滚动。</summary>
    public const float PanelWidth = 760f;

    private const float LabelColumnWidth = 150f;

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private readonly List<RecipeDetailText.DetailRow> _rows = new();
    private Label _title = null!;
    private Label _kind = null!;
    private Button _closeButton = null!;
    private VBoxContainer _body = null!;

    public bool IsOpen => Visible;

    public string TitleText => _title.Text;

    public string KindText => _kind.Text;

    public int RowCount => _rows.Count;

    public string RowTextAt(int index) =>
        index >= 0 && index < _rows.Count
            ? _rows[index].Label + " " + _rows[index].Value
            : string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("RecipeDetailVBox/RecipeDetailHeader/RecipeDetailTitle");
        _kind = GetNode<Label>("RecipeDetailVBox/RecipeDetailHeader/RecipeDetailKind");
        _closeButton = GetNode<Button>(
            "RecipeDetailVBox/RecipeDetailHeader/RecipeDetailCloseButton");
        _body = GetNode<VBoxContainer>(
            "RecipeDetailVBox/RecipeDetailScroll/RecipeDetailBody");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    /// <summary>HUD 主题统一入口：只设字号/颜色与换行，不引入新字体。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_kind, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
    }

    public void Show(
        string title,
        string kind,
        IReadOnlyList<RecipeDetailText.DetailRow> rows)
    {
        _title.Text = title ?? string.Empty;
        _kind.Text = kind ?? string.Empty;
        RebuildBody(rows);
        Reveal();
    }

    /// <summary>隐藏浮层；淡出与遮罩由 Hud 的浮层编排同步收口。</summary>
    public new void Hide()
    {
        Modulate = Colors.White;
        Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressClose() => _closeButton.EmitSignal(BaseButton.SignalName.Pressed);

    private void Reveal()
    {
        Visible = true;
        Modulate = Colors.White;
    }

    private void RebuildBody(IReadOnlyList<RecipeDetailText.DetailRow> rows)
    {
        foreach (Node child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            _rows.Add(rows[i]);
            AddRow(rows[i]);
        }
    }

    private void AddRow(RecipeDetailText.DetailRow row)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 12);

        var name = new Label
        {
            Text = row.Label,
            CustomMinimumSize = new Vector2(LabelColumnWidth, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
        UiStyles.ApplyEllipsis(name);

        var value = new Label
        {
            Text = row.Value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(value, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(value);

        line.AddChild(name);
        line.AddChild(value);
        _body.AddChild(line);
    }
}
