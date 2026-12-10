using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>实体层：工人等 actor；开启 y 排序，脚底位置决定遮挡。</summary>
public partial class EntityLayerView : Node2D
{
    private readonly Dictionary<int, WorkerView> _workers = new();
    private ISimulation? _sim;
    private PackedScene _scene = null!;
    private long _lastSyncTick = -1;

    public int Count => _workers.Count;

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/WorkerView.tscn");
        YSortEnabled = true;
    }

    public void Bind(ISimulation sim, float cellSize)
    {
        _sim = sim;
        foreach (EntityId worker in sim.World.EntitiesWith<Worker>())
        {
            var view = _scene.Instantiate<WorkerView>();
            AddChild(view);
            view.Bind(worker, sim, cellSize);
            _workers[worker.Value] = view;
        }
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick - _lastSyncTick < 4)
        {
            return;
        }

        _lastSyncTick = tick;
        foreach ((int id, WorkerView view) in _workers)
        {
            if (_sim.World.TryGet(new EntityId(id), out Worker worker))
            {
                view.SetGrid(worker.GridX, worker.GridY);
            }
        }
    }
}
