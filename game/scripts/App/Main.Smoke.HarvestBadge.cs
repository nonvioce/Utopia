using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 46 批 smoke：种下若干作物 → 推进成熟 → 徽标计数对账 → 一键收获 →
    /// 计数归零、库存增加、金币不变；无成熟作物时徽标隐藏且重复点按不重复结算。
    /// </summary>
    private bool RunHarvestBadgeSmoke(out string detail)
    {
        // 前面读档/槽位会替换 SimHost 的实例；用当前绑定实例，别对旧 sim 断言。
        ISimulation live = _simHost.Simulation;
        int planted = PlantForHarvestBadge(live);
        _simHost.StepTicks(720);
        _hud.RefreshHarvestBadge();

        int expected = _world.MaturePlotCount();
        int markers = _world.MatureMarkerCount;
        int badgeCount = _hud.HarvestBadgeCount;
        string badgeText = _hud.HarvestBadgeText;
        string badgeTooltip = _hud.HarvestBadgeTooltip;
        bool tooltipOk = badgeTooltip == "待收获 " + badgeCount + " 块地"
            && badgeTooltip.Contains(badgeCount + " 块地", StringComparison.Ordinal);
        bool countOk = planted >= 2
            && expected >= planted
            && markers == expected
            && _hud.HarvestBadgeVisible
            && badgeCount == expected
            && _hud.HarvestBadgeInteractable
            && badgeText == "收" + badgeCount
            && tooltipOk;

        int stockBefore = TotalStock(live);
        long goldBefore = GoldOf(live);
        bool badgeVisibleBefore = _hud.HarvestBadgeVisible;
        _hud.PressHarvestBadge();
        int stockAfter = TotalStock(live);
        long goldAfter = GoldOf(live);
        int gained = stockAfter - stockBefore;
        int matureAfterPress = _world.MaturePlotCount();
        int badgeAfterPress = _hud.HarvestBadgeCount;
        string noticeAfterPress = _hud.CurrentNotice;
        int noticeQueueAfterPress = _hud.NoticeQueueLength;
        string summary = "收获 " + badgeCount + " 块 · +" + gained + " 作物";
        bool harvestOk = _world.MaturePlotCount() == 0
            && _world.MatureMarkerCount == 0
            && _hud.HarvestBadgeCount == 0
            && !_hud.HarvestBadgeVisible
            && !_hud.HarvestBadgeInteractable
            && gained > 0
            && goldAfter == goldBefore
            && _hud.HasNotice(summary);

        // 没有成熟地块时徽标必须不可点：重复点按不能二次结算。
        int stockRepeat = TotalStock(live);
        _hud.PressHarvestBadge();
        _hud.PressHarvestBadge();
        bool repeatOk = TotalStock(live) == stockRepeat
            && GoldOf(live) == goldAfter
            && _world.MaturePlotCount() == 0;

        bool ok = countOk && harvestOk && repeatOk;
        detail = "harvestBadge: planted=" + planted
            + " expected=" + expected
            + " markers=" + markers
            + " badge=" + badgeCount
            + " text=[" + badgeText + "] tooltip=[" + badgeTooltip + "]"
            + " tooltipOk=" + tooltipOk
            + " visibleBefore=" + badgeVisibleBefore
            + " visibleAfter=" + _hud.HarvestBadgeVisible
            + " countOk=" + countOk
            + " stock=" + stockBefore + "->" + stockAfter + " gained=" + gained
            + " gold=" + goldBefore + "->" + goldAfter
            + " matureAfter=" + matureAfterPress
            + " badgeAfter=" + badgeAfterPress
            + " notice=[" + noticeAfterPress + "] queue=" + noticeQueueAfterPress
            + " summaryOk=" + _hud.HasNotice(summary)
            + " harvestOk=" + harvestOk
            + " repeatOk=" + repeatOk
            + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>找空地块按内容表顺序试种；只走契约 Validate/Execute，不自己判季节或费用。</summary>
    private static int PlantForHarvestBadge(ISimulation sim)
    {
        var emptyPlots = new List<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (!sim.World.Has<Crop>(entity))
            {
                emptyPlots.Add(entity.Value);
            }
        }

        int planted = 0;
        for (int p = 0; p < emptyPlots.Count && planted < 3; p++)
        {
            for (int i = 0; i < sim.Content.Crops.Count; i++)
            {
                CropDef definition = sim.Content.Crops[i];
                if (!definition.Plantable)
                {
                    continue;
                }

                var plant = new PlantCrop(new EntityId(emptyPlots[p]), definition.Id);
                if (!sim.Validate(plant).IsSuccess)
                {
                    continue;
                }

                if (sim.Execute(plant).IsSuccess)
                {
                    planted++;
                }

                break;
            }
        }

        return planted;
    }
}
