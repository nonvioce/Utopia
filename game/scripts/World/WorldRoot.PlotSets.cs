using System.Collections.Generic;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.World;

/// <summary>
/// 地块状态集合（只读）：只按契约组件字段分类，不判规则、不改状态。
/// 「缺水」沿用 PlotView 的浇水窗口口径：有作物、未成熟且 WateredUntilTick &lt;= Tick。
/// </summary>
public partial class WorldRoot
{
    /// <summary>当前世界里缺水未成熟的地块 id，按实体 id 升序。</summary>
    public List<int> WaterNeededPlotIds()
    {
        var plots = new List<int>();
        if (_sim is null)
        {
            return plots;
        }

        foreach (int plotId in _cellToPlot.Values)
        {
            if (IsWaterNeeded(new EntityId(plotId)))
            {
                plots.Add(plotId);
            }
        }

        plots.Sort();
        return plots;
    }

    /// <summary>顶栏「浇N」计数；与 <see cref="WaterNeededPlotIds"/> 共用同一口径。</summary>
    public int WaterNeededPlotCount()
    {
        if (_sim is null)
        {
            return 0;
        }

        int count = 0;
        foreach (int plotId in _cellToPlot.Values)
        {
            if (IsWaterNeeded(new EntityId(plotId)))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 与选中地块同状态的地块集合（升序，含选中地块本身）。
    /// 选中地块不符合该操作状态时返回空集合；未知 action 也返回空。
    /// </summary>
    public List<int> SameStatePlotIds(string action, int originPlot)
    {
        var plots = new List<int>();
        if (_sim is null || originPlot == 0)
        {
            return plots;
        }

        if (!_cellToPlot.ContainsValue(originPlot))
        {
            return plots;
        }

        var origin = new EntityId(originPlot);
        if (!MatchesActionState(action, origin))
        {
            return plots;
        }

        foreach (int plotId in _cellToPlot.Values)
        {
            if (MatchesActionState(action, new EntityId(plotId)))
            {
                plots.Add(plotId);
            }
        }

        plots.Sort();
        return plots;
    }

    private bool MatchesActionState(string action, EntityId plot)
    {
        switch (action)
        {
            case "plant":
                return _view.TryGet(plot, out Soil plantSoil)
                    && !plantSoil.Fallowed
                    && !_view.Has<Crop>(plot);

            case "water":
                return IsWaterNeeded(plot);

            case "harvest":
                return _view.TryGet(plot, out Crop crop) && crop.Mature;

            default:
                return false;
        }
    }

    private bool IsWaterNeeded(EntityId plot)
    {
        if (_sim is null
            || !_view.TryGet(plot, out Soil _)
            || !_view.TryGet(plot, out Crop crop)
            || crop.Mature)
        {
            return false;
        }

        return crop.WateredUntilTick <= _sim.Tick;
    }
}
