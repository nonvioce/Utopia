namespace Funfun.Sim;

/// <summary>
/// 命令失败原因。数值分组只为可读性，新增码只能追加到对应组的末尾。
/// </summary>
public enum CommandError
{
    /// <summary>成功。</summary>
    None = 0,

    // —— 通用 1..19 ——
    /// <summary>内容 id 在对应内容表里不存在。</summary>
    UnknownContent = 1,

    /// <summary>实体不存在或已销毁。</summary>
    UnknownEntity = 2,

    /// <summary>参数非法（数量非正、坐标为负、枚举值越界等）。</summary>
    InvalidArgument = 3,

    /// <summary>金币不足；<see cref="CommandResult.Required"/> 为缺口。</summary>
    InsufficientGold = 10,

    // —— 地块与作物 20..39 ——
    /// <summary>目标不是可耕种地块。</summary>
    NotAPlot = 20,

    /// <summary>地块处于撂荒状态。</summary>
    PlotFallowed = 21,

    /// <summary>地块上已有作物。</summary>
    PlotOccupied = 22,

    /// <summary>地块正被工人占用。</summary>
    PlotClaimed = 23,

    /// <summary>作物不可播种（<c>plantable = false</c>）。</summary>
    CropNotPlantable = 24,

    /// <summary>当前季节不允许播种该作物。</summary>
    SeasonNotAllowed = 25,

    /// <summary>作物未解锁（研究或执照未满足）。</summary>
    CropLocked = 26,

    /// <summary>目标地块上没有作物。</summary>
    NoCrop = 27,

    /// <summary>作物尚未成熟。</summary>
    CropNotMature = 28,

    /// <summary>地块没有撂荒，无需复耕。</summary>
    PlotNotFallowed = 29,

    // —— 工人 40..59 ——
    /// <summary>住房容量已满。</summary>
    HousingFull = 40,

    /// <summary>工人已装备同款装备。</summary>
    AlreadyEquipped = 41,

    /// <summary>目标实体不是工人。</summary>
    NotAWorker = 42,

    // —— 建筑与道路 60..79 ——
    /// <summary>坐标越出地图。</summary>
    OutOfBounds = 60,

    /// <summary>占地压到保留格（水塘、地块槽位）。</summary>
    CellReserved = 61,

    /// <summary>占地压到已有建筑、工地、道路或山石。</summary>
    CellOccupied = 62,

    /// <summary>该格没有建筑或工地。</summary>
    NoBuildingAtCell = 63,

    /// <summary>找不到可用的空地（可建或可铺路）。</summary>
    NoFreeCell = 64,

    /// <summary>该格不是道路。</summary>
    NotARoad = 65,

    /// <summary>该格不是可铺路的草地。</summary>
    NotGrass = 66,

    /// <summary>地图上没有道路。</summary>
    NoRoad = 67,

    /// <summary>建筑未解锁（执照未满足）。</summary>
    BuildingLocked = 68,

    // —— 加工与组合 80..99 ——
    /// <summary>缺少配方要求建成的建筑。</summary>
    BuildingRequired = 80,

    /// <summary>仓库缺少原料；<see cref="CommandResult.Subject"/> 为原料作物句柄，<see cref="CommandResult.Required"/> 为缺口。</summary>
    MissingIngredient = 81,

    /// <summary>配方数据无效（原料组数不对、成品不存在等）。</summary>
    InvalidRecipe = 82,

    /// <summary>配方未解锁（执照未满足）。</summary>
    RecipeLocked = 83,

    // —— 道具 100..119 ——
    /// <summary>道具库存不足。</summary>
    ItemOutOfStock = 100,

    /// <summary>道具持有数已达上限。</summary>
    ItemCapReached = 101,

    /// <summary>田里没有作物，道具不消耗。</summary>
    NoCropInField = 102,

    // —— 土地与障碍 120..139 ——
    /// <summary>这块地已经买过。</summary>
    AlreadyPurchased = 120,

    /// <summary>必须先买前面的地块。</summary>
    PreviousPlotMissing = 121,

    /// <summary>地块槽位被山石压着，需要先清理。</summary>
    ObstacleInTheWay = 122,

    /// <summary>这块地没有山石。</summary>
    NoObstacle = 123,

    /// <summary>山石已经清理过。</summary>
    AlreadyCleared = 124,

    // —— 执照、研究、场所 140..159 ——
    /// <summary>已经解锁。</summary>
    AlreadyUnlocked = 140,

    /// <summary>前置研究未完成。</summary>
    PrerequisiteNotMet = 141,

    /// <summary>场所开放条件未满足。</summary>
    ConditionsNotMet = 142,

    /// <summary>场所已经开放。</summary>
    AlreadyOpened = 143,

    // —— 畜牧 160..179 ——
    /// <summary>没有这种动物的存栏。</summary>
    NoAnimals = 160,

    /// <summary>这种动物不需要喂食。</summary>
    FeedNotConfigured = 161,

    /// <summary>仓库缺少饲料；<see cref="CommandResult.Subject"/> 为饲料作物句柄，<see cref="CommandResult.Required"/> 为缺口。</summary>
    MissingFeed = 162,

    // —— 采集 180..199 ——
    /// <summary>采集点正在冷却或已采空。</summary>
    NodeNotReady = 180,

    /// <summary>当前季节不开放采集。</summary>
    SeasonClosed = 181,

    // —— 委托 200..219 ——
    /// <summary>委托当前不可接（未上架、已接、已完成或已过期）。</summary>
    RequestNotAvailable = 200,

    /// <summary>没有可交付的数量（需求已满足或仓库没有该作物）。</summary>
    NothingToDeliver = 201,

    /// <summary>委托尚未接单，不能交付。</summary>
    RequestNotAccepted = 202,

    /// <summary>委托不要求这种作物。</summary>
    CropNotRequested = 203,

    // —— 评鉴 220..239 ——
    /// <summary>评鉴本月未开放。</summary>
    ContestNotOpen = 220,

    /// <summary>尚未报名。</summary>
    NotEntered = 221,

    /// <summary>本月已经提交过作品。</summary>
    AlreadyJudged = 222,

    /// <summary>仓库里没有足够的参赛作物。</summary>
    NotEnoughProduce = 223,

    // —— 交货 240..259 ——
    /// <summary>当前没有有效订单。</summary>
    NoActiveOrder = 240,

    /// <summary>当前订单已经交货。</summary>
    OrderAlreadyFulfilled = 241,

    /// <summary>仓库数量不足；<see cref="CommandResult.Required"/> 为缺口。</summary>
    NotEnoughStock = 242,

    // —— 投资 260..279 ——
    /// <summary>已经入股且该公司不允许追加入股。</summary>
    AlreadyInvested = 260,

    // —— 剧情 280..299 ——
    /// <summary>剧情尚未到出现月份。</summary>
    StoryNotAvailable = 280,

    /// <summary>剧情已经结束。</summary>
    StoryResolved = 281,

    /// <summary>选项下标越界。</summary>
    InvalidChoice = 282,

    // —— 观光 300..319 ——
    /// <summary>观光点尚未发现。</summary>
    TourNotFound = 300,

    /// <summary>观光点还在冷却中。</summary>
    TourOnCooldown = 301,

    // —— 车辆 320..339 ——
    /// <summary>同一车型只能买一辆。</summary>
    AlreadyOwned = 320,

    /// <summary>车辆已满级。</summary>
    MaxLevel = 321,

    /// <summary>目标实体不是车辆。</summary>
    NotAVehicle = 322,

    // —— 技能 340..359 ——
    /// <summary>技能已经拥有。</summary>
    SkillAlreadyGranted = 340,

    /// <summary>技能当前不在商店货架上。</summary>
    SkillNotInShop = 341,

    // —— 速度 360..379 ——
    /// <summary>不是合法的加速档位。</summary>
    InvalidSpeed = 360,
}
