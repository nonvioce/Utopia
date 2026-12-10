using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>工人模板（<c>workers.json</c>）。</summary>
public sealed record WorkerDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>是否机器人：机器人不占住房、不领薪、不吃午饭。</summary>
    public bool IsRobot { get; init; }

    /// <summary>初始力量（0..力量上限）。</summary>
    public int Power { get; init; }

    /// <summary>初始脑力（0..力量上限；原实现没有这个字段，默认为 0）。</summary>
    public int Brain { get; init; }

    /// <summary>体力上限（默认 100）。</summary>
    public int Stamina { get; init; } = 100;

    /// <summary>雇佣费。</summary>
    public long HireCost { get; init; }

    /// <summary>月薪（机器人忽略）。</summary>
    public long Salary { get; init; }

    /// <summary>午饭消耗的作物 id；空表示不吃午饭。</summary>
    public string LunchCrop { get; init; } = string.Empty;

    /// <summary>午饭消耗的单位数；小于等于 0 时跳过午饭。</summary>
    public int LunchUnits { get; init; }

    /// <summary>每天吃午饭的小时（默认 12）。</summary>
    public int LunchHour { get; init; } = 12;

    /// <summary>原样透传：午饭回复的体力（原实现未使用）。</summary>
    public int LunchStamina { get; init; }

    /// <summary>工人图集路径（表现层用）。</summary>
    public string SpriteSheet { get; init; } = string.Empty;

    /// <summary>工人在图集中的行号；-1 表示未配置贴图。</summary>
    public int SpriteRow { get; init; } = -1;

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>工人装备（<c>equipment.json</c>）。</summary>
public sealed record EquipmentDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>购买价。</summary>
    public long Cost { get; init; }

    /// <summary>作业工量加成（万分比）。</summary>
    public int WorkBonusBp { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>道具效果类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ItemKind>))]
public enum ItemKind
{
    /// <summary>浇水：水分补到上限、刷新浇水窗口、清除干旱计数。</summary>
    [JsonStringEnumMemberName("water")]
    Water = 0,

    /// <summary>工量：给作物追加生长进度。</summary>
    [JsonStringEnumMemberName("work")]
    Work = 1,

    /// <summary>加价：给作物叠加每单位售价加价（收获时冻结进仓库）。</summary>
    [JsonStringEnumMemberName("price")]
    Price = 2,

    /// <summary>增产：给作物叠加额外产量（收获时结算）。</summary>
    [JsonStringEnumMemberName("quantity")]
    Quantity = 3,
}

/// <summary>道具（<c>items.json</c>）。</summary>
public sealed record ItemDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>效果类型。</summary>
    public ItemKind Kind { get; init; } = ItemKind.Water;

    /// <summary>
    /// 效果数值，含义随 <see cref="Kind"/>：浇水时忽略；工量时是工量点数；
    /// 加价时是每单位加价金额；增产时是额外单位数。
    /// </summary>
    public int Value { get; init; }

    /// <summary>购买价。</summary>
    public long Price { get; init; }

    /// <summary>新档开局自带的持有数。</summary>
    public int Have { get; init; }

    /// <summary>持有上限；0 表示不限。</summary>
    public int HaveMax { get; init; }

    /// <summary>图标编号（表现层用）。</summary>
    public int Icon { get; init; }

    /// <summary>原样透传：等级。</summary>
    public int Level { get; init; }

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>原样透传：图案编号。</summary>
    public int Pattern { get; init; }

    /// <summary>原样透传：作用范围。</summary>
    public int Range { get; init; }

    /// <summary>原样透传：脑力加成。</summary>
    public int BonusBrain { get; init; }

    /// <summary>原样透传：力量加成。</summary>
    public int BonusPower { get; init; }

    /// <summary>原样透传：体力加成。</summary>
    public int BonusStamina { get; init; }

    /// <summary>原样透传：作物加价。</summary>
    public int BonusCropPrice { get; init; }

    /// <summary>原样透传：作物增产。</summary>
    public int BonusQuantity { get; init; }

    /// <summary>原样透传：四维口味加成。</summary>
    public IReadOnlyList<int> BonusTaste { get; init; } = [];

    /// <summary>原样透传：四维口味加成上限。</summary>
    public IReadOnlyList<int> LimitTaste { get; init; } = [];

    /// <summary>原样透传：脑力加成上限。</summary>
    public int LimitBrain { get; init; }

    /// <summary>原样透传：力量加成上限。</summary>
    public int LimitPower { get; init; }

    /// <summary>原样透传：体力加成上限。</summary>
    public int LimitStamina { get; init; }

    /// <summary>原样透传：作物加价上限。</summary>
    public int LimitCropPrice { get; init; }

    /// <summary>原样透传：作物增产上限。</summary>
    public int LimitQuantity { get; init; }

    /// <summary>原样透传：八维元素。</summary>
    public IReadOnlyList<int> Elements { get; init; } = [];

    /// <summary>原样透传：八维元素加成。</summary>
    public IReadOnlyList<int> BonusElements { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 午饭菜单（<c>lunch.json</c>）。工人每天在模板指定的时刻吃一次：系统从「付得起」的菜单里
/// 按评分（体力 + 力量×2 + 脑力×2 + 满意度×3）选最高分的一份。
/// </summary>
/// <remarks>
/// 属性效果有两套口径，数据二选一：
/// <list type="bullet">
/// <item>概率口径：<see cref="StaminaRatio"/>、<see cref="PowerRatio"/>、<see cref="StaminaValue"/>、
/// <see cref="PowerValue"/>、<see cref="BrainValue"/> 任一大于 0 时启用。先过 1/10 的触发门；
/// 触发后掷点，小于 <see cref="StaminaRatio"/> 加 <see cref="StaminaValue"/>，
/// 小于两者之和加 <see cref="PowerValue"/>，否则 <see cref="BrainValue"/> 大于 0 时加脑力。</item>
/// <item>平加口径：上述字段全为 0 时启用，直接加 <see cref="Stamina"/>、<see cref="Power"/>、<see cref="Brain"/>。</item>
/// </list>
/// 体力恢复在两套口径下都按「体力上限 × <see cref="RecoveryRatio"/> / 100」计算（平加口径下为 0 时改用 <see cref="Stamina"/>）。
/// </remarks>
public sealed record LunchDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>金币费用。</summary>
    public long Cost { get; init; }

    /// <summary>消耗的作物 id（每种消耗 <see cref="Units"/> 个单位）。</summary>
    public IReadOnlyList<string> Crops { get; init; } = [];

    /// <summary>每种作物消耗的单位数。</summary>
    public int Units { get; init; }

    /// <summary>平加口径下的体力恢复量。</summary>
    public int Stamina { get; init; }

    /// <summary>平加口径下的力量增加量。</summary>
    public int Power { get; init; }

    /// <summary>平加口径下的脑力增加量。</summary>
    public int Brain { get; init; }

    /// <summary>满意度增加量（两套口径都生效）。</summary>
    public int Satisfaction { get; init; }

    /// <summary>体力恢复比例（百分比，按体力上限计）。</summary>
    public int RecoveryRatio { get; init; }

    /// <summary>概率口径：体力档的掷点阈值。</summary>
    public int StaminaRatio { get; init; }

    /// <summary>概率口径：体力档的收益。</summary>
    public int StaminaValue { get; init; }

    /// <summary>概率口径：力量档的掷点阈值。</summary>
    public int PowerRatio { get; init; }

    /// <summary>概率口径：力量档的收益。</summary>
    public int PowerValue { get; init; }

    /// <summary>原样透传：脑力档阈值（原实现未使用）。</summary>
    public int BrainRatio { get; init; }

    /// <summary>概率口径：脑力档的收益。</summary>
    public int BrainValue { get; init; }

    /// <summary>图标编号（表现层用）。</summary>
    public int Icon { get; init; }

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
