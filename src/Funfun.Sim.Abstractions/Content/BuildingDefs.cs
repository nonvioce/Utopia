namespace Funfun.Sim.Content;

/// <summary>建筑（<c>buildings.json</c>）。</summary>
public sealed record BuildingDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>建造费。</summary>
    public long BuildCost { get; init; }

    /// <summary>工期（tick）；0 表示立即建成。</summary>
    public int BuildTicks { get; init; }

    /// <summary>占地宽（格）。</summary>
    public int WidthCells { get; init; }

    /// <summary>占地高（格）。</summary>
    public int HeightCells { get; init; }

    /// <summary>提供的住房容量。</summary>
    public int Housing { get; init; }

    /// <summary>每月维护费。</summary>
    public long Upkeep { get; init; }

    /// <summary>拆除费（已建成的建筑拆除时扣；工地拆除退一半建造费）。</summary>
    public long Removal { get; init; }

    /// <summary>特殊效果。</summary>
    public BuildingEffect Effect { get; init; } = BuildingEffect.None;

    /// <summary>全部已建成建筑提供的每 tick 额外移动格数。</summary>
    public int MoveBonus { get; init; }

    /// <summary>全部已建成建筑提供的收获量加成（万分比）。</summary>
    public int HarvestBonusBp { get; init; }

    /// <summary>人气（封顶 999）。</summary>
    public int Popular { get; init; }

    /// <summary>吸引力（封顶 999）。</summary>
    public int Appeal { get; init; }

    /// <summary>覆盖或 8 邻接地块的地力（封顶 100）。</summary>
    public int GroundPower { get; init; }

    /// <summary>四季的产量加成（百分比，100 = +100%，封顶 100），顺序：春、夏、秋、冬。</summary>
    public IReadOnlyList<int> SeasonBonusPercent { get; init; } = [];

    /// <summary>建筑内置物件 id（<c>chip_items.json</c>），提供人气与吸引力加成。</summary>
    public IReadOnlyList<string> ChipItems { get; init; } = [];

    /// <summary>原样透传：原实现的建筑级产量加成（百分比），未接线。</summary>
    public int BonusQuantityPercent { get; init; }

    /// <summary>原样透传：关联作物 id，未接线。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 建筑组合（<c>combinations.json</c>）：两栋建筑相邻时生效的加成。
/// </summary>
/// <remarks>
/// 百分比类字段以 100 为 1 倍；点值类字段直接累加。每多一对相邻实例就再加一份。
/// </remarks>
public sealed record CombinationDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>组合的第一栋建筑 id。</summary>
    public string BuildingA { get; init; } = string.Empty;

    /// <summary>组合的第二栋建筑 id。</summary>
    public string BuildingB { get; init; } = string.Empty;

    /// <summary>全局售价加成（万分比；每条生效组合只计一次）。</summary>
    public int SaleBonusBp { get; init; }

    /// <summary>覆盖或 8 邻接地块的产量加成（百分比）。</summary>
    public int QuantityBonusPercent { get; init; }

    /// <summary>覆盖或 8 邻接地块的售价加成（百分比）。</summary>
    public int PriceBonusPercent { get; init; }

    /// <summary>四维口味加成（百分比），顺序：鲜味、食感、香气、外观。</summary>
    public IReadOnlyList<int> TasteBonusPercent { get; init; } = [];

    /// <summary>四季产量加成（百分比），顺序：春、夏、秋、冬。</summary>
    public IReadOnlyList<int> SeasonBonusPercent { get; init; } = [];

    /// <summary>八维元素加成（点值，单维封顶 50），顺序同 <see cref="CropDef.Elements"/>。</summary>
    public IReadOnlyList<int> ElementBonus { get; init; } = [];

    /// <summary>水分加成（点值，封顶 200）。</summary>
    public int WaterBonus { get; init; }

    /// <summary>地力加成（点值）。</summary>
    public int GroundPowerBonus { get; init; }

    /// <summary>人气加成（点值）。</summary>
    public int PopularBonus { get; init; }

    /// <summary>吸引力加成（点值）。</summary>
    public int AppealBonus { get; init; }

    /// <summary>覆盖或 8 邻接的地块是否全季可种。</summary>
    public bool AllSeason { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>组合配方（<c>combination_recipes.json</c>）：两组作物加金币合成一种成品。</summary>
public sealed record CombinationRecipeDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>原料（固定两组）。</summary>
    public IReadOnlyList<FactoryInputDef> Inputs { get; init; } = [];

    /// <summary>成品作物 id。</summary>
    public string OutputCrop { get; init; } = string.Empty;

    /// <summary>成品单位数。</summary>
    public int OutputUnits { get; init; }

    /// <summary>手续费。</summary>
    public long GoldCost { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>加工配方（<c>factory_recipes.json</c>）。</summary>
public sealed record FactoryRecipeDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>开工所需的建筑 id（必须已建成）。</summary>
    public string Building { get; init; } = string.Empty;

    /// <summary>原料。</summary>
    public IReadOnlyList<FactoryInputDef> Inputs { get; init; } = [];

    /// <summary>成品作物 id。</summary>
    public string OutputCrop { get; init; } = string.Empty;

    /// <summary>成品单位数。</summary>
    public int OutputUnits { get; init; }

    /// <summary>加工时长（tick）。</summary>
    public int DurationTicks { get; init; }

    /// <summary>八维元素权重（0..10000），决定成品品质；必须 8 项。</summary>
    public IReadOnlyList<int> ElementWeights { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>一组原料。</summary>
/// <param name="Crop">作物 id。</param>
/// <param name="Units">单位数。</param>
public sealed record FactoryInputDef(string Crop, int Units);
