using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 待售土地上的山石：按内容表与 ObstacleState 画一组灰色岩块，纯表现、不占实体。
/// 山石格由 LandParcelDef.PlotIndex 定位，清障后由 ObstacleCleared 事件触发重画。
/// </summary>
public partial class LandObstacleView : Node2D
{
    private readonly List<Vector2> _rocks = new();
    private float _cellSize = WorldMetrics.CellSize;

    public int ObstacleCount => _rocks.Count;

    public void Bind(ISimulation sim, IWorldView world, float cellSize)
    {
        _cellSize = cellSize;
        _rocks.Clear();

        IContent content = sim.Content;
        for (int handle = 0; handle < content.LandParcels.Count; handle++)
        {
            LandParcelDef definition = content.LandParcels[handle];
            if (!definition.Obstacle)
            {
                continue;
            }

            if (world.TryFind<ObstacleState>(handle, out EntityId entity)
                && world.TryGet(entity, out ObstacleState state)
                && state.Cleared)
            {
                continue;
            }

            if (definition.PlotIndex < 0 || definition.PlotIndex >= content.Map.Plots.Count)
            {
                continue;
            }

            PlotSlotDef slot = content.Map.Plots[definition.PlotIndex];
            _rocks.Add(new Vector2(
                (slot.X + 0.5f) * cellSize,
                (slot.Y + 0.78f) * cellSize));
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        float s = _cellSize;
        var shadow = new Color(0.06f, 0.08f, 0.05f, 0.28f);
        var body = new Color(0.55f, 0.55f, 0.52f);
        var light = new Color(0.68f, 0.68f, 0.63f);
        var dark = new Color(0.33f, 0.33f, 0.31f);

        foreach (Vector2 center in _rocks)
        {
            DrawCircle(center + new Vector2(0f, 0.18f * s), 0.30f * s, shadow);

            Vector2[] rock =
            {
                center + new Vector2(-0.34f * s, -0.10f * s),
                center + new Vector2(-0.22f * s, -0.38f * s),
                center + new Vector2(0.04f * s, -0.44f * s),
                center + new Vector2(0.31f * s, -0.22f * s),
                center + new Vector2(0.32f * s, 0.08f * s),
                center + new Vector2(0.08f * s, 0.22f * s),
                center + new Vector2(-0.26f * s, 0.16f * s),
            };
            DrawColoredPolygon(rock, body);

            Vector2[] facet =
            {
                center + new Vector2(-0.20f * s, -0.26f * s),
                center + new Vector2(0.02f * s, -0.36f * s),
                center + new Vector2(0.16f * s, -0.14f * s),
                center + new Vector2(-0.06f * s, 0.02f * s),
            };
            DrawColoredPolygon(facet, light);

            Vector2[] outline =
            {
                rock[0], rock[1], rock[2], rock[3],
                rock[4], rock[5], rock[6], rock[0],
            };
            DrawPolyline(outline, dark, 0.035f * s);
        }
    }
}
