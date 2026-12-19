using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 建造面板：分类（房屋 / 道路 / 装饰 / 全部）+ 建筑列表 + 危险操作（拆除 / 拆路）。
/// 只读内容表并调 SimHost 的 Validate 包决定按钮可用性；进入放置模式只发信号，
/// 真正的命令由 Main 在点格时转发。
/// </summary>
public partial class BuildPanel : VBoxContainer
{
    private enum Mode
    {
        None,
        Building,
        Road,
        Demolish,
        RemoveRoad,
    }

    private enum Category
    {
        House,
        Road,
        Decor,
        All,
    }

    private sealed class Row
    {
        public HBoxContainer Parent = null!;
        public string BuildingId = string.Empty;
        public Label Name = null!;
        public Label Size = null!;
        public Label Price = null!;
        public Button Place = null!;
        public Button Detail = null!;
    }

    private sealed class LandRow
    {
        public HBoxContainer Parent = null!;
        public string LandId = string.Empty;
        public Label Name = null!;
        public Label Price = null!;
        public Label Status = null!;
        public Label Obstacle = null!;
        public Button Buy = null!;
        public Button Clear = null!;
    }

    /// <summary>常规高度：比 258 的通用 PanelBody 略矮，少盖一点地图。</summary>
    public const float NormalHeight = 236f;

    /// <summary>放置模式下的半收起高度：只留标题/模式/退出。</summary>
    public const float CompactHeight = 92f;

    [Signal]
    public delegate void BuildRequestedEventHandler(string buildingId);

    [Signal]
    public delegate void BuildDetailRequestedEventHandler(string buildingId);

    [Signal]
    public delegate void BuyLandRequestedEventHandler(string landId);

    [Signal]
    public delegate void ClearObstacleRequestedEventHandler(string landId);

    [Signal]
    public delegate void RoadRequestedEventHandler();

    [Signal]
    public delegate void RemoveRoadRequestedEventHandler();

    [Signal]
    public delegate void DemolishRequestedEventHandler();

    [Signal]
    public delegate void CancelRequestedEventHandler();

    /// <summary>面板收/展时发给 Hud，让共享的 PanelBody 跟着改高度。</summary>
    [Signal]
    public delegate void CompactChangedEventHandler(bool compact);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private readonly List<Row> _rows = new();
    private readonly List<LandRow> _landRows = new();
    private Label _title = null!;
    private Label _landTitle = null!;
    private Label _buildingTitle = null!;
    private Label _goldLabel = null!;
    private Label _modeLabel = null!;
    private Label _dangerHint = null!;
    private Label _empty = null!;
    private EmptyState? _buildingEmpty;
    private EmptyState? _landEmpty;
    private EmptyState? _factoryEmpty;
    private EmptyState? _combineEmpty;
    private Label _guidance = null!;
    private Button _cancelButton = null!;
    private Button _houseCategory = null!;
    private Button _roadCategory = null!;
    private Button _decorCategory = null!;
    private Button _allCategory = null!;
    private HBoxContainer _categories = null!;
    private HBoxContainer _roadActions = null!;
    private HBoxContainer _dangerBox = null!;
    private Button _roadButton = null!;
    private Button _removeRoadButton = null!;
    private Button _demolishButton = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _rowBox = null!;
    private VBoxContainer _landBox = null!;
    private SimHost? _host;
    private long _gold;
    private Mode _mode = Mode.None;
    private Category _category = Category.All;
    private string _buildingId = string.Empty;
    private bool _compact;
    private bool _demolishArmed;
    private bool _removeRoadArmed;

    public int RowCount => _rows.Count;

    public int LandRowCount => _landRows.Count;

    public bool ModeActive => _mode != Mode.None;

    public string ModeText => _modeLabel?.Text ?? string.Empty;

    public bool CompactLayout => _compact;

    public bool ScrollVisible => _scroll.Visible;

    public int CategoryCount => 4;

    public string CategoryText => "房屋/道路/装饰/全部";

    public string SelectedCategoryId => CategoryId(_category);

    public string SelectedCategoryLabel => CategoryLabel();

    public bool DangerArmed => _demolishArmed || _removeRoadArmed;

    public bool DemolishArmed => _demolishArmed;

    public bool RemoveRoadArmed => _removeRoadArmed;

    public override void _Ready()
    {
        _title = GetNode<Label>("BuildHeader/BuildTitle");
        _goldLabel = GetNode<Label>("BuildHeader/BuildGold");
        _modeLabel = GetNode<Label>("BuildHeader/BuildMode");
        _cancelButton = GetNode<Button>("BuildHeader/BuildCancelButton");
        _categories = GetNode<HBoxContainer>("BuildCategories");
        _houseCategory = GetNode<Button>("BuildCategories/HouseCategory");
        _roadCategory = GetNode<Button>("BuildCategories/RoadCategory");
        _decorCategory = GetNode<Button>("BuildCategories/DecorCategory");
        _allCategory = GetNode<Button>("BuildCategories/AllCategory");
        _roadActions = GetNode<HBoxContainer>("BuildActions");
        _roadButton = GetNode<Button>("BuildActions/RoadButton");
        _dangerBox = GetNode<HBoxContainer>("BuildDanger");
        _dangerHint = GetNode<Label>("BuildDanger/DangerHint");
        _removeRoadButton = GetNode<Button>("BuildDanger/RemoveRoadButton");
        _demolishButton = GetNode<Button>("BuildDanger/DemolishButton");
        _scroll = GetNode<ScrollContainer>("BuildScroll");
        _buildingTitle = GetNode<Label>("BuildScroll/BuildContent/BuildingTitle");
        _empty = GetNode<Label>("BuildScroll/BuildContent/BuildEmpty");
        _rowBox = GetNode<VBoxContainer>("BuildScroll/BuildContent/BuildRows");
        _landBox = GetNode<VBoxContainer>("BuildScroll/BuildContent/BuildLand");
        _landTitle = GetNode<Label>("BuildScroll/BuildContent/BuildLand/LandTitle");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_buildingTitle.GetParent());
        _guidance.GetParent().MoveChild(_guidance, 0);

        var categoryGroup = new ButtonGroup { AllowUnpress = false };
        _houseCategory.ButtonGroup = categoryGroup;
        _roadCategory.ButtonGroup = categoryGroup;
        _decorCategory.ButtonGroup = categoryGroup;
        _allCategory.ButtonGroup = categoryGroup;

        _cancelButton.Pressed += Cancel;
        _roadButton.Pressed += PressRoad;
        _removeRoadButton.Pressed += PressRemoveRoad;
        _demolishButton.Pressed += PressDemolish;
        _houseCategory.Pressed += () => SelectCategory(Category.House);
        _roadCategory.Pressed += () => SelectCategory(Category.Road);
        _decorCategory.Pressed += () => SelectCategory(Category.Decor);
        _allCategory.Pressed += () => SelectCategory(Category.All);

        SelectCategory(Category.All);
        SetCompact(false);
        UpdateDangerButtons();
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        BuildLandRows();
        BuildCraftRows();
        ApplyStyles();
        ApplyCategoryVisibility();
        Refresh();
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }


    /// <summary>smoke/demo 入口：按 id 切分类（house / road / decor / all）。</summary>
    public void SelectCategory(string categoryId)
    {
        Category category = categoryId switch
        {
            "house" => Category.House,
            "road" => Category.Road,
            "decor" => Category.Decor,
            _ => Category.All,
        };
        SelectCategory(category);
    }

    /// <summary>重新读取内容并刷新价格、占地与按钮可用性；模式状态不在这里改。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        string guidance = string.Empty;
        int bestPriority = int.MaxValue;
        void Consider(CommandResult check, string? text = null)
        {
            if (check.IsSuccess || !CommandErrorText.NeedsGuidance(check.Error))
            {
                return;
            }

            int priority = CommandErrorText.GuidancePriority(check.Error);
            if (priority > bestPriority || (priority == bestPriority && guidance.Length > 0))
            {
                return;
            }

            bestPriority = priority;
            guidance = text ?? CommandErrorText.Guidance(check);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Buildings.TryGet(row.BuildingId, out BuildingDef? definition, out _)
                || definition is null)
            {
                row.Name.Text = "—";
                row.Size.Text = string.Empty;
                row.Price.Text = string.Empty;
                row.Place.Disabled = true;
                continue;
            }

            row.Name.Text = definition.Name;
            row.Size.Text = "占地 " + definition.WidthCells + "×" + definition.HeightCells;
            row.Price.Text = definition.BuildCost + " 金";
            CommandResult check = _host.ValidatePlaceBuildingAtNextFree(definition.Id);
            row.Place.Disabled = !check.IsSuccess;
            Consider(check);
        }

        CommandResult roadCheck = _host.ValidatePlaceRoadAny();
        _roadButton.Disabled = !roadCheck.IsSuccess;
        Consider(roadCheck);
        _removeRoadButton.Disabled = !_host.CanRemoveRoadAny();
        _demolishButton.Disabled = !HasDemolishableBuilding();
        RefreshLandRows(content, Consider);
        RefreshCraft(content);
        UpdateModeLabel();
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

}
