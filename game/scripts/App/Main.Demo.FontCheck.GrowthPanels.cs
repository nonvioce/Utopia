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

    private async Task<bool> CheckGrowthPanelsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        // 成长面板：执照 + 研究树都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，研究区有真实前置链。
        _hud.OpenGrowth();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control growthPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GrowthPanel");
        Control growthLicenseList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        Control growthResearchList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
        Rect2 growthRect = growthPanel.GetGlobalRect();
        int growthButtonsSeen = 0;
        bool growthDetailButtonsOk = true;
        bool growthRowsInside = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f;
        foreach (Control growthList in new[] { growthLicenseList, growthResearchList })
        {
            foreach (Node rowNode in growthList.GetChildren())
            {
                int rowButtons = 0;
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button growthButton)
                    {
                        continue;
                    }

                    rowButtons++;
                    growthButtonsSeen++;
                    Rect2 buttonRect = growthButton.GetGlobalRect();
                    // 纵向超出面板的是滚动区里的后续行，只校验横向；
                    // 按钮不能跑到面板上沿之外。
                    growthRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= growthRect.Position.X - 0.5f
                        && buttonRect.End.X <= growthRect.End.X + 0.5f
                        && buttonRect.Position.Y >= growthRect.Position.Y - 0.5f;
                    if (rowButtons == 1)
                    {
                        growthDetailButtonsOk &= growthButton.Text == "详情"
                            && growthButton is TouchTarget
                            && buttonRect.Size.X >= 96f - 0.5f;
                    }
                }

                growthDetailButtonsOk &= rowButtons == 2;
            }
        }

        bool growthPanelOk = growthRowsInside
            && _hud.LicenseRowCount == sim.Content.Licenses.Count
            && _hud.ResearchRowCount == sim.Content.Research.Count
            && growthButtonsSeen == (_hud.LicenseRowCount + _hud.ResearchRowCount) * 2
            && growthDetailButtonsOk
            && _hud.LicenseRowText("strawberry_license").Contains("草莓", StringComparison.Ordinal)
            && _hud.ResearchRowText("carrot_breed").Contains("前置", StringComparison.Ordinal);

        // 状态筛选行：三按钮「全部 / 可买 / 已完成」在 HeaderRow 与 GrowthScroll 之间，
        // 面板高 444（380+64）；默认「全部」，切档后可见行数与现场解锁/Validate 一致。
        Control growthHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/HeaderRow");
        Control growthFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthFilterRow");
        Control growthScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll");
        Rect2 headerRect = growthHeader.GetGlobalRect();
        Rect2 filterRowRect = growthFilterRow.GetGlobalRect();
        Rect2 scrollRect = growthScroll.GetGlobalRect();
        string[] growthFilterLabels = { "全部", "可买", "已完成" };
        float[] growthFilterWidths = { 88f, 120f, 144f };
        var growthFilterRects = new List<Rect2>();
        bool growthFilterOk = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && Mathf.Abs(growthRect.Size.Y - 444f) <= 1f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f
            && growthHeader.Visible
            && growthFilterRow.Visible
            && growthScroll.Visible
            && filterRowRect.Size.X > 0f
            && filterRowRect.Size.Y > 0f
            && filterRowRect.Position.Y >= headerRect.End.Y - 0.5f
            && filterRowRect.Position.Y >= growthRect.Position.Y - 0.5f
            && filterRowRect.End.Y <= scrollRect.Position.Y + 0.5f
            && filterRowRect.Position.X >= growthRect.Position.X - 0.5f
            && filterRowRect.End.X <= growthRect.End.X + 0.5f
            && _hud.GrowthFilterTabs == 3
            && _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == _hud.LicenseRowCount + _hud.ResearchRowCount;
        for (int i = 0; i < 3; i++)
        {
            Button filterButton = _hud.GrowthFilterButton(i);
            Rect2 filterRect = filterButton.GetGlobalRect();
            growthFilterOk &= filterButton is TouchTarget
                && filterButton.Visible
                && filterButton.IsVisibleInTree()
                && filterButton.Text == growthFilterLabels[i]
                && filterButton.GetParent() == growthFilterRow
                && filterRect.Size.X >= growthFilterWidths[i] - 0.5f
                && filterRect.Size.Y >= 56f - 0.5f
                && filterRect.Position.X >= growthRect.Position.X - 0.5f
                && filterRect.Position.Y >= growthRect.Position.Y - 0.5f
                && filterRect.End.X <= growthRect.End.X + 0.5f
                && filterRect.End.Y <= growthRect.End.Y + 0.5f;
            for (int j = 0; j < growthFilterRects.Count; j++)
            {
                growthFilterOk &= !growthFilterRects[j].Intersects(filterRect);
            }

            growthFilterRects.Add(filterRect);
        }

        int growthDoneExpected = 0;
        for (int h = 0; h < sim.Content.Licenses.Count; h++)
        {
            string id = sim.Content.Licenses[h].Id;
            sim.Content.Licenses.TryGet(id, out _, out int handle);
            if (sim.Rules.Unlocks.IsLicenseUnlocked(handle))
            {
                growthDoneExpected++;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count; h++)
        {
            string id = sim.Content.Research[h].Id;
            sim.Content.Research.TryGet(id, out _, out int handle);
            if (sim.Rules.Unlocks.IsResearchUnlocked(handle))
            {
                growthDoneExpected++;
            }
        }

        int growthBuyExpected = 0;
        for (int h = 0; h < sim.Content.Licenses.Count; h++)
        {
            string id = sim.Content.Licenses[h].Id;
            sim.Content.Licenses.TryGet(id, out _, out int handle);
            if (!sim.Rules.Unlocks.IsLicenseUnlocked(handle)
                && _simHost.ValidateBuyLicense(id).IsSuccess)
            {
                growthBuyExpected++;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count; h++)
        {
            string id = sim.Content.Research[h].Id;
            sim.Content.Research.TryGet(id, out _, out int handle);
            if (!sim.Rules.Unlocks.IsResearchUnlocked(handle)
                && _simHost.ValidateBuyResearch(id).IsSuccess)
            {
                growthBuyExpected++;
            }
        }

        int growthTotalRows = _hud.LicenseRowCount + _hud.ResearchRowCount;
        int growthLicenseRows = _hud.LicenseRowCount;
        int growthResearchRows = _hud.ResearchRowCount;
        _hud.SetGrowthFilter("done");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool growthDoneEmpty = growthTotalRows > 0 && growthDoneExpected == 0;
        growthFilterOk &= _hud.GrowthFilter == "done"
            && _hud.GrowthFilterPressedAt(2)
            && !_hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && _hud.LicenseRowCount == growthLicenseRows
            && _hud.ResearchRowCount == growthResearchRows
            && _hud.GrowthVisibleRowCount == growthDoneExpected
            && (growthDoneEmpty ? _hud.GrowthFilterEmptyVisible : !_hud.GrowthFilterEmptyVisible);
        _hud.SetGrowthFilter("buy");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool growthBuyEmpty = growthTotalRows > 0 && growthBuyExpected == 0;
        growthFilterOk &= _hud.GrowthFilter == "buy"
            && _hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.LicenseRowCount == growthLicenseRows
            && _hud.ResearchRowCount == growthResearchRows
            && _hud.GrowthVisibleRowCount == growthBuyExpected
            && (growthBuyEmpty ? _hud.GrowthFilterEmptyVisible : !_hud.GrowthFilterEmptyVisible);
        _hud.SetGrowthFilter(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthFilterOk &= _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == growthTotalRows
            && !_hud.GrowthFilterEmptyVisible;
        _hud.CloseGrowth();

        // 城镇面板：场所 + 投资都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，场所条件与投资分红有真实文案。
        _hud.OpenTown();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control townPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TownPanel");
        Control townPlaceList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/PlaceList");
        Control townInvestmentList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/InvestmentList");
        Rect2 townRect = townPanel.GetGlobalRect();
        int townButtonsSeen = 0;
        bool townRowsInside = townPanel.Visible
            && townRect.Size.Y > 0f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f;
        foreach (Control townList in new[] { townPlaceList, townInvestmentList })
        {
            foreach (Node rowNode in townList.GetChildren())
            {
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button townButton)
                    {
                        continue;
                    }

                    townButtonsSeen++;
                    Rect2 buttonRect = townButton.GetGlobalRect();
                    townRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= townRect.Position.X - 0.5f
                        && buttonRect.End.X <= townRect.End.X + 0.5f
                        && buttonRect.Position.Y >= townRect.Position.Y - 0.5f;
                }
            }
        }

        bool townPanelOk = townRowsInside
            && _hud.PlaceRowCount == sim.Content.Places.Count
            && _hud.InvestmentRowCount == sim.Content.Investments.Count
            && townButtonsSeen == (_hud.PlaceRowCount + _hud.InvestmentRowCount) * 2
            && _hud.PlaceRowText("farmers_market").Contains(
                "建成任意 3 栋建筑",
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "月分红",
                StringComparison.Ordinal);
        _hud.CloseTown();

        // 观光面板：行数必须等于内容表，行内按钮横向与纵向都不出面板，
        // 评分、发现条件与状态文案有真实内容。
        _hud.OpenTours();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control tourPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TourPanel");
        Control tourList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourScroll/TourRows/TourList");
        Rect2 tourRect = tourPanel.GetGlobalRect();
        int tourButtonsSeen = 0;
        bool tourRowsInside = tourPanel.Visible
            && tourRect.Size.Y > 0f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in tourList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button tourButton)
                {
                    continue;
                }

                tourButtonsSeen++;
                Rect2 buttonRect = tourButton.GetGlobalRect();
                tourRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= tourRect.Position.X - 0.5f
                    && buttonRect.End.X <= tourRect.End.X + 0.5f
                    && buttonRect.Position.Y >= tourRect.Position.Y - 0.5f;
            }
        }

        bool tourPanelOk = tourRowsInside
            && _hud.TourRowCount == sim.Content.Tours.Count
            && tourButtonsSeen == _hud.TourRowCount * 2
            && _hud.TourRowText("farm_walk").Contains("建筑 3 栋", StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("仓库有 草莓", StringComparison.Ordinal);
        _hud.CloseTours();

        // 评鉴面板：3 行赛事、每行 3 个按钮，行/按钮都不出面板；
        // 文案里同时有参赛作物与数量、报名费与头名奖金。
        _hud.OpenContests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control contestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/ContestPanel");
        Control contestList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestScroll/ContestRows/ContestList");
        Rect2 contestRect = contestPanel.GetGlobalRect();
        int contestButtonsSeen = 0;
        bool contestRowsInside = contestPanel.Visible
            && contestRect.Size.Y > 0f
            && contestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && contestRect.Position.X >= -0.5f
            && contestRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in contestList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not HBoxContainer actions)
                {
                    continue;
                }

                foreach (Node actionNode in actions.GetChildren())
                {
                    if (actionNode is not Button contestButton)
                    {
                        continue;
                    }

                    contestButtonsSeen++;
                    Rect2 buttonRect = contestButton.GetGlobalRect();
                    contestRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= contestRect.Position.X - 0.5f
                        && buttonRect.End.X <= contestRect.End.X + 0.5f
                        && buttonRect.Position.Y >= contestRect.Position.Y - 0.5f
                        && buttonRect.End.Y <= contestRect.End.Y + 0.5f;
                }
            }
        }

        bool contestPanelOk = contestRowsInside
            && _hud.ContestRowCount == sim.Content.Contests.Count
            && _hud.ContestRowCount == 3
            && contestButtonsSeen == _hud.ContestRowCount * 3
            && _hud.ContestRowText("egg_show").Contains("鸡蛋×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("头名 220 金", StringComparison.Ordinal)
            && _hud.ContestRowText("berry_show").Contains("草莓×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("开放", StringComparison.Ordinal);
        _hud.CloseContests();
        if (!growthPanelOk || !growthFilterOk || !townPanelOk || !tourPanelOk || !contestPanelOk)
        {
            ok = false;
        }

        report.AppendLine(
            "growth_fits=" + growthRowsInside
            + " growth_rect=" + growthRect.Position.X.ToString("0.0") + ","
            + growthRect.Position.Y.ToString("0.0") + " "
            + growthRect.Size.X.ToString("0.0") + "x" + growthRect.Size.Y.ToString("0.0")
            + " growth_bottom=" + growthRect.End.Y.ToString("0.0")
            + " growth_buttons=" + growthButtonsSeen
            + " growth_ok=" + growthPanelOk
            + " growth_filter=" + growthFilterOk
            + " town_fits=" + townRowsInside
            + " town_buttons=" + townButtonsSeen
            + " town_ok=" + townPanelOk
            + " tour_fits=" + tourRowsInside
            + " tour_rect=" + tourRect.Position.X.ToString("0.0") + ","
            + tourRect.Position.Y.ToString("0.0") + " "
            + tourRect.Size.X.ToString("0.0") + "x" + tourRect.Size.Y.ToString("0.0")
            + " tour_bottom=" + tourRect.End.Y.ToString("0.0")
            + " tour_buttons=" + tourButtonsSeen
            + " tour_ok=" + tourPanelOk
            + " contest_fits=" + contestRowsInside
            + " contest_rect=" + contestRect.Position.X.ToString("0.0") + ","
            + contestRect.Position.Y.ToString("0.0") + " "
            + contestRect.Size.X.ToString("0.0") + "x" + contestRect.Size.Y.ToString("0.0")
            + " contest_bottom=" + contestRect.End.Y.ToString("0.0")
            + " contest_rows=" + _hud.ContestRowCount
            + " contest_buttons=" + contestButtonsSeen
            + " contest_ok=" + contestPanelOk);
        return ok;
    }
}
