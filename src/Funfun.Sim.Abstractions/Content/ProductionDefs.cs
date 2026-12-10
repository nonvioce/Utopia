using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>动物（<c>animals.json</c>）。</summary>
public sealed record AnimalDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>买入价。</summary>
    public long BuyCost { get; init; }

    /// <summary>饲料作物 id；空表示不需要喂食。</summary>
    public string FeedCrop { get; init; } = string.Empty;

    /// <summary>每头每次喂食消耗的饲料单位数；喂一次可以多产出一次。</summary>
    public int FeedUnits { get; init; }

    /// <summary>从买入到长成的 tick 数。</summary>
    public int GrowTicks { get; init; }

    /// <summary>两次产出之间的 tick 数。</summary>
    public int ProduceTicks { get; init; }

    /// <summary>产物作物 id。</summary>
    public string Product { get; init; } = string.Empty;

    /// <summary>每次产出的单位数。</summary>
    public int YieldUnits { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>采集点类型（原样透传；模拟层不区分）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GatheringKind>))]
public enum GatheringKind
{
    /// <summary>树。</summary>
    [JsonStringEnumMemberName("tree")]
    Tree = 0,

    /// <summary>山。</summary>
    [JsonStringEnumMemberName("mountain")]
    Mountain = 1,
}

/// <summary>采集点（<c>gathering.json</c>）。</summary>
public sealed record GatheringNodeDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>采集点类型（表现层用）。</summary>
    public GatheringKind Kind { get; init; } = GatheringKind.Tree;

    /// <summary>采到的作物 id；空表示只拿金币。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>每次采集的金币。</summary>
    public long GatherGold { get; init; }

    /// <summary>一轮可采的次数。</summary>
    public int MaxUnits { get; init; }

    /// <summary>采空后多少 tick 补满；0 表示不再生。</summary>
    public int RegrowTicks { get; init; }

    /// <summary>开放的季节；空表示全季开放。</summary>
    public IReadOnlyList<int> Seasons { get; init; } = [];

    /// <summary>所在列（表现层用；模拟层不占位、不阻挡寻路）。</summary>
    public int X { get; init; }

    /// <summary>所在行（表现层用；模拟层不占位、不阻挡寻路）。</summary>
    public int Y { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>待售土地（<c>land.json</c>）。</summary>
public sealed record LandParcelDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>地价。</summary>
    public long Cost { get; init; }

    /// <summary>对应的地块槽位下标（必须是 <see cref="PlotUnlock.Purchase"/> 类槽位）。</summary>
    public int PlotIndex { get; init; }

    /// <summary>这块地的大地块产量加成（百分比）。</summary>
    public int LargeBlockPercent { get; init; }

    /// <summary>槽位上是否压着山石。</summary>
    public bool Obstacle { get; init; }

    /// <summary>山石名称（表现层用）。</summary>
    public string ObstacleName { get; init; } = string.Empty;

    /// <summary>清理山石的费用。</summary>
    public long ClearCost { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>车辆（<c>vehicles.json</c>）。</summary>
public sealed record VehicleDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>车型标记（原样透传）。</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>购车费。</summary>
    public long BuyCost { get; init; }

    /// <summary>1 级载重（单位）。</summary>
    public int Capacity { get; init; } = 1;

    /// <summary>速度（万分比）：每 tick 累加，累满 10000 走 1 格。</summary>
    public int SpeedBp { get; init; } = 10000;

    /// <summary>由这辆车装运的收获量加成（万分比）。</summary>
    public int CargoBp { get; init; }

    /// <summary>升级费用（每级乘以当前等级）。</summary>
    public long UpgradeCost { get; init; }

    /// <summary>每升一级增加的载重。</summary>
    public int UpgradeCapacity { get; init; }

    /// <summary>最高等级（默认 1，即不可升级）。</summary>
    public int MaxLevel { get; init; } = 1;

    /// <summary>原样透传：车身外观编号。</summary>
    public int Body0 { get; init; }

    /// <summary>原样透传：车身外观编号。</summary>
    public int Body1 { get; init; }

    /// <summary>原样透传：车身外观编号。</summary>
    public int BodyOpt0 { get; init; }

    /// <summary>原样透传：车身外观编号。</summary>
    public int BodyOpt1 { get; init; }

    /// <summary>原样透传：轮胎外观编号。</summary>
    public int Tire { get; init; }

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
