using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.App;

public partial class Main
{

    private async Task<bool> CheckActionPanelsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control panelBodyForItems = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        float panelBodyBottomForItems =
            panelBodyForItems.GlobalPosition.Y + panelBodyForItems.Size.Y;
        // 建造面板：第 5 个 tab、建筑行与铺路/拆路/拆除按钮必须落在 PanelBody 内。
        _hud.OpenBuilds();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control buildPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel");
        Control buildRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildRows");
        Control buildActions = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildActions");
        Control buildCategories = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildCategories");
        Control buildDanger = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildDanger");
        Control buildEmpty = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildEmpty");
        Control buildEmptyState = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildEmptyState");
        Control buildScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll");
        Rect2 buildRect = buildPanel.GetGlobalRect();
        Rect2 buildScrollRect = buildScroll.GetGlobalRect();
        // 8 栋建筑超出 258 高的 PanelBody，靠 ScrollContainer 滚动；
        // 这里断言滚动区在面板内、每行按钮横向不出界，纵向滚动是设计内行为。
        bool buildFits = buildPanel.Visible
            && buildRect.Size.Y > 0f
            && buildRect.End.Y <= panelBodyBottomForItems + 0.5f
            && buildScrollRect.Size.Y > 0f
            && buildScrollRect.Position.X >= buildRect.Position.X - 0.5f
            && buildScrollRect.End.X <= buildRect.End.X + 0.5f
            && buildScrollRect.Position.Y >= buildRect.Position.Y - 0.5f
            && buildScrollRect.End.Y <= buildRect.End.Y + 0.5f
            && _hud.BuildRowCount == sim.Content.Buildings.Count;
        int buildRowsSeen = 0;
        bool buildRowButtonsInside = true;
        foreach (Node rowNode in buildRowsBox.GetChildren())
        {
            buildRowsSeen++;
            int rowButtons = 0;
            // 每行「放置」+「详情」两个按钮，都必须落在建造面板内。
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                buildRowButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            buildRowButtonsInside &= rowButtons == 2;
        }

        int categoryButtonsSeen = 0;
        bool categoryButtonsInside = buildCategories.Visible;
        foreach (Node child in buildCategories.GetChildren())
        {
            if (child is not Button categoryButton)
            {
                continue;
            }

            categoryButtonsSeen++;
            Rect2 buttonRect = categoryButton.GetGlobalRect();
            categoryButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        int dangerButtonsSeen = 0;
        bool dangerButtonsInside = buildDanger.Visible;
        foreach (Node child in buildDanger.GetChildren())
        {
            if (child is not Button dangerButton)
            {
                continue;
            }

            dangerButtonsSeen++;
            Rect2 buttonRect = dangerButton.GetGlobalRect();
            dangerButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        // 默认「全部」：分类栏 4 项、危险操作 2 项、铺路按钮只在「道路」分类出现。
        Rect2 categoryRect = buildCategories.GetGlobalRect();
        Rect2 dangerRect = buildDanger.GetGlobalRect();
        bool categoriesInside = buildCategories.Visible
            && categoryButtonsSeen == 4
            && categoryButtonsInside
            && categoryRect.Position.Y >= buildRect.Position.Y - 0.5f
            && categoryRect.End.Y <= buildRect.End.Y + 0.5f;
        bool dangerInside = buildDanger.Visible
            && dangerButtonsSeen == 2
            && dangerButtonsInside
            && dangerRect.Position.Y >= buildRect.Position.Y - 0.5f
            && dangerRect.End.Y <= buildRect.End.Y + 0.5f;
        bool allCategoryOk = _hud.BuildCategoryCount == 4
            && _hud.BuildSelectedCategory == "all"
            && _hud.BuildCategoryText == "房屋/道路/装饰/全部"
            && !buildActions.Visible
            && !_hud.BuildModeLabel.Contains("点左上角", StringComparison.Ordinal);

        _hud.SelectBuildCategory("road");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int roadActionButtonsSeen = 0;
        bool roadActionInside = buildActions.Visible;
        foreach (Node child in buildActions.GetChildren())
        {
            if (child is not Button roadButton)
            {
                continue;
            }

            roadActionButtonsSeen++;
            Rect2 buttonRect = roadButton.GetGlobalRect();
            roadActionInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f;
        }

        bool roadCategoryOk = _hud.BuildSelectedCategory == "road"
            && roadActionButtonsSeen == 1
            && roadActionInside
            && buildEmpty.Visible;

        _hud.SelectBuildCategory("decor");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool decorCategoryOk = _hud.BuildSelectedCategory == "decor"
            && !buildEmpty.Visible
            && buildEmptyState is EmptyState decorEmpty
            && decorEmpty.Visible
            && decorEmpty.HasIcon
            && decorEmpty.ActionVisible
            && decorEmpty.MessageText.Contains("尚未", StringComparison.Ordinal);

        _hud.SelectBuildCategory("all");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        bool buildPanelOk = buildFits
            && buildRowsSeen == _hud.BuildRowCount
            && buildRowButtonsInside
            && categoriesInside
            && dangerInside
            && allCategoryOk
            && roadCategoryOk
            && decorCategoryOk;

        // 土地区：行数 = LandParcels.Count，购买/清障按钮不能横向出面板。
        Control buildLandBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildLand");
        int landRowsSeen = 0;
        bool landRowsInside = true;
        foreach (Node rowNode in buildLandBox.GetChildren())
        {
            if (rowNode.Name == "LandTitle")
            {
                continue;
            }

            landRowsSeen++;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button landButton)
                {
                    continue;
                }

                Rect2 buttonRect = landButton.GetGlobalRect();
                landRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }
        }

        bool landPanelOk = landRowsSeen == _hud.LandRowCount
            && _hud.LandRowCount == sim.Content.LandParcels.Count
            && landRowsInside;

        // 加工/组合配方：行数与内容表一致，每行恰好 2 个按钮（详情 + 开工/组合）且横向不出面板。
        Control factoryRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/FactoryRows");
        Control combineRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/CombineRows");
        int factoryRowsSeen = 0;
        bool craftRowsInside = true;
        foreach (Node rowNode in factoryRowsBox.GetChildren())
        {
            if (rowNode is not Control factoryRow)
            {
                craftRowsInside = false;
                continue;
            }

            factoryRowsSeen++;
            int factoryButtons = 0;
            foreach (Node child in factoryRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                factoryButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= factoryButtons == 2;
        }

        int combineRowsSeen = 0;
        foreach (Node rowNode in combineRowsBox.GetChildren())
        {
            if (rowNode is not Control combineRow)
            {
                craftRowsInside = false;
                continue;
            }

            combineRowsSeen++;
            int combineButtons = 0;
            foreach (Node child in combineRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                combineButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= combineButtons == 2;
        }

        bool craftPanelOk = factoryRowsSeen == _hud.FactoryRecipeRowCount
            && _hud.FactoryRecipeRowCount == sim.Content.FactoryRecipes.Count
            && combineRowsSeen == _hud.CombinationRecipeRowCount
            && _hud.CombinationRecipeRowCount == sim.Content.CombinationRecipes.Count
            && craftRowsInside;

        // 工人面板：与商店同一停靠位；雇佣行 = 模板数（每行 2 个按钮：详情 + 雇），
        // 在岗行 = 工人数（每行 4 个按钮：头像 / 详情 / 装备 / 解雇），行内按钮不出面板。
        _hud.OpenWorkers();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control workerPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel");
        Control hireList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/HireList");
        Control workerList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/WorkerList");
        Rect2 workerRect = workerPanel.GetGlobalRect();
        bool workerPanelFits = workerPanel.Visible
            && workerRect.Size.Y > 0f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f;
        int workerHireRowsSeen = 0;
        int workerHireButtonsSeen = 0;
        bool workerButtonsInside = true;
        foreach (Node rowNode in hireList.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            workerHireRowsSeen++;
            int hireRowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button hireButton)
                {
                    continue;
                }

                hireRowButtons++;
                workerHireButtonsSeen++;
                Rect2 buttonRect = hireButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }

            workerButtonsInside &= hireRowButtons == 2;
        }

        int workerRowsSeen = 0;
        foreach (Node rowNode in workerList.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            workerRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }

            workerButtonsInside &= rowButtons == 4;
        }

        bool workerPanelOk = workerPanelFits
            && workerHireRowsSeen == _hud.WorkerHireRowCount
            && _hud.WorkerHireRowCount == sim.Content.Workers.Count
            && workerHireButtonsSeen == workerHireRowsSeen * 2
            && workerRowsSeen == _hud.WorkerRowCount
            && _hud.WorkerRowCount == sim.Rules.Workers.WorkerCount()
            && workerButtonsInside;

        // 工人名称搜索行：位于 HeaderRow 与 WorkerFilterRow 之间，面板高 452（324+64+64）；
        // 输入框 + 清除按钮不出面板/不重叠；默认全量，命中现场统计，无命中出搜索空态，清除还原。
        Control workerHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/HeaderRow");
        Control workerScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll");
        Control workerSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerSearchRow");
        Control workerFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerFilterRow");
        Control workerSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerSearchRow/WorkerSearchEdit");
        Control workerSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerSearchRow/WorkerSearchClearButton");
        Rect2 workerHeaderRect = workerHeader.GetGlobalRect();
        Rect2 workerScrollRect = workerScroll.GetGlobalRect();
        Rect2 workerSearchRowRect = workerSearchRow.GetGlobalRect();
        Rect2 workerFilterRowRect = workerFilterRow.GetGlobalRect();
        Rect2 workerSearchEditRect = workerSearchEditNode.GetGlobalRect();
        Rect2 workerSearchClearRect = workerSearchClearNode.GetGlobalRect();
        bool InsideWorkerRect(Rect2 inner) =>
            inner.Position.X >= workerRect.Position.X - 0.5f
            && inner.Position.Y >= workerRect.Position.Y - 0.5f
            && inner.End.X <= workerRect.End.X + 0.5f
            && inner.End.Y <= workerRect.End.Y + 0.5f;
        bool WorkerOverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;

        int workerHireRowsTotal = _hud.WorkerHireRowCount;
        int workerRowsTotal = _hud.WorkerRowCount;
        int workerTotalRows = workerHireRowsTotal + workerRowsTotal;
        bool workerSearchOk = workerPanel.Visible
            && workerRect.Size.Y > 0f
            && Mathf.Abs(workerRect.Size.Y - 452f) <= 1f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f
            && workerSearchRow is HBoxContainer
            && workerSearchRow.Visible
            && workerSearchRow.IsVisibleInTree()
            && workerFilterRow is HBoxContainer
            && workerFilterRow.Visible
            && workerFilterRow.IsVisibleInTree()
            && workerHeader.Visible
            && workerScroll.Visible
            && workerSearchEditNode is LineEdit workerSearchEdit
            && workerSearchClearNode is Button workerSearchClear
            && workerSearchClear is TouchTarget
            && workerSearchEdit.Visible
            && workerSearchEdit.IsVisibleInTree()
            && workerSearchClear.Visible
            && workerSearchClear.IsVisibleInTree()
            && workerSearchRow.GetParent() == workerHeader.GetParent()
            && workerSearchEdit.GetParent() == workerSearchRow
            && workerSearchClear.GetParent() == workerSearchRow
            && workerHeader.GetIndex() < workerSearchRow.GetIndex()
            && workerSearchRow.GetIndex() < workerFilterRow.GetIndex()
            && workerFilterRow.GetIndex() < workerScroll.GetIndex()
            && workerSearchEdit.PlaceholderText == "搜索名称"
            && workerSearchEdit.ClearButtonEnabled
            && workerSearchClear.Text == "清除"
            && workerSearchRowRect.Size.X > 0f
            && workerSearchRowRect.Size.Y > 0f
            && workerSearchEditRect.Size.X > 0f
            && workerSearchEditRect.Size.Y >= 56f - 0.5f
            && workerSearchClearRect.Size.X >= 88f - 0.5f
            && workerSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideWorkerRect(workerSearchRowRect)
            && InsideWorkerRect(workerSearchEditRect)
            && InsideWorkerRect(workerSearchClearRect)
            && RectInside(workerSearchEditRect, workerSearchRowRect, 0.5f)
            && RectInside(workerSearchClearRect, workerSearchRowRect, 0.5f)
            && !WorkerOverlapBeyondHalf(workerSearchEditRect, workerSearchClearRect)
            && workerSearchRowRect.Position.Y >= workerHeaderRect.End.Y - 0.5f
            && workerSearchRowRect.End.Y <= workerFilterRowRect.Position.Y + 0.5f
            && workerFilterRowRect.End.Y <= workerScrollRect.Position.Y + 0.5f
            && _hud.WorkerSearch == string.Empty
            && _hud.WorkerSearchMatchCount == workerTotalRows
            && _hud.WorkerVisibleRowCount == workerTotalRows
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible;

        bool tierLayoutsOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tierLayoutsOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierWorkerRect = workerPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            workerSearchOk &= tierWorkerRect.Size.Y > 0f
                && Mathf.Abs(tierWorkerRect.Size.Y - 452f) <= 1f
                && tierWorkerRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierWorkerRect.Position.X >= -0.5f
                && tierWorkerRect.End.X <= tierViewport.X + 0.5f;
        }

        tierLayoutsOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        workerSearchOk &= tierLayoutsOk;

        string WorkerSearchNorm(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();
        bool WorkerSearchNameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        string workerSearchQuery = string.Empty;
        for (int h = 0; h < sim.Content.Workers.Count && workerSearchQuery.Length == 0; h++)
        {
            string name = (sim.Content.Workers[h].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                workerSearchQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        string normalizedWorkerSearchQuery = WorkerSearchNorm(workerSearchQuery);
        int expectedWorkerSearchHits = 0;
        for (int h = 0; h < sim.Content.Workers.Count; h++)
        {
            if (WorkerSearchNameMatches(sim.Content.Workers[h].Name, normalizedWorkerSearchQuery))
            {
                expectedWorkerSearchHits++;
            }
        }

        foreach (EntityId workerEntity in sim.World.EntitiesWith<Worker>())
        {
            if (sim.World.TryGet(workerEntity, out Worker workerState)
                && sim.Content.Workers.Contains(workerState.WorkerHandle)
                && WorkerSearchNameMatches(
                    sim.Content.Workers[workerState.WorkerHandle].Name,
                    normalizedWorkerSearchQuery))
            {
                expectedWorkerSearchHits++;
            }
        }

        if (workerSearchQuery.Length > 0 && expectedWorkerSearchHits > 0)
        {
            _hud.SetWorkerSearch(workerSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            workerSearchOk &= _hud.WorkerSearch == normalizedWorkerSearchQuery
                && _hud.WorkerVisibleRowCount == expectedWorkerSearchHits
                && _hud.WorkerHireRowCount == workerHireRowsTotal
                && _hud.WorkerRowCount == workerRowsTotal;
            _hud.SetWorkerSearch("__none__");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            workerSearchOk &= _hud.WorkerSearchEmpty
                && _hud.WorkerSearchEmptyVisible
                && _hud.WorkerVisibleRowCount == 0
                && (workerHireRowsTotal == 0 || !_hud.WorkerHireTitleVisible)
                && (workerRowsTotal == 0 || !_hud.WorkerListTitleVisible);
            _hud.ClearWorkerSearch();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            workerSearchOk &= _hud.WorkerSearch == string.Empty
                && _hud.WorkerVisibleRowCount == workerTotalRows
                && _hud.WorkerSearchMatchCount == workerTotalRows
                && !_hud.WorkerSearchEmpty
                && !_hud.WorkerSearchEmptyVisible
                && _hud.WorkerHireTitleVisible
                && _hud.WorkerListTitleVisible;
        }
        else
        {
            workerSearchOk = false;
        }

        _hud.ClearWorkerSearch();

        // 工人状态筛选行：第 105 项在名称搜索行下新增全部/可雇/在岗三个互斥按钮，
        // 面板高 452（324+64+64）；默认全量，切档按现场 ValidateHireWorker / 在岗实体现算。
        Rect2 filterRowRect = workerFilterRow.GetGlobalRect();
        string[] workerFilterLabels = { "全部", "可雇", "在岗" };
        float[] workerFilterWidths = { 88f, 120f, 120f };
        var workerFilterButtons = new Button[3];
        bool workerFilterOk = workerFilterRow is HBoxContainer
            && workerFilterRow.Visible
            && workerFilterRow.IsVisibleInTree()
            && workerFilterRow.GetParent() == workerSearchRow.GetParent()
            && workerSearchRowRect.End.Y <= filterRowRect.Position.Y + 0.5f
            && filterRowRect.End.Y <= workerScrollRect.Position.Y + 0.5f
            && Mathf.Abs(workerRect.Size.Y - 452f) <= 1f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f
            && _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(2);

        int workerCanHireVisible = 0;
        int workerOnDutyVisible = 0;
        int workerAllVisible = 0;
        for (int h = 0; h < sim.Content.Workers.Count; h++)
        {
            string workerId = sim.Content.Workers[h].Id;
            if (sim.Content.Workers.TryGet(workerId, out WorkerDef? workerDef, out _)
                && workerDef is not null)
            {
                workerAllVisible++;
                if (_simHost.ValidateHireWorker(workerId).IsSuccess)
                {
                    workerCanHireVisible++;
                }
            }
        }

        var workerOnDutyIds = new List<int>();
        foreach (EntityId workerEntity in sim.World.EntitiesWith<Worker>())
        {
            workerOnDutyIds.Add(workerEntity.Value);
        }

        workerOnDutyIds.Sort();
        for (int h = 0; h < workerOnDutyIds.Count; h++)
        {
            if (sim.World.TryGet(new EntityId(workerOnDutyIds[h]), out Worker workerState)
                && sim.Content.Workers.Contains(workerState.WorkerHandle)
                && sim.Content.Workers[workerState.WorkerHandle] is WorkerDef)
            {
                workerOnDutyVisible++;
            }
        }

        workerAllVisible += workerOnDutyVisible;

        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.WorkerFilterButtonAt(i);
            workerFilterButtons[i] = button;
            workerFilterOk &= button is TouchTarget
                && button.Visible
                && button.IsVisibleInTree()
                && button.GetParent() == workerFilterRow
                && button.Text == workerFilterLabels[i]
                && _hud.WorkerFilterTextAt(i) == workerFilterLabels[i]
                && button.Size.X >= workerFilterWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsideWorkerRect(button.GetGlobalRect());
        }

        for (int i = 0; i < 3; i++)
        {
            for (int j = i + 1; j < 3; j++)
            {
                workerFilterOk &= workerFilterButtons[i] is not null
                    && workerFilterButtons[j] is not null
                    && !WorkerOverlapBeyondHalf(
                        workerFilterButtons[i].GetGlobalRect(),
                        workerFilterButtons[j].GetGlobalRect());
            }
        }

        workerFilterOk &= _hud.WorkerVisibleRowCount == workerAllVisible
            && !_hud.WorkerFilterEmptyVisible;

        bool workerFilterTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            workerFilterTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierWorkerRect = workerPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            workerFilterOk &= tierWorkerRect.Size.Y > 0f
                && Mathf.Abs(tierWorkerRect.Size.Y - 452f) <= 1f
                && tierWorkerRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierWorkerRect.Position.X >= -0.5f
                && tierWorkerRect.End.X <= tierViewport.X + 0.5f;
            for (int i = 0; i < 3; i++)
            {
                Button button = _hud.WorkerFilterButtonAt(i);
                Rect2 buttonRect = button.GetGlobalRect();
                workerFilterOk &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= tierWorkerRect.Position.X - 0.5f
                    && buttonRect.Position.Y >= tierWorkerRect.Position.Y - 0.5f
                    && buttonRect.End.X <= tierWorkerRect.End.X + 0.5f
                    && buttonRect.End.Y <= tierWorkerRect.End.Y + 0.5f;
            }
        }

        workerFilterTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        workerFilterOk &= workerFilterTiersOk;

        bool WorkerFilterEmptyExpected(int count) => count == 0 && workerAllVisible > 0;
        _hud.PressWorkerFilter(1);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerFilterOk &= _hud.WorkerFilter == "canHire"
            && _hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(2)
            && _hud.WorkerVisibleRowCount == workerCanHireVisible
            && _hud.WorkerHireRowCount == workerHireRowsTotal
            && _hud.WorkerRowCount == workerRowsTotal
            && _hud.WorkerFilterEmpty == WorkerFilterEmptyExpected(workerCanHireVisible)
            && _hud.WorkerFilterEmptyVisible == WorkerFilterEmptyExpected(workerCanHireVisible);

        _hud.PressWorkerFilter(2);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerFilterOk &= _hud.WorkerFilter == "onDuty"
            && _hud.WorkerFilterPressedAt(2)
            && !_hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && _hud.WorkerVisibleRowCount == workerOnDutyVisible
            && _hud.WorkerHireRowCount == workerHireRowsTotal
            && _hud.WorkerRowCount == workerRowsTotal
            && _hud.WorkerFilterEmpty == WorkerFilterEmptyExpected(workerOnDutyVisible)
            && _hud.WorkerFilterEmptyVisible == WorkerFilterEmptyExpected(workerOnDutyVisible);

        _hud.PressWorkerFilter(0);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerFilterOk &= _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(2)
            && _hud.WorkerVisibleRowCount == workerAllVisible
            && !_hud.WorkerFilterEmpty
            && !_hud.WorkerFilterEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible;

        // 工人排序按钮：运行期挂在 WorkerFilterRow 行尾（3 个状态 tab 之后），170×56
        // TouchTarget、默认文案「排序：默认」；真实 Pressed 四档循环，顺序按现场
        // Content.Workers（Name / Power）与在岗 Worker 实体（模板名 + worker.Power）现算。
        _hud.ClearWorkerSearch();
        _hud.SetWorkerFilter(string.Empty);
        _hud.SetWorkerSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button workerSortButton = _hud.WorkerSortButtonNode;
        Rect2 workerSortRect = workerSortButton.GetGlobalRect();
        bool workerSortOk = workerPanel.Visible
            && Mathf.Abs(workerRect.Size.Y - 452f) <= 1f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f
            && workerSortButton is TouchTarget workerSortTarget
            && workerSortButton.Visible
            && workerSortButton.IsVisibleInTree()
            && workerSortButton.Name == "WorkerSortButton"
            && workerSortButton.Text == "排序：默认"
            && workerSortButton.GetParent() == workerFilterRow
            && !workerSortTarget.ToggleMode
            && workerSortButton.ButtonGroup is null
            && workerSortButton.Size.X >= 170f - 0.5f
            && workerSortButton.Size.Y >= 56f - 0.5f
            && workerSortRect.Size.X >= 170f - 0.5f
            && workerSortRect.Size.Y >= 56f - 0.5f
            && InsideWorkerRect(workerSortRect)
            && workerSortRect.Position.X >= -0.5f
            && workerSortRect.End.X <= viewport.X + 0.5f
            && workerFilterRow.GetChildCount() == 3 + 1
            && workerFilterRow.GetChild(3) == workerSortButton
            && workerFilterRow.GetChild(0) == _hud.WorkerFilterButtonAt(0)
            && workerFilterRow.GetChild(1) == _hud.WorkerFilterButtonAt(1)
            && workerFilterRow.GetChild(2) == _hud.WorkerFilterButtonAt(2)
            && _hud.WorkerFilterTabs == 3
            && _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && _hud.WorkerSort == string.Empty
            && _hud.WorkerSortLabel == "排序：默认";
        for (int i = 0; i < 3; i++)
        {
            workerSortOk &= !WorkerOverlapBeyondHalf(
                workerFilterButtons[i].GetGlobalRect(),
                workerSortRect);
        }

        int workerSortHireTotal = sim.Content.Workers.Count;
        var workerSortHireIds = new string[workerSortHireTotal];
        var workerSortHireNames = new string[workerSortHireTotal];
        var workerSortHirePowers = new int[workerSortHireTotal];
        for (int h = 0; h < workerSortHireTotal; h++)
        {
            workerSortHireIds[h] = sim.Content.Workers[h].Id;
            workerSortHireNames[h] = sim.Content.Workers[h].Name ?? string.Empty;
            workerSortHirePowers[h] = sim.Content.Workers[h].Power;
        }

        var workerSortOnDutyIds = new List<int>();
        foreach (EntityId workerEntity in sim.World.EntitiesWith<Worker>())
        {
            workerSortOnDutyIds.Add(workerEntity.Value);
        }

        workerSortOnDutyIds.Sort();
        int workerSortOnDutyTotal = workerSortOnDutyIds.Count;
        var workerSortOnDutyNames = new string[workerSortOnDutyTotal];
        var workerSortOnDutyPowers = new int[workerSortOnDutyTotal];
        for (int h = 0; h < workerSortOnDutyTotal; h++)
        {
            workerSortOnDutyNames[h] = string.Empty;
            workerSortOnDutyPowers[h] = 0;
            if (sim.World.TryGet(new EntityId(workerSortOnDutyIds[h]), out Worker onDutyWorker)
                && sim.Content.Workers.Contains(onDutyWorker.WorkerHandle)
                && sim.Content.Workers[onDutyWorker.WorkerHandle] is WorkerDef onDutyDef)
            {
                workerSortOnDutyNames[h] = onDutyDef.Name ?? string.Empty;
                workerSortOnDutyPowers[h] = onDutyWorker.Power;
            }
        }

        int[] WorkerSortOrder(int count, Comparison<int> compare)
        {
            var order = new List<int>(count);
            for (int h = 0; h < count; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] WorkerSortOrderFor(string[] names, int[] powers, string sort)
        {
            int count = names.Length;
            if (sort == "name")
            {
                return WorkerSortOrder(count, (a, b) =>
                {
                    int primary = string.CompareOrdinal(
                        names[a].ToLowerInvariant(),
                        names[b].ToLowerInvariant());
                    if (primary != 0)
                    {
                        return primary;
                    }

                    int exact = string.CompareOrdinal(names[a], names[b]);
                    return exact != 0 ? exact : a.CompareTo(b);
                });
            }

            if (sort == "powerAsc")
            {
                return WorkerSortOrder(count, (a, b) =>
                {
                    int primary = powers[a].CompareTo(powers[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            if (sort == "powerDesc")
            {
                return WorkerSortOrder(count, (a, b) =>
                {
                    int primary = powers[b].CompareTo(powers[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            return WorkerSortOrder(count, (a, b) => a.CompareTo(b));
        }

        int[] workerSortHireDefaultOrder =
            WorkerSortOrderFor(workerSortHireNames, workerSortHirePowers, string.Empty);
        int[] workerSortHireNameOrder =
            WorkerSortOrderFor(workerSortHireNames, workerSortHirePowers, "name");
        int[] workerSortHirePowerAscOrder =
            WorkerSortOrderFor(workerSortHireNames, workerSortHirePowers, "powerAsc");
        int[] workerSortHirePowerDescOrder =
            WorkerSortOrderFor(workerSortHireNames, workerSortHirePowers, "powerDesc");
        int[] workerSortOnDutyDefaultOrder =
            WorkerSortOrderFor(workerSortOnDutyNames, workerSortOnDutyPowers, string.Empty);
        int[] workerSortOnDutyNameOrder =
            WorkerSortOrderFor(workerSortOnDutyNames, workerSortOnDutyPowers, "name");
        int[] workerSortOnDutyPowerAscOrder =
            WorkerSortOrderFor(workerSortOnDutyNames, workerSortOnDutyPowers, "powerAsc");
        int[] workerSortOnDutyPowerDescOrder =
            WorkerSortOrderFor(workerSortOnDutyNames, workerSortOnDutyPowers, "powerDesc");
        string WorkerSortHireFirstId(int[] order) =>
            workerSortHireTotal > 0 ? workerSortHireIds[order[0]] : string.Empty;
        int WorkerSortOnDutyFirstId(int[] order) =>
            workerSortOnDutyTotal > 0 ? workerSortOnDutyIds[order[0]] : 0;

        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerSortOk &= _hud.WorkerSort == "name"
            && _hud.WorkerSortLabel == "排序：名称"
            && _hud.WorkerSortButtonNode.Text == _hud.WorkerSortLabel;
        if (workerSortHireTotal > 0)
        {
            workerSortOk &= _hud.WorkerHireIdAt(0)
                == WorkerSortHireFirstId(workerSortHireNameOrder);
        }

        if (workerSortOnDutyTotal > 0)
        {
            workerSortOk &= _hud.WorkerIdAt(0)
                == WorkerSortOnDutyFirstId(workerSortOnDutyNameOrder);
        }

        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerSortOk &= _hud.WorkerSort == "powerAsc"
            && _hud.WorkerSortLabel == "排序：力量↑"
            && _hud.WorkerSortButtonNode.Text == _hud.WorkerSortLabel;
        if (workerSortHireTotal > 0)
        {
            workerSortOk &= _hud.WorkerHireIdAt(0)
                == WorkerSortHireFirstId(workerSortHirePowerAscOrder);
        }

        if (workerSortOnDutyTotal > 0)
        {
            workerSortOk &= _hud.WorkerIdAt(0)
                == WorkerSortOnDutyFirstId(workerSortOnDutyPowerAscOrder);
        }

        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerSortOk &= _hud.WorkerSort == "powerDesc"
            && _hud.WorkerSortLabel == "排序：力量↓"
            && _hud.WorkerSortButtonNode.Text == _hud.WorkerSortLabel;
        if (workerSortHireTotal > 0)
        {
            workerSortOk &= _hud.WorkerHireIdAt(0)
                == WorkerSortHireFirstId(workerSortHirePowerDescOrder);
        }

        if (workerSortOnDutyTotal > 0)
        {
            workerSortOk &= _hud.WorkerIdAt(0)
                == WorkerSortOnDutyFirstId(workerSortOnDutyPowerDescOrder);
        }

        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerSortOk &= _hud.WorkerSort == string.Empty
            && _hud.WorkerSortLabel == "排序：默认"
            && _hud.WorkerSortButtonNode.Text == _hud.WorkerSortLabel;
        if (workerSortHireTotal > 0)
        {
            workerSortOk &= _hud.WorkerHireIdAt(0)
                == WorkerSortHireFirstId(workerSortHireDefaultOrder);
        }

        if (workerSortOnDutyTotal > 0)
        {
            workerSortOk &= _hud.WorkerIdAt(0)
                == WorkerSortOnDutyFirstId(workerSortOnDutyDefaultOrder);
        }

        _hud.SetWorkerSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        workerSortOk &= _hud.WorkerSort == string.Empty
            && _hud.WorkerSortLabel == "排序：默认"
            && _hud.WorkerSortButtonNode.Text == "排序：默认"
            && _hud.WorkerVisibleRowCount == workerAllVisible
            && !_hud.WorkerSearchEmptyVisible
            && !_hud.WorkerFilterEmptyVisible;
        if (workerSortHireTotal > 0)
        {
            workerSortOk &= _hud.WorkerHireIdAt(0)
                == WorkerSortHireFirstId(workerSortHireDefaultOrder)
                && _hud.WorkerHireIdAt(0) == workerSortHireIds[0];
        }

        if (workerSortOnDutyTotal > 0)
        {
            workerSortOk &= _hud.WorkerIdAt(0)
                == WorkerSortOnDutyFirstId(workerSortOnDutyDefaultOrder)
                && _hud.WorkerIdAt(0) == workerSortOnDutyIds[0];
        }

        bool workerSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            workerSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierWorkerRect = workerPanel.GetGlobalRect();
            Rect2 tierWorkerSortRect = workerSortButton.GetGlobalRect();
            workerSortTiersOk &= tierWorkerSortRect.Size.X > 0f
                && tierWorkerSortRect.Size.Y > 0f
                && tierWorkerSortRect.Position.X >= tierWorkerRect.Position.X - 0.5f
                && tierWorkerSortRect.Position.Y >= tierWorkerRect.Position.Y - 0.5f
                && tierWorkerSortRect.End.X <= tierWorkerRect.End.X + 0.5f
                && tierWorkerSortRect.End.Y <= tierWorkerRect.End.Y + 0.5f;
        }

        workerSortTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        workerSortOk &= workerSortTiersOk;

        _hud.SetWorkerFilter(string.Empty);
        _hud.ClearWorkerSearch();
        _hud.CloseWorkers();

        // 采集/车库面板：与工人面板同一停靠位；行数与内容表一致，
        // 采集每行 2 个按钮（详情 + 采集）、车库每行 1 个按钮且不出面板。
        // 第 97 项起采集面板多出状态筛选行，第 103 项再加名称搜索行；面板加高 64 后
        // GatherScroll 视口 204，3 行内容 172 已可全显：断言滚动区在面板内、每行按钮不越界。
        _hud.OpenGathering();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control gatherPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control gatherScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll");
        Control gatherRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll/GatherRows");
        Rect2 gatherRect = gatherPanel.GetGlobalRect();
        Rect2 gatherScrollRect = gatherScroll.GetGlobalRect();
        Rect2 gatherRowsRect = gatherRows.GetGlobalRect();
        int gatherRowsSeen = 0;
        int gatherButtonsSeen = 0;
        bool gatherRowsInside = gatherPanel.Visible
            && gatherRect.Size.Y > 0f
            && gatherRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && gatherRect.Position.X >= -0.5f
            && gatherRect.End.X <= viewport.X + 0.5f
            && RectInside(gatherScrollRect, gatherRect, 0.5f);
        foreach (Node rowNode in gatherRows.GetChildren())
        {
            gatherRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button gatherButton)
                {
                    continue;
                }

                rowButtons++;
                gatherButtonsSeen++;
                Rect2 buttonRect = gatherButton.GetGlobalRect();
                gatherRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= gatherRect.Position.X - 0.5f
                    && buttonRect.End.X <= gatherRect.End.X + 0.5f
                    && buttonRect.Position.Y >= gatherRowsRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= gatherRowsRect.End.Y + 0.5f;
            }

            gatherRowsInside &= rowButtons == 2;
        }

        bool gatherPanelOk = gatherRowsInside
            && gatherButtonsSeen == _hud.GatherRowCount * 2
            && gatherRowsSeen == _hud.GatherRowCount
            && _hud.GatherRowCount == sim.Content.GatheringNodes.Count;
        bool gatherAllHeaderOk = GatherAllHeaderOk(out string gatherAllDetail);

        // 采集状态筛选行：HeaderRow 与 GatherScroll 之间的四个互斥按钮（全部/可采/冷却/季节关闭），
        // 默认「全部」按下；切换只改可见行数，行数不变，0 行档位显示筛选空态。
        Control gatherVBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox");
        Control gatherHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow");
        Control gatherFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherFilterRow");
        Rect2 gatherFilterRowRect = gatherFilterRow.GetGlobalRect();
        bool InsideGatherRect(Rect2 inner) =>
            inner.Position.X >= gatherRect.Position.X - 0.5f
            && inner.Position.Y >= gatherRect.Position.Y - 0.5f
            && inner.End.X <= gatherRect.End.X + 0.5f
            && inner.End.Y <= gatherRect.End.Y + 0.5f;
        bool GatherOverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;

        int gatherReadyExpected = 0;
        int gatherCooldownExpected = 0;
        int gatherClosedExpected = 0;
        for (int i = 0; i < sim.Content.GatheringNodes.Count; i++)
        {
            CommandResult gatherCheck = sim.Validate(new Gather(sim.Content.GatheringNodes[i].Id));
            if (gatherCheck.IsSuccess)
            {
                gatherReadyExpected++;
            }
            else if (gatherCheck.Error == CommandError.SeasonClosed)
            {
                gatherClosedExpected++;
            }
            else
            {
                gatherCooldownExpected++;
            }
        }

        bool GatherFilterCountOk(int expected) =>
            expected > 0
                ? _hud.GatherVisibleRowCount == expected && !_hud.GatherFilterEmptyVisible
                : sim.Content.GatheringNodes.Count > 0
                    ? _hud.GatherVisibleRowCount == 0 && _hud.GatherFilterEmptyVisible
                    : _hud.GatherVisibleRowCount == 0 && !_hud.GatherFilterEmptyVisible;

        string[] gatherFilterLabels = { "全部", "可采", "冷却", "季节关闭" };
        float[] gatherFilterWidths = { 88f, 120f, 120f, 144f };
        var gatherFilterRects = new List<Rect2>();
        int gatherRowCountBefore = _hud.GatherRowCount;
        bool gatherFilterOk = gatherPanel.Visible
            && gatherFilterRow.Visible
            && gatherFilterRow.IsVisibleInTree()
            && gatherFilterRow is HBoxContainer
            && gatherFilterRow.GetParent() == gatherVBox
            && gatherHeader.GetIndex() < gatherFilterRow.GetIndex()
            && gatherFilterRow.GetIndex() < gatherScroll.GetIndex()
            && gatherFilterRowRect.Size.X > 0f
            && gatherFilterRowRect.Size.Y > 0f
            && gatherFilterRowRect.Size.Y <= 56.5f
            && gatherFilterRowRect.End.Y <= gatherScrollRect.Position.Y + 0.5f
            && InsideGatherRect(gatherFilterRowRect)
            && _hud.GatherFilter == string.Empty
            && _hud.GatherFilterTabs == 4
            && _hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(3)
            && _hud.GatherVisibleRowCount == sim.Content.GatheringNodes.Count
            && _hud.GatherRowCount == gatherRowCountBefore;
        for (int i = 0; i < 4; i++)
        {
            Button gatherFilterButton = _hud.GatherFilterButton(i);
            if (gatherFilterButton is null)
            {
                gatherFilterOk = false;
                continue;
            }

            Rect2 gatherFilterRect = gatherFilterButton.GetGlobalRect();
            bool singleOk = gatherFilterButton is TouchTarget
                && gatherFilterButton.Visible
                && gatherFilterButton.IsVisibleInTree()
                && gatherFilterButton.Text == gatherFilterLabels[i]
                && _hud.GatherFilterTextAt(i) == gatherFilterLabels[i]
                && gatherFilterButton.GetParent() == gatherFilterRow
                && gatherFilterButton.Size.X >= gatherFilterWidths[i] - 0.5f
                && gatherFilterButton.Size.Y >= 56f - 0.5f
                && InsideGatherRect(gatherFilterRect);
            for (int r = 0; r < gatherFilterRects.Count; r++)
            {
                singleOk &= !GatherOverlapBeyondHalf(gatherFilterRects[r], gatherFilterRect);
            }

            gatherFilterRects.Add(gatherFilterRect);
            gatherFilterOk &= singleOk;
        }

        _hud.SetGatherFilter("ready");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        gatherFilterOk &= _hud.GatherFilter == "ready"
            && _hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(3)
            && GatherFilterCountOk(gatherReadyExpected)
            && _hud.GatherRowCount == gatherRowCountBefore;
        _hud.SetGatherFilter("closed");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        gatherFilterOk &= _hud.GatherFilter == "closed"
            && _hud.GatherFilterPressedAt(3)
            && !_hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(2)
            && GatherFilterCountOk(gatherClosedExpected)
            && _hud.GatherRowCount == gatherRowCountBefore;
        _hud.SetGatherFilter("cooldown");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        gatherFilterOk &= _hud.GatherFilter == "cooldown"
            && _hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(3)
            && GatherFilterCountOk(gatherCooldownExpected)
            && _hud.GatherRowCount == gatherRowCountBefore;
        _hud.SetGatherFilter(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        gatherFilterOk &= _hud.GatherFilter == string.Empty
            && _hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(3)
            && _hud.GatherVisibleRowCount == gatherRowCountBefore
            && _hud.GatherRowCount == gatherRowCountBefore
            && !_hud.GatherFilterEmptyVisible;

        // 采集名称搜索行：位于 HeaderRow 与 GatherFilterRow 之间，面板高 388（324+64）；
        // 输入框 + 清除按钮不出面板/不重叠；默认全量，命中现场统计，无命中出搜索空态，清除还原。
        Control gatherSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherSearchRow");
        Control gatherSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherSearchRow/GatherSearchEdit");
        Control gatherSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherSearchRow/GatherSearchClearButton");
        Rect2 gatherHeaderRect = gatherHeader.GetGlobalRect();
        Rect2 gatherSearchRowRect = gatherSearchRow.GetGlobalRect();
        Rect2 gatherSearchEditRect = gatherSearchEditNode.GetGlobalRect();
        Rect2 gatherSearchClearRect = gatherSearchClearNode.GetGlobalRect();
        bool gatherSearchOk = gatherPanel.Visible
            && gatherRect.Size.Y > 0f
            && Mathf.Abs(gatherRect.Size.Y - 388f) <= 1f
            && gatherRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && gatherRect.Position.X >= -0.5f
            && gatherRect.End.X <= viewport.X + 0.5f
            && gatherSearchRow is HBoxContainer
            && gatherSearchRow.Visible
            && gatherSearchRow.IsVisibleInTree()
            && gatherHeader.Visible
            && gatherFilterRow.Visible
            && gatherScroll.Visible
            && gatherSearchEditNode is LineEdit gatherSearchEdit
            && gatherSearchClearNode is Button gatherSearchClear
            && gatherSearchClear is TouchTarget
            && gatherSearchEdit.Visible
            && gatherSearchEdit.IsVisibleInTree()
            && gatherSearchClear.Visible
            && gatherSearchClear.IsVisibleInTree()
            && gatherSearchRow.GetParent() == gatherVBox
            && gatherSearchEdit.GetParent() == gatherSearchRow
            && gatherSearchClear.GetParent() == gatherSearchRow
            && gatherHeader.GetIndex() < gatherSearchRow.GetIndex()
            && gatherSearchRow.GetIndex() < gatherFilterRow.GetIndex()
            && gatherFilterRow.GetIndex() < gatherScroll.GetIndex()
            && gatherSearchEdit.PlaceholderText == "搜索名称"
            && gatherSearchEdit.ClearButtonEnabled
            && gatherSearchClear.Text == "清除"
            && gatherSearchRowRect.Size.X > 0f
            && gatherSearchRowRect.Size.Y >= 56f - 0.5f
            && gatherSearchRowRect.Size.Y <= 56.5f
            && gatherSearchEditRect.Size.X > 0f
            && gatherSearchEditRect.Size.Y >= 56f - 0.5f
            && gatherSearchClearRect.Size.X >= 88f - 0.5f
            && gatherSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideGatherRect(gatherSearchRowRect)
            && InsideGatherRect(gatherSearchEditRect)
            && InsideGatherRect(gatherSearchClearRect)
            && RectInside(gatherSearchEditRect, gatherSearchRowRect, 0.5f)
            && RectInside(gatherSearchClearRect, gatherSearchRowRect, 0.5f)
            && !GatherOverlapBeyondHalf(gatherSearchEditRect, gatherSearchClearRect)
            && gatherSearchRowRect.Position.Y >= gatherHeaderRect.End.Y - 0.5f
            && gatherSearchRowRect.End.Y <= gatherFilterRowRect.Position.Y + 0.5f
            && _hud.GatherSearch == string.Empty
            && _hud.GatherSearchMatchCount == _hud.GatherRowCount
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount;

        bool gatherTierLayoutsOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            gatherTierLayoutsOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierGatherRect = gatherPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            gatherSearchOk &= tierGatherRect.Size.Y > 0f
                && Mathf.Abs(tierGatherRect.Size.Y - 388f) <= 1f
                && tierGatherRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierGatherRect.Position.X >= -0.5f
                && tierGatherRect.End.X <= tierViewport.X + 0.5f;
        }

        gatherTierLayoutsOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        gatherSearchOk &= gatherTierLayoutsOk;

        string GatherSearchNorm(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();
        bool GatherSearchNameMatches(string? name, string normalizedSearch) =>
            normalizedSearch.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedSearch, StringComparison.Ordinal);

        string gatherSearchQuery = string.Empty;
        for (int h = 0; h < sim.Content.GatheringNodes.Count && gatherSearchQuery.Length == 0; h++)
        {
            string name = (sim.Content.GatheringNodes[h].Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                continue;
            }

            string two = name.Length >= 2 ? name.Substring(0, 2) : name;
            if (GatherSearchNameMatches(name, GatherSearchNorm(two)))
            {
                gatherSearchQuery = two;
                break;
            }

            string one = name.Substring(0, 1);
            if (one != two && GatherSearchNameMatches(name, GatherSearchNorm(one)))
            {
                gatherSearchQuery = one;
            }
        }

        string normalizedGatherSearchQuery = GatherSearchNorm(gatherSearchQuery);
        int expectedGatherSearchHits = 0;
        for (int h = 0; h < sim.Content.GatheringNodes.Count; h++)
        {
            if (GatherSearchNameMatches(
                    sim.Content.GatheringNodes[h].Name,
                    normalizedGatherSearchQuery))
            {
                expectedGatherSearchHits++;
            }
        }

        int gatherSearchTotal = _hud.GatherRowCount;
        if (gatherSearchQuery.Length > 0 && expectedGatherSearchHits > 0)
        {
            _hud.SetGatherSearch(gatherSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            gatherSearchOk &= _hud.GatherSearch == normalizedGatherSearchQuery
                && _hud.GatherSearchMatchCount == expectedGatherSearchHits
                && _hud.GatherVisibleRowCount == expectedGatherSearchHits
                && _hud.GatherRowCount == gatherSearchTotal;
            _hud.SetGatherSearch("__none__");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            gatherSearchOk &= _hud.GatherSearchEmpty
                && _hud.GatherSearchEmptyVisible
                && _hud.GatherVisibleRowCount == 0
                && _hud.GatherRowCount == gatherSearchTotal;
            _hud.ClearGatherSearch();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            gatherSearchOk &= _hud.GatherSearch == string.Empty
                && _hud.GatherVisibleRowCount == gatherSearchTotal
                && _hud.GatherSearchMatchCount == gatherSearchTotal
                && !_hud.GatherSearchEmpty
                && !_hud.GatherSearchEmptyVisible;
        }
        else
        {
            gatherSearchOk = false;
        }

        // 第 114 项：采集面板排序按钮挂在 GatherFilterRow 行尾（4 个状态 tab 之后），
        // 170×56 TouchTarget、默认「排序：默认」、非 ToggleMode / 无 ButtonGroup；真实 Pressed 四档循环
        // + 现场现算首 Id + 三档布局循环（面板高 388 不变、不越操作栏 / 视口、与 4 个 tab 不重叠）。
        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        _hud.SetGatherSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);

        Button gatherSortButton = _hud.GatherSortButtonNode;
        Rect2 gatherSortRect = gatherSortButton.GetGlobalRect();
        var gatherSortTabs = new List<Rect2>();
        bool gatherSortOk = true;

        gatherSortOk &= gatherPanel.Visible
            && gatherSortButton is TouchTarget gatherSortTarget
            && gatherSortButton.Visible
            && gatherSortButton.IsVisibleInTree()
            && gatherSortButton.Name == "GatherSortButton"
            && gatherSortButton.Text == "排序：默认"
            && gatherSortButton.GetParent() == gatherFilterRow
            && !gatherSortTarget.ToggleMode
            && gatherSortButton.ButtonGroup is null
            && gatherSortButton.Size.X >= 170f - 0.5f
            && gatherSortButton.Size.Y >= 56f - 0.5f
            && gatherSortRect.Size.X >= 170f - 0.5f
            && gatherSortRect.Size.Y >= 56f - 0.5f
            && InsideGatherRect(gatherSortRect)
            && gatherSortRect.Position.X >= -0.5f
            && gatherSortRect.Position.Y >= -0.5f
            && gatherSortRect.End.X <= viewport.X + 0.5f
            && gatherSortRect.End.Y <= viewport.Y + 0.5f
            && gatherFilterRow.GetChildCount() == 4 + 1
            && gatherFilterRow.GetChild(4) == gatherSortButton
            && _hud.GatherFilterTabs == 4
            && _hud.GatherFilter == string.Empty
            && _hud.GatherSort == string.Empty
            && _hud.GatherSortLabel == "排序：默认";
        for (int i = 0; i < 4; i++)
        {
            Button gatherSortTab = _hud.GatherFilterButton(i);
            bool gatherSortTabOk = gatherSortTab is not null
                && gatherFilterRow.GetChild(i) == gatherSortTab;
            if (gatherSortTab is not null)
            {
                Rect2 gatherSortTabRect = gatherSortTab.GetGlobalRect();
                gatherSortTabs.Add(gatherSortTabRect);
                gatherSortTabOk &= InsideGatherRect(gatherSortTabRect)
                    && !GatherOverlapBeyondHalf(gatherSortTabRect, gatherSortRect);
                for (int j = 0; j < gatherSortTabs.Count - 1; j++)
                {
                    gatherSortTabOk &= !GatherOverlapBeyondHalf(
                        gatherSortTabs[j],
                        gatherSortTabRect);
                }
            }

            gatherSortOk &= gatherSortTabOk;
        }

        int gatherSortTotal = sim.Content.GatheringNodes.Count;
        var gatherSortIds = new string[gatherSortTotal];
        var gatherSortNames = new string[gatherSortTotal];
        var gatherSortGolds = new long[gatherSortTotal];
        for (int h = 0; h < gatherSortTotal; h++)
        {
            GatheringNodeDef gatherSortDef = sim.Content.GatheringNodes[h];
            gatherSortIds[h] = gatherSortDef.Id;
            gatherSortNames[h] = gatherSortDef.Name ?? string.Empty;
            gatherSortGolds[h] = gatherSortDef.GatherGold;
        }

        int[] GatherSortOrder(Comparison<int> compare)
        {
            var order = new List<int>(gatherSortTotal);
            for (int i = 0; i < gatherSortTotal; i++)
            {
                order.Add(i);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] gatherSortNameOrder = GatherSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                gatherSortNames[a].ToLowerInvariant(),
                gatherSortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(gatherSortNames[a], gatherSortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] gatherSortGoldAscOrder = GatherSortOrder((a, b) =>
        {
            int primary = gatherSortGolds[a].CompareTo(gatherSortGolds[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] gatherSortGoldDescOrder = GatherSortOrder((a, b) =>
        {
            int primary = gatherSortGolds[b].CompareTo(gatherSortGolds[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        string[] gatherSortCycleKeys = { "name", "goldAsc", "goldDesc", string.Empty };
        string[] gatherSortCycleLabels = { "排序：名称", "排序：金币↑", "排序：金币↓", "排序：默认" };
        int[] gatherSortCycleFirsts =
        {
            gatherSortTotal > 0 ? gatherSortNameOrder[0] : -1,
            gatherSortTotal > 0 ? gatherSortGoldAscOrder[0] : -1,
            gatherSortTotal > 0 ? gatherSortGoldDescOrder[0] : -1,
            0,
        };
        for (int step = 0; step < gatherSortCycleKeys.Length; step++)
        {
            _hud.GatherSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            gatherSortOk &= _hud.GatherSort == gatherSortCycleKeys[step]
                && _hud.GatherSortLabel == gatherSortCycleLabels[step]
                && _hud.GatherSortButtonNode.Text == _hud.GatherSortLabel;
            if (gatherSortTotal > 0)
            {
                gatherSortOk &= _hud.GatherRowIdAt(0)
                    == gatherSortIds[gatherSortCycleFirsts[step]];
            }
        }

        _hud.SetGatherSort("goldAsc");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        gatherSortOk &= _hud.GatherSortLabel == "排序：金币↑";
        if (gatherSortTotal > 0)
        {
            gatherSortOk &= _hud.GatherRowIdAt(0)
                == gatherSortIds[gatherSortGoldAscOrder[0]];
        }

        _hud.SetGatherSort(string.Empty);

        bool tierGatherSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            _hud.SetGatherSort(string.Empty);
            _hud.RefreshGathering();
            tierGatherSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierGatherSortPanelRect = gatherPanel.GetGlobalRect();
            Rect2 tierGatherSortActionRect = actionBar.GetGlobalRect();
            Vector2 tierGatherSortViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierGatherSortRect = _hud.GatherSortButtonNode.GetGlobalRect();
            tierGatherSortTiersOk &= Mathf.Abs(tierGatherSortPanelRect.Size.Y - 388f) <= 1f
                && tierGatherSortPanelRect.End.Y <= tierGatherSortActionRect.Position.Y + 0.5f
                && tierGatherSortPanelRect.Position.X >= -0.5f
                && tierGatherSortPanelRect.End.X <= tierGatherSortViewport.X + 0.5f
                && tierGatherSortRect.Size.X >= 170f - 0.5f
                && tierGatherSortRect.Size.Y >= 56f - 0.5f
                && tierGatherSortRect.Position.X >= tierGatherSortPanelRect.Position.X - 0.5f
                && tierGatherSortRect.Position.Y >= tierGatherSortPanelRect.Position.Y - 0.5f
                && tierGatherSortRect.End.X <= tierGatherSortPanelRect.End.X + 0.5f
                && tierGatherSortRect.End.Y <= tierGatherSortPanelRect.End.Y + 0.5f
                && tierGatherSortRect.Position.X >= -0.5f
                && tierGatherSortRect.Position.Y >= -0.5f
                && tierGatherSortRect.End.X <= tierGatherSortViewport.X + 0.5f
                && tierGatherSortRect.End.Y <= tierGatherSortViewport.Y + 0.5f
                && gatherFilterRow.GetChildCount() == 4 + 1
                && gatherFilterRow.GetChild(4) == _hud.GatherSortButtonNode;
            for (int i = 0; i < 4; i++)
            {
                Button tierGatherSortTab = _hud.GatherFilterButton(i);
                tierGatherSortTiersOk &= gatherFilterRow.GetChild(i) == tierGatherSortTab;
                if (tierGatherSortTab is null)
                {
                    continue;
                }

                Rect2 tierGatherSortTabRect = tierGatherSortTab.GetGlobalRect();
                tierGatherSortTiersOk &= !GatherOverlapBeyondHalf(
                    tierGatherSortTabRect,
                    tierGatherSortRect);
                for (int j = 0; j < i; j++)
                {
                    Button tierGatherSortPrevTab = _hud.GatherFilterButton(j);
                    tierGatherSortTiersOk &= tierGatherSortPrevTab is not null
                        && !GatherOverlapBeyondHalf(
                            tierGatherSortPrevTab.GetGlobalRect(),
                            tierGatherSortTabRect);
                }
            }
        }

        tierGatherSortTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        gatherSortOk &= tierGatherSortTiersOk;

        _hud.SetGatherSort(string.Empty);
        _hud.RefreshGathering();

        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        _hud.CloseGathering();

        _hud.OpenVehicles();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control vehiclePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/VehiclePanel");
        Control vehicleRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/VehiclePanel/VehicleVBox/VehicleScroll/VehicleRows");
        Rect2 vehicleRect = vehiclePanel.GetGlobalRect();
        int vehicleRowsSeen = 0;
        int vehicleButtonsSeen = 0;
        bool vehicleRowsInside = vehiclePanel.Visible
            && vehicleRect.Size.Y > 0f
            && vehicleRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && vehicleRect.Position.X >= -0.5f
            && vehicleRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in vehicleRows.GetChildren())
        {
            vehicleRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button vehicleButton)
                {
                    continue;
                }

                rowButtons++;
                vehicleButtonsSeen++;
                Rect2 buttonRect = vehicleButton.GetGlobalRect();
                vehicleRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= vehicleRect.Position.X - 0.5f
                    && buttonRect.End.X <= vehicleRect.End.X + 0.5f
                    && buttonRect.Position.Y >= vehicleRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= vehicleRect.End.Y + 0.5f;
            }

            vehicleRowsInside &= rowButtons == 2;
        }

        bool vehiclePanelOk = vehicleRowsInside
            && vehicleButtonsSeen == _hud.VehicleRowCount * 2
            && vehicleRowsSeen == _hud.VehicleRowCount
            && _hud.VehicleRowCount == sim.Content.Vehicles.Count;
        _hud.CloseVehicles();
        if (!buildPanelOk || !landPanelOk || !craftPanelOk || !workerPanelOk
            || !workerSearchOk
            || !workerFilterOk
            || !workerSortOk
            || !gatherPanelOk || !gatherAllHeaderOk || !gatherFilterOk || !gatherSearchOk || !gatherSortOk || !vehiclePanelOk)
        {
            ok = false;
        }

        report.AppendLine(
            "build_fits=" + buildFits
            + " build_rect=" + buildRect.Position.X.ToString("0.0") + ","
            + buildRect.Position.Y.ToString("0.0") + " "
            + buildRect.Size.X.ToString("0.0") + "x" + buildRect.Size.Y.ToString("0.0")
            + " build_bottom=" + buildRect.End.Y.ToString("0.0")
            + " build_rows=" + buildRowsSeen + "/" + sim.Content.Buildings.Count
            + " build_row_buttons=" + buildRowButtonsInside
            + " build_categories=" + categoryButtonsSeen
            + " categories_inside=" + categoriesInside
            + " build_danger=" + dangerButtonsSeen
            + " danger_inside=" + dangerInside
            + " build_all_category=" + allCategoryOk
            + " build_road_category=" + roadCategoryOk
            + " build_decor_category=" + decorCategoryOk
            + " build_ok=" + buildPanelOk
            + " land_rows=" + landRowsSeen + "/" + sim.Content.LandParcels.Count
            + " land_buttons_inside=" + landRowsInside
            + " land_ok=" + landPanelOk
            + " craft_factory_rows=" + factoryRowsSeen + "/" + sim.Content.FactoryRecipes.Count
            + " craft_combine_rows=" + combineRowsSeen + "/" + sim.Content.CombinationRecipes.Count
            + " craft_buttons_inside=" + craftRowsInside
            + " craft_ok=" + craftPanelOk
            + " worker_fits=" + workerPanelFits
            + " worker_rect=" + workerRect.Position.X.ToString("0.0") + ","
            + workerRect.Position.Y.ToString("0.0") + " "
            + workerRect.Size.X.ToString("0.0") + "x" + workerRect.Size.Y.ToString("0.0")
            + " worker_bottom=" + workerRect.End.Y.ToString("0.0")
            + " worker_hire_rows=" + workerHireRowsSeen + "/" + sim.Content.Workers.Count
            + " worker_rows=" + workerRowsSeen + "/" + sim.Rules.Workers.WorkerCount()
            + " worker_buttons_inside=" + workerButtonsInside
            + " worker_ok=" + workerPanelOk
            + " worker_search=" + workerSearchOk
            + " worker_filter=" + workerFilterOk
            + " worker_sort=" + workerSortOk
            + " gather_all_header=" + gatherAllHeaderOk
            + "[" + gatherAllDetail + "]"
            + " gather_filter=" + gatherFilterOk
            + " gather_search=" + gatherSearchOk
            + " gather_sort=" + gatherSortOk);
        return ok;
    }

    /// <summary>
    /// 采集面板标题行「全部采集」：可见、文案、触控热区（视觉宽 ≥88 + TouchTarget 命中高 ≥88）、
    /// 矩形在面板内且在 GatherScroll 之上、与标题/金币/关闭两两不重叠、出现在标题行按钮列表，
    /// 默认可采时按钮可点。
    /// </summary>
    private bool GatherAllHeaderOk(out string detail)
    {
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control header = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow");
        Button gatherAll = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherAllButton");
        Control title = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherTitle");
        Control gold = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherGoldLabel");
        Button close = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherCloseButton");
        Control scroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 allRect = gatherAll.GetGlobalRect();
        Rect2 titleRect = title.GetGlobalRect();
        Rect2 goldRect = gold.GetGlobalRect();
        Rect2 closeRect = close.GetGlobalRect();

        bool visible = panel.Visible
            && gatherAll.IsVisibleInTree()
            && allRect.Size.X > 0f
            && allRect.Size.Y > 0f
            && gatherAll.Text == "全部采集";
        bool hitOk = gatherAll is TouchTarget
            && allRect.Size.X >= 88f
            && Mathf.Max(allRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
            && ((TouchTarget)gatherAll)._HasPoint(
                new Vector2(allRect.Size.X * 0.5f, allRect.Size.Y * 0.5f - 43f));
        bool insideOk = RectInside(allRect, panelRect, 0.5f)
            && allRect.End.Y <= scrollRect.Position.Y + 0.5f;
        bool apartOk = !allRect.Intersects(titleRect)
            && !allRect.Intersects(goldRect)
            && !allRect.Intersects(closeRect)
            && !titleRect.Intersects(goldRect)
            && !titleRect.Intersects(closeRect)
            && !goldRect.Intersects(closeRect);
        List<Control> headerButtons = VisibleButtons(header);
        bool listOk = headerButtons.Contains(gatherAll)
            && headerButtons.Count == 2
            && ButtonsInsideRect(headerButtons, panelRect)
            && ButtonsDoNotOverlap(headerButtons);
        bool enabledOk = _hud.GatherReadyCount > 0 && _hud.GatherAllEnabled;
        detail = "all_rect=" + allRect.Position.X.ToString("0.0") + ","
            + allRect.Position.Y.ToString("0.0") + " "
            + allRect.Size.X.ToString("0.0") + "x" + allRect.Size.Y.ToString("0.0")
            + " hit=" + hitOk
            + " inside=" + insideOk
            + " apart=" + apartOk
            + " list=" + listOk
            + " ready=" + _hud.GatherReadyCount
            + " enabled=" + _hud.GatherAllEnabled;
        return visible && hitOk && insideOk && apartOk && listOk && enabledOk;
    }
}
