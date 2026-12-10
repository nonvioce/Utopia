using Funfun.Sim.Ecs;

namespace Funfun.Sim.Commands;

/// <summary>
/// 在指定格放置建筑：扣建造费并开工；有工期的建筑先成为工地，完工前不提供效果。
/// </summary>
/// <param name="BuildingId">建筑 id。</param>
/// <param name="X">占地左上角列。</param>
/// <param name="Y">占地左上角行。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -建造费，<see cref="CommandResult.Entity"/> = 工地或建筑实体。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.BuildingLocked"/>、
/// <see cref="CommandError.OutOfBounds"/>、<see cref="CommandError.CellReserved"/>、
/// <see cref="CommandError.CellOccupied"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PlaceBuilding(string BuildingId, int X, int Y) : ICommand;

/// <summary>
/// 自动找一块空地放置建筑：按行优先（先 y 后 x）扫描第一块能放下的位置。
/// </summary>
/// <param name="BuildingId">建筑 id。</param>
/// <remarks>
/// 成功：结果同 <see cref="PlaceBuilding"/>，位置读新实体的 <see cref="State.GridPosition"/>。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.BuildingLocked"/>、
/// <see cref="CommandError.NoFreeCell"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PlaceBuildingAtNextFree(string BuildingId) : ICommand;

/// <summary>
/// 拆除某格上的建筑或工地。工地退还一半建造费；已建成的建筑扣拆除费。
/// </summary>
/// <param name="X">占地内任意一格的列。</param>
/// <param name="Y">占地内任意一格的行。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = 退款（正）或拆除费（负）。
/// 失败：<see cref="CommandError.NoBuildingAtCell"/>。
/// </remarks>
public sealed record DemolishBuilding(int X, int Y) : ICommand;

/// <summary>
/// 在指定草地格铺路，扣铺路费。
/// </summary>
/// <param name="X">列。</param>
/// <param name="Y">行。</param>
/// <remarks>
/// 失败：<see cref="CommandError.OutOfBounds"/>、<see cref="CommandError.CellReserved"/>、
/// <see cref="CommandError.CellOccupied"/>、<see cref="CommandError.NotGrass"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PlaceRoad(int X, int Y) : ICommand;

/// <summary>
/// 拆掉指定格的道路，扣拆除费。
/// </summary>
/// <param name="X">列。</param>
/// <param name="Y">行。</param>
/// <remarks>
/// 失败：<see cref="CommandError.NotARoad"/>。
/// </remarks>
public sealed record RemoveRoad(int X, int Y) : ICommand;

/// <summary>
/// 按行优先（先 y 后 x）找第一块可铺路的草地铺路。
/// </summary>
/// <remarks>
/// 失败：<see cref="CommandError.NoFreeCell"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PlaceRoadAny() : ICommand;

/// <summary>
/// 按行优先（先 y 后 x）拆掉第一条道路。
/// </summary>
/// <remarks>
/// 失败：<see cref="CommandError.NoRoad"/>。
/// </remarks>
public sealed record RemoveRoadAny() : ICommand;

/// <summary>
/// 购买一块待售土地；购买后该地块槽位开垦为可耕地。
/// </summary>
/// <param name="LandId">待售土地 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -地价，<see cref="CommandResult.Entity"/> = 新地块。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.AlreadyPurchased"/>、
/// <see cref="CommandError.PreviousPlotMissing"/>、<see cref="CommandError.ObstacleInTheWay"/>、
/// <see cref="CommandError.CellOccupied"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuyLand(string LandId) : ICommand;

/// <summary>
/// 清理某块土地上的山石；被山石压住的地块槽位清理后才能开垦。
/// </summary>
/// <param name="LandId">待售土地 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -清理费。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.NoObstacle"/>、
/// <see cref="CommandError.AlreadyCleared"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record ClearObstacle(string LandId) : ICommand;
