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
}
