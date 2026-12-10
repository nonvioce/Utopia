namespace Funfun.Sim.Content;

/// <summary>
/// 建筑模型（<c>chip_models.json</c>）：占地结构与外观数据，全部供表现层使用，模拟层不解释。
/// </summary>
/// <remarks>
/// 模拟层只读 <see cref="ChipItemDef"/> 的人气与吸引力加成；这张表的字段都是原样透传。
/// </remarks>
public sealed record ChipModelDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Explain { get; init; } = string.Empty;

    /// <summary>关联作物 id。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>占地宽（格）。</summary>
    public int Width { get; init; }

    /// <summary>占地高（格）。</summary>
    public int Height { get; init; }

    /// <summary>模型宽（像素单位）。</summary>
    public int SizeWidth { get; init; }

    /// <summary>模型高（像素单位）。</summary>
    public int SizeHeight { get; init; }

    /// <summary>表现高度。</summary>
    public int VisualHeight { get; init; }

    /// <summary>模型深度。</summary>
    public int Depth { get; init; }

    /// <summary>朝向。</summary>
    public int Dir { get; init; }

    /// <summary>是否可旋转。</summary>
    public int RotateFlag { get; init; }

    /// <summary>占地结构（每行一格）。</summary>
    public IReadOnlyList<int[]> Structure { get; init; } = [];

    /// <summary>占地结构的帧数据。</summary>
    public IReadOnlyList<int[]> StructureFrame { get; init; } = [];

    /// <summary>摆放数据。</summary>
    public IReadOnlyList<int[]> Placements { get; init; } = [];

    /// <summary>外观帧。</summary>
    public int Frame { get; init; }

    /// <summary>气泡数据。</summary>
    public IReadOnlyList<int> Fukidashi { get; init; } = [];

    /// <summary>内置物件下标。</summary>
    public IReadOnlyList<int> ChipItems { get; init; } = [];

    /// <summary>类型编号。</summary>
    public int Type { get; init; }

    /// <summary>分类编号。</summary>
    public int Category { get; init; }

    /// <summary>是否可建造。</summary>
    public bool Buildable { get; init; }

    /// <summary>建造等待。</summary>
    public int BuildWait { get; init; }

    /// <summary>是否可通行。</summary>
    public bool Walkable { get; init; }

    /// <summary>通行比例。</summary>
    public int WalkRatio { get; init; }

    /// <summary>造价。</summary>
    public int Cost { get; init; }

    /// <summary>售价。</summary>
    public int Price { get; init; }

    /// <summary>维护费。</summary>
    public int Upkeep { get; init; }

    /// <summary>所属公司编号。</summary>
    public int Company { get; init; }

    /// <summary>初始人气。</summary>
    public int InitPopular { get; init; }

    /// <summary>初始吸引力。</summary>
    public int InitAppeal { get; init; }

    /// <summary>初始地力。</summary>
    public int InitGroundPower { get; init; }

    /// <summary>初始收益。</summary>
    public int InitEarnings { get; init; }

    /// <summary>满意度。</summary>
    public int Satisfaction { get; init; }

    /// <summary>力量加成。</summary>
    public int BonusPower { get; init; }

    /// <summary>脑力加成。</summary>
    public int BonusBrain { get; init; }

    /// <summary>体力加成。</summary>
    public int BonusStamina { get; init; }

    /// <summary>持有数量。</summary>
    public int HaveNum { get; init; }

    /// <summary>使用时间。</summary>
    public int UseTime { get; init; }

    /// <summary>队列类型。</summary>
    public int QueueType { get; init; }

    /// <summary>研究编号。</summary>
    public int Research { get; init; }

    /// <summary>研究范围。</summary>
    public int ResearchRange { get; init; }

    /// <summary>组合标志。</summary>
    public int CmbFlag { get; init; }

    /// <summary>父模型编号。</summary>
    public int ParentMapChip { get; init; }

    /// <summary>拼接模型编号。</summary>
    public int JointMapChip { get; init; }

    /// <summary>标志位。</summary>
    public int Flags { get; init; }

    /// <summary>原样透传：SEB 数值。</summary>
    public int Seb { get; init; }

    /// <summary>原样透传：SEB 使用标记。</summary>
    public int SebUse { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 建筑内置物件（<c>chip_items.json</c>）：建筑通过 <see cref="BuildingDef.ChipItems"/> 引用，
/// 提供人气与吸引力加成。
/// </summary>
public sealed record ChipItemDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>人气加成。</summary>
    public int BonusPopular { get; init; }

    /// <summary>吸引力加成。</summary>
    public int BonusAppeal { get; init; }

    /// <summary>原样透传：售价加成。</summary>
    public int BonusPrice { get; init; }

    /// <summary>原样透传：八维元素。</summary>
    public IReadOnlyList<int> Elements { get; init; } = [];

    /// <summary>原样透传：数量。</summary>
    public int Num { get; init; }

    /// <summary>图标编号（表现层用）。</summary>
    public int Icon { get; init; }

    /// <summary>原样透传：标志位。</summary>
    public int Flags { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
