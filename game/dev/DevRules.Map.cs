using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 规则查询分片：只实现表现层与假模拟器自身用得到的部分，其余返回 0 / false / 空。</summary>
public sealed partial class DevRules
{
    // —— IMapRules ——

    public bool IsInBounds(int x, int y) => x >= 0 && y >= 0 && x < Content.Map.Width && y < Content.Map.Height;

    public bool IsRoad(int x, int y)
    {
        IReadOnlyList<EntityId> tiles = World.EntitiesWith<Tile, GridPosition>();
        for (int i = 0; i < tiles.Count; i++)
        {
            GridPosition at = World.Get<GridPosition>(tiles[i]);
            Tile tile = World.Get<Tile>(tiles[i]);
            if (at.X == x && at.Y == y)
            {
                return tile.Kind == TileKind.Road;
            }
        }

        return false;
    }

    public int RoadMask(int x, int y) => 0;

    public int RoadCount()
    {
        int count = 0;
        IReadOnlyList<EntityId> tiles = World.EntitiesWith<Tile>();
        for (int i = 0; i < tiles.Count; i++)
        {
            if (World.Get<Tile>(tiles[i]).Kind == TileKind.Road)
            {
                count++;
            }
        }

        return count;
    }

    public bool IsPlotSlot(int x, int y) => PlotSlotIndex(x, y) >= 0;

    public int PlotSlotIndex(int x, int y)
    {
        IReadOnlyList<PlotSlotDef> slots = Content.Map.Plots;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].X == x && slots[i].Y == y)
            {
                return i;
            }
        }

        return -1;
    }

    public GridPoint PlotSlotCell(int slotIndex) =>
        slotIndex >= 0 && slotIndex < Content.Map.Plots.Count
            ? new GridPoint(Content.Map.Plots[slotIndex].X, Content.Map.Plots[slotIndex].Y)
            : new GridPoint(0, 0);

    public GridPoint QueueCell(int queueIndex) =>
        queueIndex >= 0 && queueIndex < Content.Map.VisitorQueue.Count
            ? Content.Map.VisitorQueue[queueIndex]
            : new GridPoint(0, 0);

    public IReadOnlyList<GridPoint> FindPath(GridPoint from, GridPoint to) => Array.Empty<GridPoint>();

    public int PathCost(IReadOnlyList<GridPoint> path) => path is { Count: > 1 } ? (path.Count - 1) * 10 : -1;

    private static bool SeasonAllows(CropDef def, int seasonIndex)
    {
        if (def.Seasons.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < def.Seasons.Count; i++)
        {
            if (def.Seasons[i] == seasonIndex)
            {
                return true;
            }
        }

        return false;
    }
}
