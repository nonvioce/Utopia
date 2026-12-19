using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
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
    /// <summary>与面板同一套规则：Text 为空退回 Name，再把 {0} 替换成 Value。</summary>
    private static string ResolveLogText(EventLogDef definition, long value)
    {
        string text = string.IsNullOrEmpty(definition.Text) ? definition.Name : definition.Text;
        return (text ?? string.Empty).Replace("{0}", value.ToString());
    }

    /// <summary>找第一个 Validate 通过的可卖作物；只读内容表，不做价格判断。</summary>
    private static string FindSellableCrop(ISimulation simulation)
    {
        for (int handle = 0; handle < simulation.Content.Crops.Count; handle++)
        {
            string cropId = simulation.Content.Crops[handle].Id;
            if (simulation.Validate(new SellCrop(cropId, 1)).IsSuccess)
            {
                return cropId;
            }
        }

        return string.Empty;
    }

    /// <summary>找第一个 Validate 通过的可买道具；用于低成本制造未读日志。</summary>
    private static string FindBuyableItem(ISimulation simulation)
    {
        for (int handle = 0; handle < simulation.Content.Items.Count; handle++)
        {
            string itemId = simulation.Content.Items[handle].Id;
            if (simulation.Validate(new BuyItem(itemId)).IsSuccess)
            {
                return itemId;
            }
        }

        return string.Empty;
    }

    /// <summary>按 Seq 升序收集日志实体；只读契约组件，不做任何规则判断。</summary>
    private static List<EventLogEntry> SortedLogs(ISimulation simulation)
    {
        var logs = new List<EventLogEntry>();
        foreach (EntityId entity in simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (simulation.World.TryGet(entity, out EventLogEntry entry))
            {
                logs.Add(entry);
            }
        }

        logs.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        return logs;
    }

    private static bool TryLatestLog(ISimulation simulation, out EventLogEntry latest)
    {
        latest = default;
        bool found = false;
        foreach (EntityId entity in simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (!simulation.World.TryGet(entity, out EventLogEntry entry))
            {
                continue;
            }

            if (!found || entry.Seq > latest.Seq)
            {
                latest = entry;
                found = true;
            }
        }

        return found;
    }

    private static bool TryReadBible(ISimulation simulation, int handle, out BibleEntry entry)
    {
        if (simulation.World.TryFind<BibleEntry>(handle, out EntityId entity))
        {
            entry = simulation.World.Get<BibleEntry>(entity);
            return true;
        }

        entry = default;
        return false;
    }

    private static int CountDiscoveredBibles(ISimulation simulation)
    {
        int count = 0;
        for (int handle = 0; handle < simulation.Content.Bibles.Count; handle++)
        {
            if (TryReadBible(simulation, handle, out BibleEntry entry) && entry.Discovered)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>找第一块 Validate 通过的建筑落点；只读内容表与契约校验。</summary>
    private static bool TryFindBuildCell(
        ISimulation simulation,
        out string buildingId,
        out int x,
        out int y)
    {
        buildingId = string.Empty;
        x = 0;
        y = 0;
        MapDef map = simulation.Content.Map;
        for (int handle = 0; handle < simulation.Content.Buildings.Count; handle++)
        {
            BuildingDef definition = simulation.Content.Buildings[handle];
            if (definition.WidthCells <= 0 || definition.HeightCells <= 0)
            {
                continue;
            }

            for (int yy = 0; yy < map.Height; yy++)
            {
                for (int xx = 0; xx < map.Width; xx++)
                {
                    if (simulation.Validate(new PlaceBuilding(definition.Id, xx, yy)).IsSuccess)
                    {
                        buildingId = definition.Id;
                        x = xx;
                        y = yy;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>找第一块可铺路的草地格；只读契约 Validate，不自己判规则。</summary>
    private static bool TryFindRoadCell(ISimulation simulation, out int x, out int y)
    {
        MapDef map = simulation.Content.Map;
        for (int yy = 0; yy < map.Height; yy++)
        {
            for (int xx = 0; xx < map.Width; xx++)
            {
                if (simulation.Validate(new PlaceRoad(xx, yy)).IsSuccess)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private static bool TryFindPlotAt(ISimulation simulation, int x, int y, out int plotValue)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Soil, GridPosition>())
        {
            GridPosition at = simulation.World.Get<GridPosition>(entity);
            if (at.X == x && at.Y == y)
            {
                plotValue = entity.Value;
                return true;
            }
        }

        plotValue = 0;
        return false;
    }

    private static bool HasBuildingAt(ISimulation simulation, int handle, int x, int y)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = simulation.World.Get<Building>(entity);
            GridPosition at = simulation.World.Get<GridPosition>(entity);
            if (building.BuildingHandle == handle && at.X == x && at.Y == y)
            {
                return true;
            }
        }

        return false;
    }

    private static int CountActiveFactoryJobs(ISimulation simulation)
    {
        int count = 0;
        foreach (EntityId entity in simulation.World.EntitiesWith<FactoryJob>())
        {
            if (simulation.World.TryGet(entity, out FactoryJob job) && !job.Done)
            {
                count++;
            }
        }

        return count;
    }

    private static int FindEmptyPlotValue(ISimulation simulation)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Soil>())
        {
            if (!simulation.World.Has<Crop>(entity))
            {
                return entity.Value;
            }
        }

        return 0;
    }

    private static long GoldOf(ISimulation simulation) =>
        simulation.World.TryFirst<Wallet>(out EntityId wallet)
            ? simulation.World.Get<Wallet>(wallet).Gold
            : 0;

    private static int TotalStock(ISimulation simulation)
    {
        int total = 0;
        for (int i = 0; i < simulation.Content.Crops.Count; i++)
        {
            total += simulation.Rules.Inventory.CountUnits(i);
        }

        return total;
    }

    private static void WriteSmokeReport(string report)
    {
        try
        {
            string gameRoot = ProjectSettings.GlobalizePath("res://");
            string path = Path.GetFullPath(Path.Combine(gameRoot, "..", "tools", "test-output.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, report);
        }
        catch (Exception exception)
        {
            GD.PushError("写 smoke 报告失败：" + exception.Message);
        }
    }
}
