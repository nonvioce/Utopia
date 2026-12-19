using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 图鉴：只读 Content.Bibles 与 World 里的 BibleEntry，按 Rank 升序展示
/// 「已发现 N/M」与每条累计次数；发现判定与数值全部由模拟层产生，面板不自行计算。
/// </summary>
public partial class BiblePanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息/商店/委托/技能面板一致，底部停靠。</summary>
    public const float PanelHeight = 324f;

    // 复用 HUD 正文金与仓库面板的灰色，不引入新配色。
    private static readonly Color TextColor = UiStyles.Ink;
    private static readonly Color MutedColor = UiStyles.Muted;

    [Signal]
    public delegate void CloseRequestedEventHandler();

    /// <summary>点「详情」只转发图鉴句柄；详情内容由 Hud 从 Content/World 读取。</summary>
    [Signal]
    public delegate void DetailRequestedEventHandler(int bibleHandle);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public int Handle;
        public string Name = string.Empty;
        public string Kind = string.Empty;
        public string Target = string.Empty;
        public Label NameLabel = null!;
        public Label KindLabel = null!;
        public Label CountLabel = null!;
        public Button DetailButton = null!;
        public TextureRect Icon = null!;
    }

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Button _closeButton = null!;
    private VBoxContainer _rowBox = null!;
    private SimHost? _host;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>smoke 用：未发现条目的「详情」按钮必须是禁用态。</summary>
    public bool DetailButtonDisabled(int handle)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Handle == handle)
            {
                return _rows[i].DetailButton.Disabled;
            }
        }

        return true;
    }

    /// <summary>smoke/fontcheck 用：指定条目的分类标签文案。</summary>
    public string KindTextAt(int handle) => FindRow(handle)?.KindLabel.Text ?? string.Empty;

    /// <summary>smoke 用：指定条目分类标签的主题变体名。</summary>
    public string KindVariationAt(int handle) => FindRow(handle)?.KindLabel.ThemeTypeVariation ?? string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("BibleVBox/HeaderRow/BibleTitle");
        _closeButton = GetNode<Button>("BibleVBox/HeaderRow/BibleCloseButton");
        _rowBox = GetNode<VBoxContainer>("BibleVBox/BibleScroll/BibleRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题与关闭按钮。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
    }

    /// <summary>重新读取条目状态；只刷新标签与图标明暗，不增删行。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        int discovered = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            bool found = _host.Simulation.World.TryFind<BibleEntry>(row.Handle, out EntityId entity)
                && _host.Simulation.World.Get<BibleEntry>(entity).Discovered;
            if (!found)
            {
                row.NameLabel.Text = "？？？";
                row.KindLabel.Text = "未发现";
                UiStyles.ApplyTag(row.KindLabel, UiStyles.TagTone.DenseMuted);
                row.CountLabel.Text = string.Empty;
                row.DetailButton.Disabled = true;
                ApplyRowColor(row, MutedColor);
                row.Icon.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }

            discovered++;
            BibleEntry entry = _host.Simulation.World.Get<BibleEntry>(entity);
            row.NameLabel.Text = row.Name;
            row.KindLabel.Text = KindName(row.Kind);
            UiStyles.ApplyTag(row.KindLabel, row.Kind switch
            {
                "crop" => UiStyles.TagTone.DenseSuccess,
                "product" => UiStyles.TagTone.DenseGold,
                _ => UiStyles.TagTone.DenseMuted,
            });
            row.CountLabel.Text = "×" + entry.Count;
            row.DetailButton.Disabled = false;
            ApplyRowColor(row, TextColor);
            row.Icon.Modulate = Colors.White;
        }

        _title.Text = "图鉴 已发现 " + discovered + "/" + _rows.Count;
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        Refresh();
        if (_shown)
        {
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }

    private void BuildRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<BibleDef> bibles = _host.Simulation.Content.Bibles;
        var order = new List<int>(bibles.Count);
        for (int handle = 0; handle < bibles.Count; handle++)
        {
            order.Add(handle);
        }

        // Rank 升序；同 Rank 按 id 序数，保证每次构建顺序稳定。
        order.Sort((a, b) =>
        {
            int byRank = bibles[a].Rank.CompareTo(bibles[b].Rank);
            return byRank != 0
                ? byRank
                : string.CompareOrdinal(bibles[a].Id, bibles[b].Id);
        });

        for (int i = 0; i < order.Count; i++)
        {
            _rowBox.AddChild(MakeRow(order[i], bibles[order[i]]));
        }

        if (order.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "book",
                "图鉴还没有条目",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private HBoxContainer MakeRow(int handle, BibleDef definition)
    {
        var outer = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        outer.AddThemeConstantOverride("separation", 8);

        var icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(32, 32),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };

        // 只有 Kind=="crop" 且 Target 能在作物表找到时才出小图标；产物条目保持纯文字。
        if (definition.Kind == "crop"
            && _host is not null
            && _host.Simulation.Content.Crops.TryGet(definition.Target, out CropDef? crop, out _)
            && crop is not null)
        {
            icon.Texture = ResourceCatalog.Instance.CropIcon(crop);
        }

        outer.AddChild(icon);

        var name = new Label
        {
            Text = "？？？",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(name);
        outer.AddChild(name);

        var kind = new Label
        {
            Text = "未发现",
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyTag(kind, UiStyles.TagTone.DenseMuted);
        outer.AddChild(kind);

        var count = new Label
        {
            Text = string.Empty,
            CustomMinimumSize = new Vector2(84, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(count, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        outer.AddChild(count);

        // 未发现条目默认禁用；Refresh 会按发现状态逐个解锁。
        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(72, 26),
            Disabled = true,
        };
        UiStyles.ApplyCompactButtonStyle(detail);
        detail.Pressed += () => EmitSignal(SignalName.DetailRequested, handle);
        outer.AddChild(detail);

        var row = new Row
        {
            Handle = handle,
            Name = definition.Name ?? string.Empty,
            Kind = definition.Kind ?? string.Empty,
            Target = definition.Target ?? string.Empty,
            NameLabel = name,
            KindLabel = kind,
            CountLabel = count,
            DetailButton = detail,
            Icon = icon,
        };
        _rows.Add(row);
        return outer;
    }

    private static void ApplyRowColor(Row row, Color color)
    {
        UiStyles.ApplyStateLabel(row.NameLabel, color, UiStyles.LabelTier.Dense);
        UiStyles.ApplyStateLabel(row.CountLabel, color, UiStyles.LabelTier.Dense);
    }

    private Row? FindRow(int handle)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Handle == handle)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private static string KindName(string kind)
    {
        return kind switch
        {
            "crop" => "作物",
            "product" => "产物",
            _ => kind,
        };
    }

}
