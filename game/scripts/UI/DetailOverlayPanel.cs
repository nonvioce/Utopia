using System.Collections.Generic;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 详情浮层公共基类：标题/类别/关闭按钮 + 可滚动的「标签 值」行列表。
/// 各详情面板原先各自复制一份节点重建与关闭逻辑，现统一收回这里；
/// 子类只声明节点前缀与数据入口，不改模拟状态。
/// </summary>
public abstract partial class DetailOverlayPanel : PanelContainer
{
    /// <summary>浮层宽度（设计像素）；高度由场景固定 420，内容超出走滚动。</summary>
    public const float PanelWidth = 760f;

    private const float LabelColumnWidth = 150f;

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private readonly List<DetailRow> _rows = new();
    private Label _title = null!;
    private Label _kind = null!;
    private Button _closeButton = null!;
    private VBoxContainer _body = null!;

    /// <summary>节点名前缀：如 "Crop" 对应 CropDetailVBox/CropDetailHeader/...。</summary>
    protected abstract string NodePrefix { get; }

    /// <summary>首行按说明文本换行并顶端对齐（城镇/投资详情的「说明」行）。</summary>
    protected virtual bool WrapFirstRow => false;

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
        string prefix = NodePrefix + "Detail";
        _title = GetNode<Label>(prefix + "VBox/" + prefix + "Header/" + prefix + "Title");
        _kind = GetNode<Label>(prefix + "VBox/" + prefix + "Header/" + prefix + "Kind");
        _closeButton = GetNode<Button>(
            prefix + "VBox/" + prefix + "Header/" + prefix + "CloseButton");
        _body = GetNode<VBoxContainer>(
            prefix + "VBox/" + prefix + "Scroll/" + prefix + "Body");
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

    protected void ShowDetail(string title, string kind, IReadOnlyList<DetailRow> rows)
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

    private void RebuildBody(IReadOnlyList<DetailRow> rows)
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
            AddRow(rows[i], WrapFirstRow && i == 0);
        }
    }

    private void AddRow(DetailRow row, bool isDescription)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 8);

        var name = new Label
        {
            Text = row.Label,
            CustomMinimumSize = new Vector2(LabelColumnWidth, 0),
            VerticalAlignment = isDescription
                ? VerticalAlignment.Top
                : VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
        UiStyles.ApplyEllipsis(name);

        var value = new Label
        {
            Text = row.Value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = isDescription
                ? VerticalAlignment.Top
                : VerticalAlignment.Center,
        };
        if (isDescription)
        {
            value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        else
        {
            UiStyles.ApplyEllipsis(value);
        }

        UiStyles.ApplyLabel(value, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);

        line.AddChild(name);
        line.AddChild(value);
        _body.AddChild(line);
    }
}
