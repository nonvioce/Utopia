using Funfun.Sim.Ecs;

namespace Funfun.Sim.Commands;

/// <summary>
/// 开工一项加工配方：立即扣原料，到期后成品入仓。
/// </summary>
/// <param name="RecipeId">加工配方 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Entity"/> = 新作业，<see cref="CommandResult.Amount"/> = 成品单位数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InvalidRecipe"/>、
/// <see cref="CommandError.RecipeLocked"/>、<see cref="CommandError.BuildingRequired"/>、
/// <see cref="CommandError.MissingIngredient"/>（<see cref="CommandResult.Subject"/> = 缺的作物句柄，
/// <see cref="CommandResult.Required"/> = 缺口）。
/// </remarks>
public sealed record StartFactoryJob(string RecipeId) : ICommand;

/// <summary>
/// 执行一条组合配方：消耗两组原料与金币，产出成品（品质取两组原料的较低者）。
/// </summary>
/// <param name="RecipeId">组合配方 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -配方金币，<see cref="CommandResult.Amount"/> = 成品单位数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InvalidRecipe"/>、
/// <see cref="CommandError.RecipeLocked"/>、<see cref="CommandError.MissingIngredient"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record Combine(string RecipeId) : ICommand;

/// <summary>
/// 购买一件道具。
/// </summary>
/// <param name="ItemId">道具 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -价格，<see cref="CommandResult.Amount"/> = 买后的持有数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.ItemCapReached"/>
/// （<see cref="CommandResult.Required"/> = 上限）、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuyItem(string ItemId) : ICommand;

/// <summary>
/// 使用一件道具，效果覆盖全田所有作物。
/// </summary>
/// <param name="ItemId">道具 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 受影响的地块数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.ItemOutOfStock"/>、
/// <see cref="CommandError.NoCropInField"/>（不消耗道具）。
/// </remarks>
public sealed record UseItem(string ItemId) : ICommand;

/// <summary>
/// 对指定地块使用一件道具。
/// </summary>
/// <param name="ItemId">道具 id。</param>
/// <param name="Plot">目标地块。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 1。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.ItemOutOfStock"/>、
/// <see cref="CommandError.NotAPlot"/>、<see cref="CommandError.NoCropInField"/>（不消耗道具）。
/// </remarks>
public sealed record UseItemAt(string ItemId, EntityId Plot) : ICommand;

/// <summary>
/// 直接发放道具（系统与调试入口；正常玩法通过购买、观光掉落与剧情赠礼获得）。
/// </summary>
/// <param name="ItemId">道具 id。</param>
/// <param name="Units">发放数量（正数）。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 发放后的持有数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InvalidArgument"/>、
/// <see cref="CommandError.ItemCapReached"/>。
/// </remarks>
public sealed record GrantItem(string ItemId, int Units) : ICommand;

/// <summary>
/// 买一头动物。
/// </summary>
/// <param name="AnimalId">动物 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -买入价，<see cref="CommandResult.Entity"/> = 新动物。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuyAnimal(string AnimalId) : ICommand;

/// <summary>
/// 给某种动物的全部存栏喂食（消耗仓库里的饲料作物）。
/// </summary>
/// <param name="AnimalId">动物 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 喂到的头数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.NoAnimals"/>、
/// <see cref="CommandError.FeedNotConfigured"/>、<see cref="CommandError.MissingFeed"/>
/// （<see cref="CommandResult.Subject"/> = 饲料作物句柄，<see cref="CommandResult.Required"/> = 缺口）。
/// </remarks>
public sealed record FeedAnimals(string AnimalId) : ICommand;

/// <summary>
/// 在采集点采一次。
/// </summary>
/// <param name="NodeId">采集点 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 采到的单位数（没有作物产出时为 0），
/// <see cref="CommandResult.GoldDelta"/> = 采集金币。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.NodeNotReady"/>、
/// <see cref="CommandError.SeasonClosed"/>。
/// </remarks>
public sealed record Gather(string NodeId) : ICommand;

/// <summary>
/// 买一辆车，停在地图配置的车库格。同一车型只能买一辆。
/// </summary>
/// <param name="VehicleId">车辆 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -购车费，<see cref="CommandResult.Entity"/> = 新车辆。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.AlreadyOwned"/>、
/// <see cref="CommandError.CellOccupied"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuyVehicle(string VehicleId) : ICommand;

/// <summary>
/// 升级一辆车：载重提高一级。
/// </summary>
/// <param name="Vehicle">车辆实体。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -升级费，<see cref="CommandResult.Amount"/> = 升级后的等级。
/// 失败：<see cref="CommandError.NotAVehicle"/>、<see cref="CommandError.MaxLevel"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record UpgradeVehicle(EntityId Vehicle) : ICommand;

/// <summary>
/// 按仓库标价直接卖出若干单位的作物。
/// </summary>
/// <param name="CropId">作物 id。</param>
/// <param name="Units">卖出单位数（正数）。</param>
/// <param name="Quality">只卖指定品质（0..4）；-1 表示不限品质。</param>
/// <remarks>
/// 扣货顺序：品质升序、冻结加价升序、实体 id 升序。单价按
/// <see cref="Rules.IPriceRules.UnitPrice"/>（与交货、游客零售同一条单价链）。
/// 成功：<see cref="CommandResult.GoldDelta"/> = 收入，<see cref="CommandResult.Amount"/> = 卖出的单位数。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InvalidArgument"/>、
/// <see cref="CommandError.NotEnoughStock"/>（<see cref="CommandResult.Required"/> = 缺口）。
/// </remarks>
public sealed record SellCrop(string CropId, int Units, int Quality = -1) : ICommand;
