using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>模拟时钟（单例）：游戏里唯一的逻辑时间。</summary>
public struct SimClock : IComponent
{
    /// <summary>当前绝对 tick。</summary>
    public long Tick;

    /// <summary>事件与日志的单调序号（每次分配后加 1）。</summary>
    public long EventSeq;
}

/// <summary>钱包（单例）。</summary>
public struct Wallet : IComponent
{
    /// <summary>金币余额；可以为负（拆除费等支出允许透支）。</summary>
    public long Gold;
}

/// <summary>格坐标：x 向右、y 向下，原点在左上角。</summary>
public struct GridPosition : IComponent
{
    /// <summary>列。</summary>
    public int X;

    /// <summary>行。</summary>
    public int Y;
}

/// <summary>地块类型。</summary>
public enum TileKind
{
    /// <summary>草地。</summary>
    Grass = 0,

    /// <summary>耕地。</summary>
    Tilled = 1,

    /// <summary>水面。</summary>
    Water = 2,

    /// <summary>道路。</summary>
    Road = 3,
}

/// <summary>
/// 地块外观与通行属性。地图上只有「有特殊含义」的格才有 Tile 实体：
/// 道路、耕地、山石、水塘；没有 Tile 实体的格是普通草地。
/// </summary>
public struct Tile : IComponent
{
    /// <summary>地块类型。</summary>
    public TileKind Kind;

    /// <summary>是否不可通行（山石、水塘）。</summary>
    public bool Blocked;
}
