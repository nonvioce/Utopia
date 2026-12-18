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

    /// <summary>只有模式未结束时才发取消信号，避免 tab 切换重复触发。</summary>
    public void Cancel()
    {
        DisarmDanger();
        if (_mode == Mode.None)
        {
            return;
        }

        _mode = Mode.None;
        _buildingId = string.Empty;
        SetCompact(false);
        UpdateModeLabel();
        EmitSignal(SignalName.CancelRequested);
    }

    public void PressBuilding(string buildingId)
    {
        DisarmDanger();
        if (_mode == Mode.Building && _buildingId == buildingId)
        {
            return;
        }

        _mode = Mode.Building;
        _buildingId = buildingId;
        SetCompact(true);
        UpdateModeLabel();
        EmitSignal(SignalName.BuildRequested, buildingId);
    }

    public void PressRoad()
    {
        DisarmDanger();
        _mode = Mode.Road;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateModeLabel();
        EmitSignal(SignalName.RoadRequested);
    }

    /// <summary>拆路是危险操作：第一次按下只进入确认态，第二次才进入模式。</summary>
    public void PressRemoveRoad()
    {
        if (_mode == Mode.RemoveRoad)
        {
            return;
        }

        if (!_removeRoadArmed)
        {
            _removeRoadArmed = true;
            _demolishArmed = false;
            UpdateDangerButtons();
            return;
        }

        _removeRoadArmed = false;
        _mode = Mode.RemoveRoad;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateDangerButtons();
        UpdateModeLabel();
        EmitSignal(SignalName.RemoveRoadRequested);
    }

    /// <summary>拆除建筑是危险操作：第一次按下只进入确认态，第二次才进入模式。</summary>
    public void PressDemolish()
    {
        if (_mode == Mode.Demolish)
        {
            return;
        }

        if (!_demolishArmed)
        {
            _demolishArmed = true;
            _removeRoadArmed = false;
            UpdateDangerButtons();
            return;
        }

        _demolishArmed = false;
        _mode = Mode.Demolish;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateDangerButtons();
        UpdateModeLabel();
        EmitSignal(SignalName.DemolishRequested);
    }

    public bool BuildEnabled(string buildingId) => FindRow(buildingId)?.Place.Disabled == false;

    /// <summary>详情按钮只对当前分类下可见的建筑行可点；按钮本身永不禁用。</summary>
    public bool BuildDetailEnabled(string buildingId) =>
        (_category == Category.All || _category == Category.House)
        && FindRow(buildingId) is not null;

    public void PressBuildDetail(string buildingId)
    {
        if (!BuildDetailEnabled(buildingId))
        {
            return;
        }

        EmitSignal(SignalName.BuildDetailRequested, buildingId);
    }

    public bool LandBuyEnabled(string landId) => FindLandRow(landId)?.Buy.Disabled == false;

    public bool LandClearVisible(string landId) => FindLandRow(landId)?.Clear.Visible == true;

    public void PressLandBuy(string landId) => EmitSignal(SignalName.BuyLandRequested, landId);

    public void PressLandClear(string landId) => EmitSignal(SignalName.ClearObstacleRequested, landId);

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

    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_modeLabel, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);

        foreach (Button category in new[]
        {
            _houseCategory, _roadCategory, _decorCategory, _allCategory,
        })
        {
            UiStyles.ApplyCompactButtonStyle(category);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            UiStyles.ApplyLabel(row.Name, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(row.Size, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyLabel(row.Price, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyCompactButtonStyle(row.Place);
            UiStyles.ApplyCompactButtonStyle(row.Detail);
        }

        UiStyles.ApplyCompactButtonStyle(_roadButton);
        UiStyles.ApplyCompactButtonStyle(_cancelButton);
        UiStyles.ApplyDangerButtonStyle(_removeRoadButton);
        UiStyles.ApplyDangerButtonStyle(_demolishButton);
        UiStyles.ApplyLabel(_dangerHint, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Danger);
        UiStyles.ApplyLabel(_empty, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);

        UiStyles.ApplyLabel(_landTitle, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        for (int i = 0; i < _landRows.Count; i++)
        {
            LandRow row = _landRows[i];
            UiStyles.ApplyLabel(row.Name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(row.Price, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyLabel(row.Status, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyLabel(row.Obstacle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyCompactButtonStyle(row.Buy);
            UiStyles.ApplyCompactButtonStyle(row.Clear);
        }

        ApplyCraftStyles();
    }

    private void SelectCategory(Category category)
    {
        _category = category;
        DisarmDanger();
        _houseCategory.ButtonPressed = category == Category.House;
        _roadCategory.ButtonPressed = category == Category.Road;
        _decorCategory.ButtonPressed = category == Category.Decor;
        _allCategory.ButtonPressed = category == Category.All;
        ApplyCategoryVisibility();
        if (_mode == Mode.None)
        {
            UpdateModeLabel();
        }
    }

    private void ApplyCategoryVisibility()
    {
        bool all = _category == Category.All;
        bool house = _category == Category.House;
        bool road = _category == Category.Road;
        bool decor = _category == Category.Decor;
        _landBox.Visible = all;
        _buildingTitle.Visible = house || all;
        if (_factoryTitle is not null)
        {
            _factoryTitle.Visible = all;
        }

        if (_factoryBox is not null)
        {
            _factoryBox.Visible = all;
        }

        if (_combineTitle is not null)
        {
            _combineTitle.Visible = all;
        }

        if (_combineBox is not null)
        {
            _combineBox.Visible = all;
        }

        _empty.Visible = road;
        _empty.Text = "道路：点「铺路」后在地图草地逐格铺设；拆路在下方危险操作区。";
        if (_buildingEmpty is not null)
        {
            if (decor)
            {
                _buildingEmpty.Configure(
                    ResourceCatalog.Instance.KitIcon("wrench"),
                    "装饰类内容尚未随契约交付",
                    "看全部建筑",
                    () => SelectCategory("all"));
            }
            else
            {
                _buildingEmpty.Configure(
                    ResourceCatalog.Instance.KitIcon("wrench"),
                    "该分类还没有可用建筑",
                    "看全部建筑",
                    () => SelectCategory("all"));
            }

            _buildingEmpty.Visible = decor || ((house || all) && _rows.Count == 0);
        }

        _rowBox.Visible = house || all;
        _roadActions.Visible = !_compact && road;
    }

    private void SetCompact(bool compact)
    {
        if (_compact == compact)
        {
            // _Ready 时也要把场景里的 258 收回 NormalHeight，不能只靠状态变化。
            CustomMinimumSize = new Vector2(0f, compact ? CompactHeight : NormalHeight);
            _cancelButton.Text = compact ? "退出放置" : "退出";
            ApplyCategoryVisibility();
            return;
        }

        _compact = compact;
        _categories.Visible = !compact;
        _dangerBox.Visible = !compact;
        _scroll.Visible = !compact;
        if (compact)
        {
            DisarmDanger();
        }

        _cancelButton.Text = compact ? "退出放置" : "退出";
        CustomMinimumSize = new Vector2(0f, compact ? CompactHeight : NormalHeight);
        ApplyCategoryVisibility();
        EmitSignal(SignalName.CompactChanged, compact);
    }

    private void DisarmDanger()
    {
        if (!_demolishArmed && !_removeRoadArmed)
        {
            return;
        }

        _demolishArmed = false;
        _removeRoadArmed = false;
        UpdateDangerButtons();
    }

    private void UpdateDangerButtons()
    {
        if (_demolishButton is null)
        {
            return;
        }

        _demolishButton.Text = _demolishArmed ? "确认拆除？" : "拆除建筑";
        _removeRoadButton.Text = _removeRoadArmed ? "确认拆路？" : "拆路";
    }

    private void UpdateModeLabel()
    {
        if (_modeLabel is null)
        {
            return;
        }

        _modeLabel.Text = _mode switch
        {
            Mode.Building => BuildingModeText(),
            Mode.Road => "铺路 · 点草地",
            Mode.Demolish => "拆除 · 点建筑",
            Mode.RemoveRoad => "拆路 · 点道路",
            _ => CategoryLabel() + " · " + CategorySummary(),
        };
    }

    private string BuildingModeText()
    {
        if (_host is not null
            && _host.Simulation.Content.Buildings.TryGet(_buildingId, out BuildingDef? definition, out _)
            && definition is not null)
        {
            return "放置 " + definition.Name + " · " + definition.WidthCells + "×"
                + definition.HeightCells;
        }

        return "放置 · 已选建筑";
    }

    private string CategoryLabel()
    {
        return _category switch
        {
            Category.House => "房屋",
            Category.Road => "道路",
            Category.Decor => "装饰",
            _ => "全部",
        };
    }

    private string CategorySummary()
    {
        return _category switch
        {
            Category.Road => "铺路 / 拆路",
            Category.Decor => "暂无内容",
            _ => _rows.Count + " 栋建筑",
        };
    }

    private static string CategoryId(Category category)
    {
        return category switch
        {
            Category.House => "house",
            Category.Road => "road",
            Category.Decor => "decor",
            _ => "all",
        };
    }

    private bool HasDemolishableBuilding()
    {
        if (_host is null)
        {
            return false;
        }

        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Building, GridPosition>())
        {
            GridPosition at = _host.Simulation.World.Get<GridPosition>(entity);
            if (_host.CanDemolishBuilding(at.X, at.Y))
            {
                return true;
            }
        }

        return false;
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

        IContentTable<BuildingDef> buildings = _host.Simulation.Content.Buildings;
        var ids = new List<string>(buildings.Count);
        for (int handle = 0; handle < buildings.Count; handle++)
        {
            ids.Add(buildings[handle].Id);
        }

        ids.Sort(System.StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            Row row = MakeRow(ids[i]);
            _rows.Add(row);
            _rowBox.AddChild(row.Parent);
        }

        if (_buildingEmpty is not null && IsInstanceValid(_buildingEmpty))
        {
            _buildingEmpty.GetParent().RemoveChild(_buildingEmpty);
            _buildingEmpty.QueueFree();
        }

        _buildingEmpty = PanelChrome.MakeEmptyState(
            "wrench",
            "该分类还没有可用建筑",
            "看全部建筑",
            () => SelectCategory("all"));
        _buildingEmpty.Name = "BuildEmptyState";
        _buildingEmpty.Visible = ids.Count == 0;
        ((VBoxContainer)_rowBox.GetParent()).AddChild(_buildingEmpty);
    }

    private Row MakeRow(string buildingId)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new Row
        {
            BuildingId = buildingId,
            Name = MakeLabel(210, 20),
            Size = MakeLabel(130, 18),
            Price = MakeLabel(110, 18),
            Place = new TouchTarget
            {
                Text = "放置",
                CustomMinimumSize = new Vector2(84, 32),
            },
        };
        row.Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Size.HorizontalAlignment = HorizontalAlignment.Right;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;
        row.Place.Pressed += () => PressBuilding(buildingId);

        parent.AddChild(row.Name);
        parent.AddChild(row.Size);
        parent.AddChild(row.Price);
        parent.AddChild(row.Place);

        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(84, 32),
        };
        detail.Pressed += () =>
            EmitSignal(SignalName.BuildDetailRequested, buildingId);
        parent.AddChild(detail);
        row.Detail = detail;

        row.Parent = parent;
        return row;
    }

    private void BuildLandRows()
    {
        for (int i = _landBox.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = _landBox.GetChild(i);
            if (child == _landTitle)
            {
                continue;
            }

            _landBox.RemoveChild(child);
            child.QueueFree();
        }

        _landRows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<LandParcelDef> lands = _host.Simulation.Content.LandParcels;
        for (int handle = 0; handle < lands.Count; handle++)
        {
            LandRow row = MakeLandRow(lands[handle].Id);
            _landRows.Add(row);
            _landBox.AddChild(row.Parent);
        }

        if (_landEmpty is not null && IsInstanceValid(_landEmpty))
        {
            _landBox.RemoveChild(_landEmpty);
            _landEmpty.QueueFree();
            _landEmpty = null;
        }

        if (lands.Count == 0)
        {
            _landEmpty = PanelChrome.MakeEmptyState(
                "home",
                "还没有待售土地",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds"));
            _landBox.AddChild(_landEmpty);
        }
    }

    private LandRow MakeLandRow(string landId)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 30),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new LandRow
        {
            LandId = landId,
            Name = MakeLabel(150, 18),
            Price = MakeLabel(74, 16),
            Status = MakeLabel(52, 16),
            Obstacle = MakeLabel(150, 16),
            Buy = new TouchTarget
            {
                Text = "购买",
                CustomMinimumSize = new Vector2(64, 30),
            },
            Clear = new TouchTarget
            {
                Text = "清障",
                CustomMinimumSize = new Vector2(64, 30),
            },
        };
        row.Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;
        row.Status.HorizontalAlignment = HorizontalAlignment.Center;
        row.Buy.Pressed += () => PressLandBuy(landId);
        row.Clear.Pressed += () => PressLandClear(landId);

        parent.AddChild(row.Name);
        parent.AddChild(row.Price);
        parent.AddChild(row.Status);
        parent.AddChild(row.Obstacle);
        parent.AddChild(row.Buy);
        parent.AddChild(row.Clear);
        row.Parent = parent;
        return row;
    }

    /// <summary>只读 LandParcelState / ObstacleState 与内容表，不回写任何状态。</summary>
    private void RefreshLandRows(IContent content, Action<CommandResult, string?> consider)
    {
        if (_host is null)
        {
            return;
        }

        ISimulation sim = _host.Simulation;
        for (int i = 0; i < _landRows.Count; i++)
        {
            LandRow row = _landRows[i];
            if (!content.LandParcels.TryGet(row.LandId, out LandParcelDef? definition, out int handle)
                || definition is null)
            {
                row.Name.Text = "—";
                row.Price.Text = string.Empty;
                row.Status.Text = string.Empty;
                row.Obstacle.Text = string.Empty;
                row.Buy.Disabled = true;
                row.Clear.Visible = false;
                continue;
            }

            bool purchased = IsLandPurchased(sim, handle);
            bool cleared = IsObstacleCleared(sim, handle);
            row.Name.Text = definition.Name;
            row.Price.Text = definition.Cost + " 金";
            row.Status.Text = purchased ? "已购" : "待售";
            row.Obstacle.Text = definition.Obstacle
                ? (cleared ? "已清障" : definition.ObstacleName + " · " + definition.ClearCost + " 金")
                : "无障碍";
            row.Buy.Text = purchased ? "已购" : "购买";
            CommandResult buyCheck = _host.ValidateBuyLand(definition.Id);
            row.Buy.Disabled = purchased || !buyCheck.IsSuccess;
            if (!purchased)
            {
                consider(buyCheck, null);
            }

            row.Clear.Visible = definition.Obstacle && !cleared;
            CommandResult clearCheck = _host.ValidateClearObstacle(definition.Id);
            row.Clear.Disabled = !clearCheck.IsSuccess;
            if (definition.Obstacle && !cleared)
            {
                consider(clearCheck, null);
            }
            row.Parent.Modulate = purchased ? new Color(0.66f, 0.66f, 0.66f) : Colors.White;
        }
    }

    private static bool IsLandPurchased(ISimulation sim, int handle)
    {
        return sim.World.TryFind<LandParcelState>(handle, out EntityId entity)
            && sim.World.TryGet(entity, out LandParcelState state)
            && state.Purchased;
    }

    private static bool IsObstacleCleared(ISimulation sim, int handle)
    {
        return sim.World.TryFind<ObstacleState>(handle, out EntityId entity)
            && sim.World.TryGet(entity, out ObstacleState state)
            && state.Cleared;
    }

    private LandRow? FindLandRow(string landId)
    {
        for (int i = 0; i < _landRows.Count; i++)
        {
            if (_landRows[i].LandId == landId)
            {
                return _landRows[i];
            }
        }

        return null;
    }

    private static Label MakeLabel(float minWidth, int fontSize)
    {
        var label = new Label
        {
            CustomMinimumSize = new Vector2(minWidth, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(label, fontSize <= 22 ? UiStyles.LabelTier.Dense : UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(label);
        return label;
    }

    private Row? FindRow(string buildingId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].BuildingId == buildingId)
            {
                return _rows[i];
            }
        }

        return null;
    }
}
