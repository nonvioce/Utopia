using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>工人 actor：精灵底边对齐格底边，配合 Entities 层的 y 排序。</summary>
public partial class WorkerView : Node2D
{
    private Sprite2D _sprite = null!;
    private ISimulation _sim = null!;
    private EntityId _entity;
    private float _cellSize;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _sprite.Centered = false;
        _sprite.Texture = ResourceCatalog.Instance.FarmerSprite;
        _sprite.Scale = new Vector2(0.75f, 0.75f);
        _sprite.Position = new Vector2(-24, -48);
    }

    public void Bind(EntityId entity, ISimulation sim, float cellSize)
    {
        _entity = entity;
        _sim = sim;
        _cellSize = cellSize;
        if (_sim.World.TryGet(_entity, out Worker worker))
        {
            SetGrid(worker.GridX, worker.GridY);
        }
    }

    public void SetGrid(int x, int y)
    {
        Position = new Vector2(x * _cellSize + _cellSize * 0.5f, y * _cellSize + _cellSize);
    }
}
