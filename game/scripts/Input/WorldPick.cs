namespace Funfun.Game.Input;

/// <summary>一次世界点击命中的实体类别；数值与信号参数兼容。</summary>
public enum WorldPickKind
{
    /// <summary>没有命中。</summary>
    None = 0,

    /// <summary>动物（单格）。</summary>
    Animal = 1,

    /// <summary>工人（单格）。</summary>
    Worker = 2,

    /// <summary>建筑（多格占地）。</summary>
    Building = 3,

    /// <summary>可耕种地块（单格）。</summary>
    Plot = 4,

    /// <summary>采集点（单格）。</summary>
    GatheringNode = 5,

    /// <summary>车辆（单格）。</summary>
    Vehicle = 6,
}

/// <summary>
/// 世界拾取结果：实体 id + 类别。拾取只做命中判断，
/// 不读取或修改任何游戏状态；选中与命令由 WorldRoot/Main 处理。
/// </summary>
public readonly struct WorldPick
{
    public WorldPick(int entityId, WorldPickKind kind)
    {
        EntityId = entityId;
        Kind = kind;
    }

    public int EntityId { get; }

    public WorldPickKind Kind { get; }

    public bool IsNone => Kind == WorldPickKind.None || EntityId == 0;

    public static WorldPick None => default;
}
