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
            CommandError.HousingFull => "住房已满，住不下更多工人",
            CommandError.AlreadyEquipped => "已经装备了同款装备",
            CommandError.NotAWorker => "目标不是工人",
            CommandError.NodeNotReady => "还没长好，稍后再采集",
            CommandError.SeasonClosed => "这个季节采集不了",
            CommandError.RequestNotAvailable => "这条委托现在不能接",
            CommandError.ContestNotOpen => "这个赛事还没开放",
            CommandError.NotEntered => "还没有报名这个赛事",
            CommandError.AlreadyJudged => "这个赛事已经评过名次了",
            CommandError.NotEnoughProduce => result.Required > 0
                ? $"产物不够，还差 {result.Required}"
                : "产物不够",
            CommandError.NoActiveOrder => "今天没有进行中的订单",
            CommandError.OrderAlreadyFulfilled => "这一单已经交付了",
            CommandError.StoryNotAvailable => "这段剧情还没到",
            CommandError.StoryResolved => "这段剧情已经结束",
            CommandError.InvalidChoice => "这个选项不能选",
            CommandError.AlreadyOwned => "已经拥有这辆车了",
            CommandError.MaxLevel => "已经升到最高等级",
            CommandError.NotAVehicle => "目标不是车辆",
            _ => $"操作失败（错误码 {(int)result.Error}）",
        };
    }

    /// <summary>
    /// 阻塞引导：在 Describe 的基础上给出下一步动作；只用于表现层面板提示，
    /// 不参与规则判定，所有文案保持中文且不暴露枚举名。
    /// </summary>
    public static string Guidance(CommandResult result)
    {
        return result.Error switch
        {
            CommandError.None => string.Empty,
            CommandError.InsufficientGold => result.Required > 0
                ? "金币不足，还差 " + result.Required + " 金，先去仓库卖货"
                : "金币不足，先去仓库卖货",
            CommandError.ItemCapReached => result.Required > 0
                ? "已满仓（最多 " + result.Required + "），先用掉再买"
                : "已满仓，先用掉再买",
            CommandError.HousingFull => "住房已满，先建造住宅再雇佣",
            CommandError.NoFreeCell => "没有空位（满仓），先腾出空间",
            CommandError.NoCrop => "无作物，先选种子播种",
            CommandError.NoCropInField => "无作物，先播种再使用道具",
            CommandError.NotEnoughStock => "库存不够，先去种地或收获",
            CommandError.MissingIngredient => "原料不够，先备齐原料",
            CommandError.MissingFeed => "饲料不够，先备齐饲料",
            CommandError.SeasonNotAllowed => "当前季节不能种，换季再来",
            CommandError.CropLocked => "作物未解锁，先去成长面板解锁",
            CommandError.BuildingLocked => "建筑未解锁，先去成长面板解锁",
            CommandError.BuildingRequired => "缺少对应建筑，先去建造",
            CommandError.PrerequisiteNotMet => "前置研究未完成，先完成前置",
            CommandError.ConditionsNotMet => "开放条件未满足，先补齐建筑或研究",
            CommandError.RecipeLocked => "配方未解锁或加工坊正忙",
            CommandError.ItemOutOfStock => "道具用完了，先去道具面板补充",
            CommandError.PreviousPlotMissing => "要先买前面的地块",
            CommandError.ObstacleInTheWay => "先清理山石才能买地",
            _ => Describe(result),
        };
    }

    /// <summary>是否属于「按钮被阻塞、需要给出下一步」的错误；已完成/已拥有等被动态不显示引导。</summary>
    public static bool NeedsGuidance(CommandError error)
    {
        return error switch
        {
            CommandError.None => false,
            CommandError.AlreadyOwned => false,
            CommandError.AlreadyPurchased => false,
            CommandError.AlreadyCleared => false,
            CommandError.NoObstacle => false,
            CommandError.AlreadyJudged => false,
            CommandError.MaxLevel => false,
            CommandError.AlreadyEquipped => false,
            CommandError.AlreadyUnlocked => false,
            CommandError.AlreadyOpened => false,
            CommandError.AlreadyInvested => false,
            CommandError.SkillAlreadyGranted => false,
            CommandError.NothingToDeliver => false,
            CommandError.RequestNotAccepted => false,
            CommandError.OrderAlreadyFulfilled => false,
            CommandError.StoryResolved => false,
            _ => true,
        };
    }

    /// <summary>引导优先级：0 = 满仓/金币不足/无工人/无作物等主阻塞，1 = 其他阻塞，Int32.MaxValue = 不提示。</summary>
    public static int GuidancePriority(CommandError error)
    {
        return error switch
        {
            CommandError.None => int.MaxValue,
            CommandError.InsufficientGold => 0,
            CommandError.ItemCapReached => 0,
            CommandError.HousingFull => 0,
            CommandError.NoFreeCell => 0,
            CommandError.NoCrop => 0,
            CommandError.NoCropInField => 0,
            _ => 1,
        };
    }
}
