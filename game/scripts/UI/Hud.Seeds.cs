using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.UI;

public partial class Hud : Control
{

    private void BuildSeedGrid()
    {
        ClearChildren(_seedGrid);
        _seedCells.Clear();
        UpdateSeedTitle();
        if (_host is null)
        {
            _seedGridSeasonIndex = -1;
            _seedGridUnlockSignature = string.Empty;
            return;
        }

        ISimulation simulation = _host.Simulation;
        int seasonIndex = simulation.Date.SeasonIndex;
        IContentTable<CropDef> crops = simulation.Content.Crops;
        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable)
            {
                continue;
            }

            if (!crops.TryGetHandle(definition.Id, out int handle))
            {
                continue;
            }

            bool unlocked = simulation.Rules.Unlocks.IsCropAllowed(handle);
            bool inSeason = simulation.Rules.Crops.IsPlantable(handle, seasonIndex);
            string unlockHint = unlocked ? string.Empty : UnlockHint(simulation, definition);
            var button = new TouchTarget
            {
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = definition.Id == _currentCropId,
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(180, 140),
                ClipContents = true,
                TooltipText = SeedCellText.Tooltip(
                    definition.Name,
                    definition.SeedCost,
                    definition.SellPrice,
                    definition.GrowTicks,
                    unlockHint),
            };
            string cropId = definition.Id;
            button.Pressed += () =>
            {
                if (button.Disabled)
                {
                    return;
                }

                SelectSeed(cropId);
            };

            // 触控热区仍由 TouchTarget 保证；按钮内部用纵向内容承载主行与副行。
            var content = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddThemeConstantOverride("separation", 0);
            button.AddChild(content);
            content.SetAnchorsPreset(LayoutPreset.FullRect);

            var icon = new TextureRect
            {
                Name = "Icon",
                Texture = ResourceCatalog.Instance.SeedIcon(definition.Id)
                    ?? ResourceCatalog.Instance.CropIcon(definition),
                CustomMinimumSize = new Vector2(48, 48),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddChild(icon);

            var nameLabel = new Label
            {
                Name = "Name",
                Text = definition.Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.Off,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            UiStyles.ApplyLabel(nameLabel, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
            UiStyles.ApplyEllipsis(nameLabel);
            content.AddChild(nameLabel);

            var subLabel = new Label
            {
                Name = "Sub",
                Text = SeedCellText.Sub(unlocked, inSeason, definition.SeedCost),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.Off,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            UiStyles.ApplyLabel(subLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Muted);
            UiStyles.ApplyEllipsis(subLabel);
            content.AddChild(subLabel);

            _seedCells[cropId] = (button, subLabel);
            _seedGrid.AddChild(button);
        }

        if (_seedEmpty is null)
        {
            _seedEmpty = PanelChrome.MakeEmptyState(
                "seed",
                "当前没有可播种的作物",
                "去商店",
                () => EmitSignal(SignalName.ShopRequested));
            _seedEmpty.Visible = false;
            _seedPanel.AddChild(_seedEmpty);
        }

        _seedEmpty.Visible = _seedGrid.GetChildCount() == 0;
        _seedGridSeasonIndex = seasonIndex;
        _seedGridUnlockSignature = SeedUnlockSignature(simulation);
    }

    /// <summary>强制重建种子格与标题；执照/研究状态变化或 smoke 需要当场刷新时调用。</summary>
    public void RefreshSeedGrid()
    {
        BuildSeedGrid();
        if (_mode == BottomMode.Seed)
        {
            ApplyBottomLayout();
        }
    }

    /// <summary>季节或解锁状态变化时才重建，避免每个 tick 重复建节点。</summary>
    public void RefreshSeedGridIfNeeded()
    {
        if (_host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        int seasonIndex = simulation.Date.SeasonIndex;
        if (seasonIndex == _seedGridSeasonIndex
            && string.Equals(SeedUnlockSignature(simulation), _seedGridUnlockSignature, StringComparison.Ordinal))
        {
            return;
        }

        RefreshSeedGrid();
    }

    private static string SeedUnlockSignature(ISimulation simulation)
    {
        var signature = new StringBuilder();
        IContentTable<CropDef> crops = simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable || !crops.TryGetHandle(definition.Id, out int handle))
            {
                continue;
            }

            signature.Append(simulation.Rules.Unlocks.IsCropAllowed(handle) ? '1' : '0');
        }

        return signature.ToString();
    }

    /// <summary>未解锁提示：只查契约内容表；无执照与研究时保留「未解锁」语义。</summary>
    private static string UnlockHint(ISimulation simulation, CropDef definition)
    {
        IContentTable<LicenseDef> licenses = simulation.Content.Licenses;
        for (int i = 0; i < licenses.Count; i++)
        {
            LicenseDef license = licenses[i];
            if (license.Kind != LicenseKind.Crop)
            {
                continue;
            }

            foreach (string target in license.Targets)
            {
                if (string.Equals(target, definition.Id, StringComparison.Ordinal))
                {
                    return license.Name
                        + "（" + license.Cost.ToString(CultureInfo.InvariantCulture) + " 金）";
                }
            }
        }

        if (!string.IsNullOrEmpty(definition.RequiresResearch)
            && simulation.Content.Research.TryGet(
                definition.RequiresResearch,
                out ResearchDef? research,
                out _)
            && research is not null)
        {
            return "需研究 " + research.Name;
        }

        return SeedCellText.UnlockedText;
    }

    private void UpdateSeedTitle() =>
        _seedTitle.Text = "选择种子 · " + SeasonName() + "（按株扣费）";

    private void SelectSeed(string cropId)
    {
        _currentCropId = cropId;
        UpdateSeedButton();
        UpdateButtons();
        SetMode(BottomMode.Action);
    }

    private void UpdateSeedButton()
    {
        if (_host is null || string.IsNullOrEmpty(_currentCropId))
        {
            _currentSeedButton.Text = "种子";
            return;
        }

        if (_host.Simulation.Content.Crops.TryGet(_currentCropId, out CropDef? definition, out _)
            && definition is not null)
        {
            _currentSeedButton.Text = "种子 " + definition.Name + " · "
                + definition.SeedCost.ToString(CultureInfo.InvariantCulture) + " 金";
            _currentSeedButton.Icon = ResourceCatalog.Instance.SeedIcon(definition.Id)
                ?? ResourceCatalog.Instance.CropIcon(definition);
        }
    }

    private string SeasonName()
    {
        if (_host is null)
        {
            return "季节 --";
        }

        int season = _host.Simulation.Date.SeasonIndex;
        IReadOnlyList<SeasonDef> seasons = _host.Simulation.Content.Calendar.Seasons;
        if (season < 0 || season >= seasons.Count)
        {
            return "季节 --";
        }

        string name = seasons[season].Name;
        return name.EndsWith("季", System.StringComparison.Ordinal) ? name : name + "季";
    }
}
