using System.Text.Json.Serialization;
using Funfun.Sim.Spatial;

namespace Funfun.Sim.Content;

/// <summary>
/// 地图布局（<c>map.json</c>）。地图上所有「有特殊含义的格」都在这里声明；
/// 其余格是普通草地（可建、可铺路、可通行）。
/// </summary>
public sealed record MapDef
{
    /// <summary>地图列数。</summary>
    public int Width { get; init; }

    /// <summary>地图行数。</summary>
    public int Height { get; init; }

    /// <summary>一格对应的瓦片数（默认 2，即 1 格 = 2×2 张瓦片；只供表现层使用）。</summary>
    public int TilesPerCell { get; init; } = 2;

    /// <summary>地块槽位（按声明顺序编号，下标即槽位序号）。</summary>
    public IReadOnlyList<PlotSlotDef> Plots { get; init; } = [];

    /// <summary>预置的不可通行区域（水塘、谷仓）。</summary>
    public IReadOnlyList<MapBlockDef> Blocks { get; init; } = [];

    /// <summary>工人出生与待命格。</summary>
    public GridPoint WorkerSpawn { get; init; }

    /// <summary>谷仓卸货格（车辆把货运到这里卸货）。</summary>
    public GridPoint BarnDoor { get; init; }

    /// <summary>车库格（按声明顺序分配给买下的车）。</summary>
    public IReadOnlyList<GridPoint> Garages { get; init; } = [];

    /// <summary>游客入口格。</summary>
    public GridPoint VisitorGate { get; init; }

    /// <summary>游客队列格（第 0 位是队首）；超出长度时排在最后一格。</summary>
    public IReadOnlyList<GridPoint> VisitorQueue { get; init; } = [];

    /// <summary>新档开局自带的道路。</summary>
    public IReadOnlyList<GridPoint> InitialRoads { get; init; } = [];
}

/// <summary>地块槽位的解锁方式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlotUnlock>))]
public enum PlotUnlock
{
    /// <summary>新档开局就有。</summary>
    [JsonStringEnumMemberName("initial")]
    Initial = 0,

    /// <summary>由「额外开垦」类技能解锁。</summary>
    [JsonStringEnumMemberName("skill")]
    Skill = 1,

    /// <summary>由购买待售土地解锁。</summary>
    [JsonStringEnumMemberName("purchase")]
    Purchase = 2,
}

/// <summary>一个地块槽位。</summary>
/// <param name="X">列。</param>
/// <param name="Y">行。</param>
/// <param name="Unlock">解锁方式。</param>
public sealed record PlotSlotDef(int X, int Y, PlotUnlock Unlock);

/// <summary>预置不可通行区域的类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MapBlockKind>))]
public enum MapBlockKind
{
    /// <summary>水塘：不可通行、不可建、不可铺路。</summary>
    [JsonStringEnumMemberName("water")]
    Water = 0,

    /// <summary>谷仓：不可通行、不可建、不可铺路。</summary>
    [JsonStringEnumMemberName("barn")]
    Barn = 1,
}

/// <summary>一块预置的不可通行区域（矩形）。</summary>
/// <param name="X">左上角列。</param>
/// <param name="Y">左上角行。</param>
/// <param name="Width">宽（格）。</param>
/// <param name="Height">高（格）。</param>
/// <param name="Kind">区域类型。</param>
public sealed record MapBlockDef(int X, int Y, int Width, int Height, MapBlockKind Kind);
