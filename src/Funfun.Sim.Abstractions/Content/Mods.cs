using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>一个已加载的 mod。</summary>
/// <param name="Id">mod 稳定 id。</param>
/// <param name="PackageDirectory">mod 包目录的路径（<c>modsRoot</c> 与包目录名拼成；<c>modsRoot</c> 是相对路径时结果也是相对路径）。不在 <c>mod.json</c> 里，由加载器拼出；上层用它定位 <see cref="ModFeatureInfo.ScriptPath"/>。</param>
/// <param name="Name">显示名。</param>
/// <param name="Version">版本号文本。</param>
/// <param name="ApiVersion">mod 声明的接口版本。</param>
/// <param name="Depends">硬依赖（<c>id</c> / <c>id&gt;=x.y.z</c> / <c>id=x.y.z</c>）。</param>
/// <param name="LoadAfter">软排序（只影响加载顺序）。</param>
/// <param name="Features">脚本功能入口（由上层加载，模拟层不执行脚本）。</param>
public sealed record ModInfo(
    string Id,
    [property: JsonIgnore] string PackageDirectory,
    string Name,
    string Version,
    int ApiVersion,
    IReadOnlyList<string> Depends,
    IReadOnlyList<string> LoadAfter,
    IReadOnlyList<ModFeatureInfo> Features);

/// <summary>mod 的一个脚本功能入口。</summary>
/// <param name="ModId">所属 mod id；不在 <c>mod.json</c> 里，由加载器填入。</param>
/// <param name="FeatureId">包内唯一的功能 id。</param>
/// <param name="Type">功能类型（原样透传，模拟层不解释；上层按它决定怎么加载脚本）。</param>
/// <param name="Title">显示标题。</param>
/// <param name="Order">排序权重，越小越靠前。</param>
/// <param name="ScriptPath">包内脚本相对路径。</param>
/// <param name="ConfigJson">功能配置（原样 JSON 文本，模拟层不解析）。</param>
public sealed record ModFeatureInfo(
    [property: JsonIgnore] string ModId,
    string FeatureId,
    string Type,
    string Title,
    int Order,
    string ScriptPath,
    string ConfigJson);

/// <summary>mod 动态组件的字段类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ModFieldType>))]
public enum ModFieldType
{
    /// <summary>32 位整数。</summary>
    [JsonStringEnumMemberName("int")]
    Int = 0,

    /// <summary>64 位整数。</summary>
    [JsonStringEnumMemberName("long")]
    Long = 1,

    /// <summary>布尔值（内存与存档里存 0/1）。</summary>
    [JsonStringEnumMemberName("bool")]
    Bool = 2,
}

/// <summary>mod 动态组件的一个字段。</summary>
/// <param name="Name">字段名（小写字母、数字、下划线；<c>_v</c> 保留）。</param>
/// <param name="Type">字段类型。</param>
/// <param name="Default">默认值。</param>
/// <param name="Min">下界（含）；null 表示不限。</param>
/// <param name="Max">上界（含）；null 表示不限。</param>
public sealed record ModFieldSchema(string Name, ModFieldType Type, long Default, long? Min, long? Max);

/// <summary>mod 动态组件的迁移操作类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ModMigrationOpKind>))]
public enum ModMigrationOpKind
{
    /// <summary>新增字段。</summary>
    [JsonStringEnumMemberName("add_field")]
    AddField = 0,

    /// <summary>重命名字段。</summary>
    [JsonStringEnumMemberName("rename_field")]
    RenameField = 1,

    /// <summary>删除字段。</summary>
    [JsonStringEnumMemberName("drop_field")]
    DropField = 2,
}

/// <summary>一步迁移操作。</summary>
/// <param name="Kind">操作类型。</param>
/// <param name="Name">目标字段名（新增/删除时使用）。</param>
/// <param name="From">原字段名（重命名时使用）。</param>
/// <param name="To">新字段名（重命名时使用）。</param>
/// <param name="Type">新增字段的类型。</param>
/// <param name="Default">新增字段的默认值。</param>
public sealed record ModMigrationOp(
    ModMigrationOpKind Kind,
    string Name,
    string? From,
    string? To,
    ModFieldType Type,
    long Default);

/// <summary>一次版本迁移：从 <paramref name="From"/> 升到 <paramref name="To"/>。</summary>
/// <param name="From">源版本。</param>
/// <param name="To">目标版本。</param>
/// <param name="Ops">按顺序执行的操作。</param>
public sealed record ModMigration(int From, int To, IReadOnlyList<ModMigrationOp> Ops);

/// <summary>mod 动态组件的冻结 schema。</summary>
/// <param name="Id">组件 id（<c>&lt;modId&gt;:&lt;name&gt;</c>）。</param>
/// <param name="SchemaVersion">当前 schema 版本。</param>
/// <param name="Fields">字段（顺序即内存行与存档字段顺序）。</param>
/// <param name="Migrations">版本迁移链。</param>
public sealed record ModComponentSchema(
    string Id,
    int SchemaVersion,
    IReadOnlyList<ModFieldSchema> Fields,
    IReadOnlyList<ModMigration> Migrations);

/// <summary>蓝图里的一个字段初值。</summary>
/// <param name="Field">字段名。</param>
/// <param name="Value">初值。</param>
public readonly record struct ModFieldValue(string Field, long Value);

/// <summary>蓝图的一部分：一个组件及其初值。</summary>
/// <param name="ComponentId">组件 id。</param>
/// <param name="Values">字段初值（未列出的字段取 schema 默认值）。</param>
public sealed record ModBlueprintPart(string ComponentId, IReadOnlyList<ModFieldValue> Values);

/// <summary>mod 蓝图：一组动态组件的组合，生成时整体落地。</summary>
/// <param name="Id">蓝图 id（<c>&lt;modId&gt;:&lt;name&gt;</c>）。</param>
/// <param name="Singleton">是否单例（新档与读档后世界里没有它就补一个实体）。</param>
/// <param name="Parts">组件清单（按声明顺序）。</param>
public sealed record ModBlueprintDef(string Id, bool Singleton, IReadOnlyList<ModBlueprintPart> Parts);

/// <summary>mod 声明式系统。</summary>
/// <param name="Id">系统 id（<c>&lt;modId&gt;:&lt;name&gt;</c>）。</param>
/// <param name="ModId">所属 mod id。</param>
/// <param name="Hook">挂点：<c>before:&lt;systemId&gt;</c> 或 <c>after:&lt;systemId&gt;</c>。</param>
/// <param name="Priority">同挂点内的优先级，越小越先。</param>
/// <param name="ProgramJson">白名单指令程序（JSON 数组文本）。</param>
public sealed record ModSystemInfo(string Id, string ModId, string Hook, int Priority, string ProgramJson);

/// <summary>mod 运行期限制。</summary>
public static class ModLimits
{
    /// <summary>单个 mod 系统单 tick 的实体访问预算。</summary>
    public const int MaxVisitsPerSystem = 4096;

    /// <summary>全部 mod 系统单 tick 的实体访问总预算。</summary>
    public const int MaxVisitsPerTick = 20000;

    /// <summary>指令程序的最大嵌套深度。</summary>
    public const int MaxProgramDepth = 64;
}
