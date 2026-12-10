namespace Funfun.Sim.DocGen;

/// <summary>契约类型所属的参考文档分类。</summary>
internal enum Category
{
    Api,
    Commands,
    Events,
    State,
    Content,
}

/// <summary>类型的声明形态。</summary>
internal enum TypeKind
{
    Interface,
    Enum,
    RecordStruct,
    RecordClass,
    Struct,
    Class,
    StaticClass,
}

/// <summary>枚举成员。</summary>
internal sealed record EnumMemberDoc(string Name, long Value, string? JsonName, string DocKey);

/// <summary>一个可渲染的成员：属性、字段、方法、构造函数或位置记录的参数。</summary>
internal sealed record MemberDoc(
    string Name,
    string Signature,
    string TypeName,
    Type MemberType,
    string DocKey,
    string? ParamName,
    string? JsonKey,
    string? DefaultValue,
    bool IsConst,
    string? ConstValue,
    int Rank,
    int Token);

/// <summary>一个公开契约类型。</summary>
internal sealed record TypeDoc(
    Type Type,
    string Name,
    string FullName,
    string Namespace,
    Category Category,
    TypeKind Kind,
    string Declaration,
    string DocKey,
    string SourceFile,
    int SourceLine,
    bool Positional,
    IReadOnlyList<MemberDoc> Members,
    IReadOnlyList<EnumMemberDoc> EnumMembers,
    bool JsonEnum,
    string? KeyExpression)
{
    /// <summary>是否实现 <see cref="ISimEvent"/>（事件命名空间里的枚举不是事件）。</summary>
    public bool IsEvent => typeof(ISimEvent).IsAssignableFrom(Type);
}

/// <summary>内容文件一览的一行。</summary>
internal sealed record ContentFileRow(string File, string Member, string RowType, string RowTypeFullName, string DocKey);

/// <summary>契约的完整文档模型。</summary>
internal sealed class Model
{
    public required IReadOnlyList<TypeDoc> Types { get; init; }

    public required XmlDoc Xml { get; init; }

    public required IReadOnlyList<ContentFileRow> ContentFiles { get; init; }

    public required IReadOnlyDictionary<string, string> ContentFileOfType { get; init; }

    public required List<string> Warnings { get; init; }

    public required string Version { get; init; }

    public string Summary()
    {
        int commands = Types.Count(t => t.Category == Category.Commands);
        int events = Types.Count(t => t.Category == Category.Events && t.IsEvent);
        int eventEnums = Types.Count(t => t.Category == Category.Events && !t.IsEvent);
        int components = Types.Count(t => t.Category == Category.State && t.Kind != TypeKind.Enum);
        int content = Types.Count(t => t.Category == Category.Content);
        int rules = Types.Count(t => t.Namespace == "Funfun.Sim.Rules" && t.Kind == TypeKind.Interface);
        return "命令 " + commands + " 条、事件 " + events + " 个（另有事件字段辅助类型 " + eventEnums + " 个）、状态组件 " + components
            + " 个、内容定义 " + content + " 个、规则查询接口 " + rules + " 个、公开类型共 " + Types.Count + " 个。";
    }
}
