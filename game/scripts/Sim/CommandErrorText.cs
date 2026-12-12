using Funfun.Sim;

namespace Funfun.Game.Sim;

/// <summary>把模拟层的失败码翻译成玩家可读文案；模拟层不产出玩家文案。</summary>
public static class CommandErrorText
{
    public static string Describe(CommandResult result)
    {
        return result.Error switch
        {
            CommandError.None => string.Empty,
            CommandError.UnknownContent => "没有这个内容",
            CommandError.UnknownEntity => "目标不存在",
            CommandError.InvalidArgument => "参数不对",
            CommandError.InsufficientGold => result.Required > 0
                ? $"金币不够，还差 {result.Required}"
                : "金币不够",
            CommandError.NotAPlot => "这不是可耕种的地块",
            CommandError.PlotFallowed => "这块地在撂荒",
            CommandError.PlotOccupied => "这块地已经有作物了",
            CommandError.PlotClaimed => "工人正在这块地上作业",
            CommandError.CropNotPlantable => "这种作物不能播种",
            CommandError.SeasonNotAllowed => "当前季节不能种这种作物",
            CommandError.CropLocked => "这种作物还没解锁",
            CommandError.NoCrop => "这块地上没有作物",
            CommandError.CropNotMature => "还没成熟，再等等",
            CommandError.PlotNotFallowed => "这块地没有撂荒",
            CommandError.NotEnoughStock => result.Required > 0
                ? $"库存不够，还差 {result.Required}"
                : "库存不够",
            CommandError.BuildingRequired => "缺少对应建筑",
            CommandError.MissingIngredient => result.Required > 0
                ? $"原料不够，还差 {result.Required}"
                : "原料不够",
            CommandError.InvalidRecipe => "配方不可用",
            CommandError.RecipeLocked => "配方未解锁或加工坊正忙",
            CommandError.NoFreeCell => "没有可用空地",
            CommandError.BuildingLocked => "这栋建筑还没解锁",
            CommandError.OutOfBounds => "超出地图范围",
            CommandError.CellReserved => "这块地不能占用",
            CommandError.CellOccupied => "这块地已被占用",
            CommandError.NoBuildingAtCell => "这里没有建筑",
            CommandError.NotARoad => "这里不是道路",
            CommandError.NotGrass => "这里不是草地",
            CommandError.NoRoad => "地图上没有道路",
            CommandError.AlreadyPurchased => "这块地已经买过了",
            CommandError.PreviousPlotMissing => "要先买前面的地块",
            CommandError.ObstacleInTheWay => "先清理山石才能买地",
            CommandError.NoObstacle => "这块地没有山石",
            CommandError.AlreadyCleared => "这块地已经清障了",
            CommandError.NoAnimals => "没有这种动物的存栏",
            CommandError.FeedNotConfigured => "这种动物不需要喂食",
            CommandError.MissingFeed => result.Required > 0
                ? $"饲料不够，还差 {result.Required}"
                : "饲料不够",
            CommandError.InvalidSpeed => "这个速度档不可用",
            CommandError.SkillAlreadyGranted => "已经拥有这个技能",
            CommandError.SkillNotInShop => "技能不在当前货架上",
            CommandError.AlreadyUnlocked => "已经解锁",
            CommandError.PrerequisiteNotMet => "前置研究还没完成",
            CommandError.ConditionsNotMet => "开放条件还没满足",
            CommandError.AlreadyOpened => "这处场所已经开放",
            CommandError.AlreadyInvested => "已经入股，且不能追加",
            CommandError.TourNotFound => "这个观光点还没发现",
            CommandError.TourOnCooldown => "这个观光点还在冷却中",
            CommandError.ItemOutOfStock => "道具用完了",
            CommandError.ItemCapReached => result.Required > 0
                ? $"已达上限，最多 {result.Required}"
                : "已达上限",
            CommandError.NoCropInField => "田里没有作物",
            CommandError.RequestNotAccepted => "先接这条委托",
            CommandError.CropNotRequested => "这条委托不要这种作物",
            CommandError.NothingToDeliver => "这项已经交齐",
            _ => $"操作失败（错误码 {(int)result.Error}）",
        };
    }
}
