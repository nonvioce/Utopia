using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 57 批：紧凑徽标文案的自然宽硬门槛。
    /// 以「收999 / 喂999」为基线，遍历 0 / 9 / 99 / 100 / 999 / 1000 / 99999 / int.MaxValue，
    /// 断言任意非负计数下的显示文本都不会比 999 态更宽；完整数字仍在 Tooltip（smoke 断言）。
    /// </summary>
    private bool CheckBadgeTextCompaction(StringBuilder report)
    {
        Button harvestBadge = _hud.GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/HarvestBadge");
        Button feedBadge = _hud.GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/FeedBadge");
        Button waterBadge = _hud.GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/WaterBadge");
        Font? font = harvestBadge.GetThemeFont("font");
        int fontSize = harvestBadge.GetThemeFontSize("font_size");
        if (font is null)
        {
            report.AppendLine("badge_text[compact] font=<null> ok=False");
            return false;
        }

        int[] counts = { 0, 9, 99, 100, 999, 1000, 99999, int.MaxValue };
        float harvestBaseline = TextWidth(font, TopBarText.HarvestBadge(999), fontSize);
        float feedBaseline = TextWidth(font, TopBarText.FeedBadge(999), fontSize);
        float waterBaseline = TextWidth(font, TopBarText.WaterBadge(999), fontSize);
        bool harvestOk = true;
        bool feedOk = true;
        bool waterOk = true;
        var harvestParts = new List<string>();
        var feedParts = new List<string>();
        var waterParts = new List<string>();
        foreach (int count in counts)
        {
            string harvestText = TopBarText.HarvestBadge(count);
            string feedText = TopBarText.FeedBadge(count);
            string waterText = TopBarText.WaterBadge(count);
            float harvestWidth = TextWidth(font, harvestText, fontSize);
            float feedWidth = TextWidth(font, feedText, fontSize);
            float waterWidth = TextWidth(font, waterText, fontSize);
            harvestOk &= harvestWidth <= harvestBaseline + 0.5f;
            feedOk &= feedWidth <= feedBaseline + 0.5f;
            waterOk &= waterWidth <= waterBaseline + 0.5f;
            harvestParts.Add(count + ":" + harvestText + "=" + harvestWidth.ToString("0.0"));
            feedParts.Add(count + ":" + feedText + "=" + feedWidth.ToString("0.0"));
            waterParts.Add(count + ":" + waterText + "=" + waterWidth.ToString("0.0"));
        }

        bool ok = harvestOk && feedOk && waterOk;
        report.AppendLine(
            "badge_text[compact] font_size=" + fontSize
            + " harvest_baseline=[收999]=" + harvestBaseline.ToString("0.0")
            + " harvest=[" + string.Join(", ", harvestParts) + "]"
            + " feed_baseline=[喂999]=" + feedBaseline.ToString("0.0")
            + " feed=[" + string.Join(", ", feedParts) + "]"
            + " water_baseline=[浇999]=" + waterBaseline.ToString("0.0")
            + " water=[" + string.Join(", ", waterParts) + "]"
            + " max_ok=" + ok);
        return ok;
    }

    private static float TextWidth(Font font, string text, int fontSize) =>
        font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X;

    /// <summary>
    /// 第 56 批：顶栏 StatsRow 宽度/文字收口门禁。
    /// 4 个 StatChip + 2 个徽标必须同排落在 StatsRow 与安全区内、互不重叠、
    /// 不压 TopRow/OrderBar；每个数值标签与徽标文案按主题字号量出的自然宽度
    /// 不得超过控件可用宽，且全部子项最小宽之和不得超过顶栏可用内容宽——
    /// 这样「双徽标 1052 > 960」的挤压会直接判失败，而不是只测 rect 不重叠。
    /// </summary>
    private static bool CheckStatsRowLayout(
        Control topBar,
        Control statsRow,
        Control topRow,
        Control orderBar,
        Rect2 safeRect,
        StringBuilder report,
        string tag)
    {
        bool nodesOk = true;
        var items = new List<(string Name, Control Control)>();
        var labels = new List<(string Name, Label Label)>();

        string[] chipNames = { "GoldChip", "DateChip", "WeatherChip", "SeasonChip" };
        string[] labelPaths = { "Row/Value", "Row/Value", "Row/WeatherLabel", "Row/Value" };
        for (int i = 0; i < chipNames.Length; i++)
        {
            Control? chip = statsRow.GetNodeOrNull<Control>(chipNames[i]);
            Label? label = chip?.GetNodeOrNull<Label>(labelPaths[i]);
            if (chip is null || label is null)
            {
                nodesOk = false;
                continue;
            }

            items.Add((chipNames[i], chip));
            labels.Add((chipNames[i], label));
        }

        Button? harvestBadge = statsRow.GetNodeOrNull<Button>("HarvestBadge");
        Button? feedBadge = statsRow.GetNodeOrNull<Button>("FeedBadge");
        Button? waterBadge = statsRow.GetNodeOrNull<Button>("WaterBadge");
        if (harvestBadge is null || feedBadge is null || waterBadge is null)
        {
            nodesOk = false;
        }
        else
        {
            items.Add(("HarvestBadge", harvestBadge));
            items.Add(("FeedBadge", feedBadge));
            items.Add(("WaterBadge", waterBadge));
        }

        Rect2 statsRect = statsRow.GetGlobalRect();
        Rect2 topBarRect = topBar.GetGlobalRect();
        Rect2 topRowRect = topRow.GetGlobalRect();
        bool topBarInside = RectInside(topBarRect, safeRect, 0.5f);
        bool statsInside = RectInside(statsRect, safeRect, 0.5f)
            && RectInside(statsRect, topBarRect, 0.5f);

        bool itemsInside = nodesOk && items.Count == 7;
        bool itemsApart = nodesOk && items.Count == 7;
        bool topRowClear = true;
        bool orderClear = true;
        bool orderVisible = orderBar.IsVisibleInTree();
        Rect2 orderRect = orderBar.GetGlobalRect();
        for (int i = 0; i < items.Count; i++)
        {
            Control item = items[i].Control;
            Rect2 rect = item.GetGlobalRect();
            itemsInside &= item.IsVisibleInTree()
                && rect.Size.X > 0f
                && rect.Size.Y > 0f
                && RectInside(rect, statsRect, 0.5f)
                && RectInside(rect, safeRect, 0.5f);
            topRowClear &= !rect.Intersects(topRowRect);
            if (orderVisible)
            {
                orderClear &= !rect.Intersects(orderRect);
            }

            for (int j = 0; j < i; j++)
            {
                itemsApart &= !rect.Intersects(items[j].Control.GetGlobalRect());
            }
        }

        // 不裁切断言：按控件实际主题字体/字号量自然文本宽，不超过控件可用内容宽。
        bool textOk = nodesOk;
        var textParts = new List<string>();
        foreach ((string name, Label label) in labels)
        {
            Font? font = label.GetThemeFont("font");
            int fontSize = label.GetThemeFontSize("font_size");
            if (font is null)
            {
                textOk = false;
                textParts.Add(name + "=<no-font>");
                continue;
            }

            float need = font.GetStringSize(
                label.Text,
                HorizontalAlignment.Left,
                -1,
                fontSize).X;
            float have = label.Size.X;
            bool fit = need <= have + 0.5f
                && have + 0.5f >= label.GetCombinedMinimumSize().X;
            textOk &= fit;
            textParts.Add(label.Text + "=" + need.ToString("0.0") + "/" + have.ToString("0.0"));
        }

        if (harvestBadge is not null && feedBadge is not null && waterBadge is not null)
        {
            foreach ((string name, Button badge) in new[]
            {
                ("HarvestBadge", harvestBadge),
                ("FeedBadge", feedBadge),
                ("WaterBadge", waterBadge),
            })
            {
                Font? font = badge.GetThemeFont("font");
                int fontSize = badge.GetThemeFontSize("font_size");
                StyleBox? style = badge.GetThemeStylebox("normal");
                float margins = style is null
                    ? 0f
                    : style.ContentMarginLeft + style.ContentMarginRight;
                float need = font?.GetStringSize(
                    badge.Text,
                    HorizontalAlignment.Left,
                    -1,
                    fontSize).X ?? float.PositiveInfinity;
                float have = badge.Size.X - margins;
                bool fit = need <= have + 0.5f
                    && !badge.ClipText
                    && badge.Size.X + 0.5f >= badge.GetCombinedMinimumSize().X;
                textOk &= fit;
                textParts.Add(badge.Text + "=" + need.ToString("0.0") + "/" + have.ToString("0.0"));
            }
        }

        // 等价总量断言：1080 档 HFlow 极限三徽标可换行；单项最小宽不得超过可用宽，
        // 全部子项最小宽 + 间距仍记录在报告，方便与第 56/57 批基线对照。
        float separation = statsRow switch
        {
            HFlowContainer flowBox => flowBox.GetThemeConstant("h_separation"),
            BoxContainer box => box.GetThemeConstant("separation"),
            _ => 0f,
        };
        float sumMin = 0f;
        float maxChildMin = 0f;
        int childCount = 0;
        foreach (Node child in statsRow.GetChildren())
        {
            if (child is Control control && control.Visible)
            {
                float childMin = control.GetCombinedMinimumSize().X;
                sumMin += childMin;
                maxChildMin = Mathf.Max(maxChildMin, childMin);
                childCount++;
            }
        }

        if (childCount > 1)
        {
            sumMin += separation * (childCount - 1);
        }

        StyleBox? topStyle = topBar.GetThemeStylebox("panel");
        float topMargins = topStyle is null
            ? 0f
            : topStyle.ContentMarginLeft + topStyle.ContentMarginRight;
        float available = safeRect.Size.X - topMargins;
        bool flow = statsRow is HFlowContainer;
        bool sumFits = flow
            ? maxChildMin <= available + 0.5f && statsRow.Size.X <= available + 0.5f
            : sumMin <= available + 0.5f && statsRow.Size.X <= available + 0.5f;

        float badgeHeight = harvestBadge?.Size.Y ?? 0f;
        float feedHeight = feedBadge?.Size.Y ?? 0f;
        float waterHeight = waterBadge?.Size.Y ?? 0f;
        bool touchHeightOk = badgeHeight >= 88f - 0.5f
            && feedHeight >= 88f - 0.5f
            && waterHeight >= 88f - 0.5f;

        bool ok = nodesOk && topBarInside && statsInside && itemsInside && itemsApart
            && topRowClear && orderClear && textOk && sumFits && touchHeightOk;
        report.AppendLine(
            "statsrow[" + tag + "]"
            + " available=" + available.ToString("0.0")
            + " sum_min=" + sumMin.ToString("0.0")
            + " max_child=" + maxChildMin.ToString("0.0")
            + " children=" + childCount
            + " stats_w=" + statsRect.Size.X.ToString("0.0")
            + " stats_h=" + statsRect.Size.Y.ToString("0.0")
            + " flow=" + flow
            + " topbar_inside=" + topBarInside
            + " stats_inside=" + statsInside
            + " items_inside=" + itemsInside
            + " apart=" + itemsApart
            + " top_row_clear=" + topRowClear
            + " order_clear=" + orderClear
            + " text_ok=" + textOk
            + " sum_ok=" + sumFits
            + " badge_h=" + badgeHeight.ToString("0.0") + "/" + feedHeight.ToString("0.0")
            + "/" + waterHeight.ToString("0.0")
            + " touch_ok=" + touchHeightOk
            + " texts=[" + string.Join(", ", textParts) + "]"
            + " ok=" + ok);
        return ok;
    }
}
