using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 事件 / 剧情弹窗：只读 Content.Stories 与 World 里的 StoryState，按当前节点
/// 展示标题、正文与选项；选项可用性走 SimHost 的 Validate 包装，不自行判断规则。
/// 「事件」入口与剧情上架弹窗共用同一块面板：有 focus 时只看一条剧情，无 focus 时回看全部。
/// </summary>
public partial class StoryPanel : Control
{
    [Signal]
    public delegate void ChoiceRequestedEventHandler(string storyId, int choiceIndex);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private sealed class Card
    {
        public string Id = string.Empty;
        public Label Title = null!;
        public Label Body = null!;
        public List<Button> Choices = new();
        public bool Resolved;
    }

    private readonly List<Card> _cards = new();
    private Label _title = null!;
    private Label _status = null!;
    private Button _closeButton = null!;
    private VBoxContainer _list = null!;
    private SimHost? _host;
    private string _focusId = string.Empty;
    private Control _panel = null!;
    private bool _open;

    public int RowCount => _cards.Count;

    public bool IsOpen => _open;

    public override void _Ready()
    {
        _title = GetNode<Label>("StoryPanel/StoryVBox/HeaderRow/StoryTitle");
        _status = GetNode<Label>("StoryPanel/StoryVBox/HeaderRow/StoryStatus");
        _closeButton = GetNode<Button>("StoryPanel/StoryVBox/HeaderRow/StoryCloseButton");
        _list = GetNode<VBoxContainer>("StoryPanel/StoryVBox/StoryScroll/StoryRows");
        _panel = GetNode<Control>("StoryPanel");
        Visible = false;
        _open = false;
        Modulate = new Color(1f, 1f, 1f, 1f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        ApplyStyles();
        Refresh();
    }

    /// <summary>打开全部已上架剧情；没有 focus 时用于「事件」入口回看当前节点。</summary>
    public void OpenPanel()
    {
        OpenPanel(string.Empty);
    }

    /// <summary>打开并只显示一条剧情；剧情上架事件用这个入口弹窗。</summary>
    public void OpenPanel(string storyId)
    {
        _focusId = storyId ?? string.Empty;
        if (!_open)
        {
            _open = true;
            UiMotionHost.For(this).ShowOverlay(this, _panel);
        }

        Refresh();
    }

    public void ClosePanel()
    {
        if (!_open && !Visible)
        {
            _focusId = string.Empty;
            return;
        }

        _open = false;
        _focusId = string.Empty;
        if (Visible)
        {
            UiMotionHost.For(this).HideOverlay(this, _panel);
            return;
        }

        Visible = false;
    }

    /// <summary>重读 StoryState；标题、正文与选项全部来自契约状态与内容表。</summary>
    public void Refresh()
    {
        ClearCards();
        if (_host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        var states = new Dictionary<int, StoryState>();
        foreach (EntityId entity in simulation.World.EntitiesWith<StoryState>())
        {
            if (simulation.World.TryGet(entity, out StoryState state))
            {
                states[state.StoryHandle] = state;
            }
        }

        int active = 0;
        int resolved = 0;
        for (int handle = 0; handle < simulation.Content.Stories.Count; handle++)
        {
            StoryDef definition = simulation.Content.Stories[handle];
            if (!states.TryGetValue(handle, out StoryState state))
            {
                continue;
            }

            if (_focusId.Length > 0
                && !string.Equals(definition.Id, _focusId, StringComparison.Ordinal))
            {
                continue;
            }

            if (state.Resolved)
            {
                resolved++;
            }
            else
            {
                active++;
            }

            AddCard(simulation, definition, state);
        }

        if (_focusId.Length > 0 && _cards.Count > 0)
        {
            _title.Text = "事件 · " + _cards[0].Title.Text;
        }
        else
        {
            _title.Text = "事件 · 进行中 " + active + " · 已结束 " + resolved;
        }

        _status.Text = _cards.Count == 0 ? "暂无剧情" : "共 " + _cards.Count + " 条";
        if (_cards.Count == 0)
        {
            _list.AddChild(PanelChrome.MakeEmptyState(
                "chat",
                "还没有可回顾的剧情",
                "去农场",
                () => EmitSignal(SignalName.CloseRequested)));
        }
    }

    public string RowText(string storyId)
    {
        Card? card = FindCard(storyId);
        return card is null ? string.Empty : card.Title.Text + " · " + card.Body.Text;
    }

    public int ChoiceCount(string storyId) => FindCard(storyId)?.Choices.Count ?? 0;

    public bool ChoiceEnabled(string storyId, int choiceIndex)
    {
        Card? card = FindCard(storyId);
        return card is not null
            && choiceIndex >= 0
            && choiceIndex < card.Choices.Count
            && !card.Choices[choiceIndex].Disabled;
    }

    public void PressChoice(string storyId, int choiceIndex)
    {
        if (ChoiceEnabled(storyId, choiceIndex))
        {
            EmitSignal(SignalName.ChoiceRequested, storyId, choiceIndex);
        }
    }

    private void AddCard(ISimulation simulation, StoryDef definition, StoryState state)
    {
        string status = state.Resolved ? "已结束" : state.NodeIndex == 0 ? "新剧情" : "进行中";
        (string body, IReadOnlyList<StoryChoiceDef> choices) = NodeOf(definition, state.NodeIndex);

        var card = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeConstantOverride("separation", 8);
        var title = new Label
        {
            Text = definition.Title + " · " + status,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        UiStyles.ApplyLabel(title, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        var bodyLabel = new Label
        {
            Text = body,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        UiStyles.ApplyLabel(bodyLabel, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        var choiceBox = new VBoxContainer();
        choiceBox.AddThemeConstantOverride("separation", 8);

        var buttons = new List<Button>();
        for (int i = 0; i < choices.Count; i++)
        {
            StoryChoiceDef choice = choices[i];
            int choiceIndex = i;
            var button = new TouchTarget
            {
                Text = choice.Label,
                CustomMinimumSize = new Vector2(0, 58),
                Disabled = state.Resolved || !_host!.CanChooseStory(definition.Id, choiceIndex),
            };
            button.Pressed += () =>
            {
                if (!button.Disabled)
                {
                    EmitSignal(SignalName.ChoiceRequested, definition.Id, choiceIndex);
                }
            };
            UiStyles.ApplyCompactButtonStyle(button);
            choiceBox.AddChild(button);
            buttons.Add(button);
        }

        card.AddChild(title);
        card.AddChild(bodyLabel);
        if (choices.Count > 0)
        {
            card.AddChild(choiceBox);
        }

        _list.AddChild(card);
        _cards.Add(new Card
        {
            Id = definition.Id,
            Title = title,
            Body = bodyLabel,
            Choices = buttons,
            Resolved = state.Resolved,
        });
    }

    /// <summary>节点下标口径：0 是根层，n ≥ 1 对应 StoryDef.Nodes 的第 n-1 项。</summary>
    private static (string Body, IReadOnlyList<StoryChoiceDef> Choices) NodeOf(
        StoryDef definition,
        int nodeIndex)
    {
        if (nodeIndex <= 0)
        {
            return (definition.Body, definition.Choices);
        }

        int index = nodeIndex - 1;
        if (index >= definition.Nodes.Count)
        {
            return (definition.Body, definition.Choices);
        }

        StoryNodeDef node = definition.Nodes[index];
        return (node.Body, node.Choices);
    }

    private Card? FindCard(string storyId)
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            if (string.Equals(_cards[i].Id, storyId, StringComparison.Ordinal))
            {
                return _cards[i];
            }
        }

        return null;
    }

    private void ClearCards()
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _cards.Clear();
    }

    private void ApplyStyles()
    {
        GetNode<PanelContainer>("StoryPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(40, 30, 40, 30));
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_status, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        _closeButton.Text = "稍后";
    }
}
