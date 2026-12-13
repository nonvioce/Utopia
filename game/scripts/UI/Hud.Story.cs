using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的剧情部分：「事件」入口、上架弹窗与选项转发。</summary>
public partial class Hud
{
    private StoryPanel _storyPanel = null!;
    private Button _storyButton = null!;

    [Signal]
    public delegate void StoryChoiceRequestedEventHandler(string storyId, int choiceIndex);

    public bool StoryPanelOpen => _storyPanel.IsOpen;

    public int StoryRowCount => _storyPanel.RowCount;

    public string StoryRowText(string storyId) => _storyPanel.RowText(storyId);

    public int StoryChoiceCount(string storyId) => _storyPanel.ChoiceCount(storyId);

    public bool StoryChoiceEnabled(string storyId, int choiceIndex) =>
        _storyPanel.ChoiceEnabled(storyId, choiceIndex);

    public void PressStoryChoice(string storyId, int choiceIndex) =>
        _storyPanel.PressChoice(storyId, choiceIndex);

    public void BindStory(SimHost host) => _storyPanel.Bind(host);

    /// <summary>「事件」入口：回看全部已上架剧情的当前节点。</summary>
    public void OpenStories()
    {
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        SetMode(BottomMode.Action);
        _storyPanel.OpenPanel();
        RefreshOpportunities();
    }

    /// <summary>剧情上架弹窗：只展示刚上架的那一条。</summary>
    public void OpenStory(string storyId) => _storyPanel.OpenPanel(storyId);

    public void CloseStory() => _storyPanel.ClosePanel();

    public void RefreshStory() => _storyPanel.Refresh();

    private void OnStoryButtonPressed()
    {
        // 剧情弹窗是独立模态层，不经过系统面板。
        OpenStories();
    }
}
