using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Funfun.Sim.Content;

namespace Funfun.Sim.DocGen;

/// <summary>用反射、XML 文档与源码索引建立契约的文档模型。</summary>
internal static class ModelBuilder
{
    private const int RankConstructor = 0;
    private const int RankField = 1;
    private const int RankProperty = 2;
    private const int RankMethod = 3;

    private static readonly HashSet<string> ContentApiTypes = new(StringComparer.Ordinal)
    {
        "IContent", "IContentTable`1", "ContentLoadOptions", "ContentLoadResult", "ContentIssue", "ContentFingerprint",
    };

    public static Model Build(Assembly assembly, SourceIndex sources, string xmlPath)
    {
        var warnings = new List<string>();
        XmlDoc xml = XmlDoc.Load(xmlPath);
        var types = new List<TypeDoc>();
        foreach (Type type in assembly.GetExportedTypes())
        {
            types.Add(BuildType(type, sources, xml, warnings));
        }

        var references = new Dictionary<string, (string Display, string File, string Anchor)>(StringComparer.Ordinal);
        foreach (TypeDoc type in types)
        {
            references[type.FullName] = (type.Name, FileOf(type.Category), Anchors.Of(type.Name));
        }

        xml.SetTypeResolver(name => references.TryGetValue(name, out var reference) ? reference : null);

        List<ContentFileRow> contentFiles = BuildContentFiles(xml);
        var fileOfType = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ContentFileRow row in contentFiles)
        {
            fileOfType[row.RowTypeFullName] = row.File;
        }

        VerifyContentCoverage(types, fileOfType, warnings);

        return new Model
        {
            Types = types,
            Xml = xml,
            ContentFiles = contentFiles,
            ContentFileOfType = fileOfType,
            Warnings = warnings,
            Version = SimApiVersion.Current.ToString(),
        };
    }

    private static TypeDoc BuildType(Type type, SourceIndex sources, XmlDoc xml, List<string> warnings)
    {
        string fullName = DocNames.Type(type);
        string docKey = "T:" + fullName;
        TypeKind kind = KindOf(type);
        Category category = CategoryOf(type);
        string simple = DocNames.Simple(type);
        SourceLocation? location = sources.Find(simple);
        if (location is null)
        {
            warnings.Add("类型 " + fullName + " 在源码里找不到声明位置");
        }

        var members = new List<MemberDoc>();
        var enumMembers = new List<EnumMemberDoc>();
        bool positional = false;

        if (kind == TypeKind.Enum)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                enumMembers.Add(new EnumMemberDoc(
                    field.Name,
                    Convert.ToInt64(field.GetRawConstantValue(), CultureInfo.InvariantCulture),
                    field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name,
                    DocNames.Field(type, field.Name)));
            }
        }
        else if (PrimaryConstructor(type) is { } primary)
        {
            positional = true;
            foreach (ParameterInfo parameter in primary.GetParameters())
            {
                members.Add(ParameterMember(parameter, docKey, category));
            }
        }
        else
        {
            members.AddRange(PropertyMembers(type, category));
            members.AddRange(FieldMembers(type));
            members.AddRange(ConstructorMembers(type, kind, xml));
            members.AddRange(MethodMembers(type, xml));
            members.Sort(static (a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Token.CompareTo(b.Token));
        }

        return new TypeDoc(
            type,
            DocNames.Display(type),
            fullName,
            type.Namespace ?? string.Empty,
            category,
            kind,
            Declaration(type, kind, positional, members),
            docKey,
            location?.File ?? string.Empty,
            location?.Line ?? 0,
            positional,
            members,
            enumMembers,
            IsJsonStringEnum(type),
            sources.KeyExpression(simple));
    }

    /// <summary>位置记录的主构造函数：每个参数都对应一个同名同类型的公开属性。</summary>
    private static ConstructorInfo? PrimaryConstructor(Type type)
    {
        if (!type.IsClass && !type.IsValueType)
        {
            return null;
        }

        foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            ParameterInfo[] parameters = constructor.GetParameters();
            if (parameters.Length == 0)
            {
                continue;
            }

            bool allMatch = true;
            foreach (ParameterInfo parameter in parameters)
            {
                if (parameter.Name is not { } name
                    || type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is not { } property
                    || property.PropertyType != parameter.ParameterType)
                {
                    allMatch = false;
                    break;
                }
            }

            if (allMatch)
            {
                return constructor;
            }
        }

        return null;
    }

    private static MemberDoc ParameterMember(ParameterInfo parameter, string docKey, Category category)
    {
        string name = parameter.Name ?? string.Empty;
        string typeName = TypeNames.Format(parameter.ParameterType, TypeNames.Nullability(parameter));
        string signature = typeName + " " + name;
        string? defaultValue = null;
        if (parameter.HasDefaultValue)
        {
            string literal = TypeNames.Literal(parameter.DefaultValue, parameter.ParameterType);
            signature += " = " + literal;
            defaultValue = literal;
        }

        PropertyInfo? property = (parameter.Member as ConstructorInfo)?.DeclaringType?
            .GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        bool ignored = property?.GetCustomAttribute<JsonIgnoreAttribute>() is not null;
        return new MemberDoc(
            name,
            signature,
            typeName,
            parameter.ParameterType,
            docKey,
            name,
            category == Category.Content && !ignored ? JsonKey(name, parameter.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name) : null,
            defaultValue,
            false,
            null,
            RankProperty,
            parameter.Position);
    }

    private static IEnumerable<MemberDoc> PropertyMembers(Type type, Category category)
    {
        object? instance = null;
        bool instanceReady = false;
        foreach (PropertyInfo property in type.GetProperties(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (IsCompilerGenerated(property))
            {
                continue;
            }

            string typeName = TypeNames.Format(property.PropertyType, TypeNames.Nullability(property));
            ParameterInfo[] index = property.GetIndexParameters();
            string signature;
            string docKey;
            if (index.Length > 0)
            {
                signature = typeName + " this[" + string.Join(", ", index.Select(TypeNames.Parameter)) + "]";
                docKey = "P:" + DocNames.Type(type) + ".Item(" + string.Join(",", index.Select(p => DocNames.Of(p.ParameterType))) + ")";
            }
            else
            {
                string accessors = (property.CanRead ? "get; " : string.Empty)
                    + (property.CanWrite ? (IsInitOnly(property) ? "init; " : "set; ") : string.Empty);
                signature = (IsStatic(property) ? "static " : string.Empty) + typeName + " " + property.Name + " { " + accessors + "}";
                docKey = DocNames.Property(type, property.Name);
            }

            string? defaultValue = null;
            if (category == Category.Content && !IsStatic(property))
            {
                if (!instanceReady)
                {
                    instance = TryCreate(type);
                    instanceReady = true;
                }

                if (instance is not null)
                {
                    defaultValue = TypeNames.JsonValue(property.GetValue(instance), property.PropertyType);
                }
            }

            yield return new MemberDoc(
                property.Name,
                signature,
                typeName,
                property.PropertyType,
                docKey,
                null,
                category == Category.Content && property.GetCustomAttribute<JsonIgnoreAttribute>() is null
                    ? JsonKey(property.Name, property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name)
                    : null,
                defaultValue,
                false,
                null,
                RankProperty,
                property.MetadataToken);
        }
    }

    private static IEnumerable<MemberDoc> FieldMembers(Type type)
    {
        foreach (FieldInfo field in type.GetFields(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (IsCompilerGenerated(field))
            {
                continue;
            }

            string typeName = TypeNames.Format(field.FieldType, TypeNames.Nullability(field));
            string? constValue = null;
            string signature;
            if (field.IsLiteral)
            {
                constValue = TypeNames.Literal(field.GetRawConstantValue(), field.FieldType);
                signature = "const " + typeName + " " + field.Name + " = " + constValue;
            }
            else
            {
                signature = (field.IsStatic ? "static " : string.Empty) + typeName + " " + field.Name + ";";
            }

            yield return new MemberDoc(
                field.Name,
                signature,
                typeName,
                field.FieldType,
                DocNames.Field(type, field.Name),
                null,
                null,
                null,
                field.IsLiteral,
                constValue,
                RankField,
                field.MetadataToken);
        }
    }

    private static IEnumerable<MemberDoc> ConstructorMembers(Type type, TypeKind kind, XmlDoc xml)
    {
        if (kind is TypeKind.Interface or TypeKind.StaticClass)
        {
            yield break;
        }

        foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            ParameterInfo[] parameters = constructor.GetParameters();
            string docKey = DocNames.Method(constructor);
            if (parameters.Length == 0 && (type.IsValueType || xml.Find(docKey) is null))
            {
                // 编译器隐式生成的无参构造函数：没有文档，列出来只是噪音。
                continue;
            }

            string signature = DocNames.Display(type) + "(" + string.Join(", ", parameters.Select(TypeNames.Parameter)) + ")";
            yield return new MemberDoc(
                "#ctor",
                signature,
                string.Empty,
                typeof(void),
                docKey,
                null,
                null,
                null,
                false,
                null,
                RankConstructor,
                constructor.MetadataToken);
        }
    }

    private static IEnumerable<MemberDoc> MethodMembers(Type type, XmlDoc xml)
    {
        foreach (MethodInfo method in type.GetMethods(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (method.IsSpecialName || IsCompilerGenerated(method))
            {
                continue;
            }

            string docKey = DocNames.Method(method);
            if (xml.IsInheritOnly(docKey))
            {
                continue;
            }

            Type[] genericArguments = method.IsGenericMethodDefinition ? method.GetGenericArguments() : [];
            string generics = genericArguments.Length == 0
                ? string.Empty
                : "<" + string.Join(", ", genericArguments.Select(a => a.Name)) + ">";
            string returnType = TypeNames.Format(method.ReturnType, TypeNames.Nullability(method.ReturnParameter));
            string signature = (method.IsStatic ? "static " : string.Empty) + returnType + " " + method.Name + generics
                + "(" + string.Join(", ", method.GetParameters().Select(TypeNames.Parameter)) + ")"
                + TypeNames.Constraints(genericArguments);

            yield return new MemberDoc(
                method.Name,
                signature,
                returnType,
                method.ReturnType,
                docKey,
                null,
                null,
                null,
                false,
                null,
                RankMethod,
                method.MetadataToken);
        }
    }

    private static string Declaration(Type type, TypeKind kind, bool positional, IReadOnlyList<MemberDoc> members)
    {
        bool readOnly = type.IsValueType
            && type.GetCustomAttributesData().Any(a => a.AttributeType.Name == "IsReadOnlyAttribute");
        var sb = new StringBuilder("public ");
        switch (kind)
        {
            case TypeKind.Interface:
                sb.Append("interface ");
                break;
            case TypeKind.Enum:
                sb.Append("enum ");
                break;
            case TypeKind.StaticClass:
                sb.Append("static class ");
                break;
            case TypeKind.RecordStruct:
                sb.Append(readOnly ? "readonly record struct " : "record struct ");
                break;
            case TypeKind.RecordClass:
                if (type.IsSealed)
                {
                    sb.Append("sealed ");
                }

                sb.Append("record ");
                break;
            case TypeKind.Struct:
                if (readOnly)
                {
                    sb.Append("readonly ");
                }

                sb.Append("struct ");
                break;
            default:
                if (type.IsSealed)
                {
                    sb.Append("sealed ");
                }

                sb.Append("class ");
                break;
        }

        sb.Append(DocNames.Display(type));
        if (positional)
        {
            sb.Append('(').Append(string.Join(", ", members.Select(m => m.Signature))).Append(')');
        }

        List<string> bases = BaseList(type);
        if (bases.Count > 0)
        {
            sb.Append(" : ").Append(string.Join(", ", bases));
        }

        if (type.IsGenericTypeDefinition)
        {
            sb.Append(TypeNames.Constraints(type.GetGenericArguments()));
        }

        if (positional)
        {
            sb.Append(';');
        }

        return sb.ToString();
    }

    private static List<string> BaseList(Type type)
    {
        var names = new List<string>();
        foreach (Type contract in type.GetInterfaces())
        {
            if (contract == typeof(IComparable)
                || (contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IEquatable<>)
                        || contract.GetGenericTypeDefinition() == typeof(IComparable<>))))
            {
                continue;
            }

            names.Add(DocNames.Display(contract));
        }

        names.Sort(static (a, b) =>
        {
            int byRank = Rank(a).CompareTo(Rank(b));
            return byRank != 0 ? byRank : string.CompareOrdinal(a, b);
        });
        return names;

        static int Rank(string name) => name switch
        {
            "IComponent" => 0,
            "IKeyedComponent" => 1,
            "IPairKeyedComponent" => 2,
            _ => 3,
        };
    }

    private static TypeKind KindOf(Type type)
    {
        if (type.IsEnum)
        {
            return TypeKind.Enum;
        }

        if (type.IsInterface)
        {
            return TypeKind.Interface;
        }

        bool isRecord = type.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is not null;
        if (type.IsValueType)
        {
            return isRecord ? TypeKind.RecordStruct : TypeKind.Struct;
        }

        if (type.IsAbstract && type.IsSealed)
        {
            return TypeKind.StaticClass;
        }

        return isRecord ? TypeKind.RecordClass : TypeKind.Class;
    }

    private static Category CategoryOf(Type type) => type.Namespace switch
    {
        "Funfun.Sim.Commands" => Category.Commands,
        "Funfun.Sim.Events" => Category.Events,
        "Funfun.Sim.State" => Category.State,
        "Funfun.Sim.Content" => ContentApiTypes.Contains(type.Name) ? Category.Api : Category.Content,
        _ => Category.Api,
    };

    private static string FileOf(Category category) => category switch
    {
        Category.Api => "api.md",
        Category.Commands => "commands.md",
        Category.Events => "events.md",
        Category.State => "state.md",
        _ => "content.md",
    };

    private static bool IsJsonStringEnum(Type type) =>
        type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType is { IsGenericType: true } converter
        && converter.GetGenericTypeDefinition() == typeof(JsonStringEnumConverter<>);

    private static List<ContentFileRow> BuildContentFiles(XmlDoc xml)
    {
        var rows = new List<ContentFileRow>();
        Type content = typeof(IContent);
        foreach (PropertyInfo property in content.GetProperties())
        {
            Type propertyType = property.PropertyType;
            Type rowType = propertyType.IsGenericType ? propertyType.GetGenericArguments()[0] : propertyType;
            string key = DocNames.Property(content, property.Name);
            string file = "—";
            foreach (string cref in xml.Crefs(key, "summary"))
            {
                const string prefix = "F:Funfun.Sim.Content.ContentFiles.";
                if (cref.StartsWith(prefix, StringComparison.Ordinal))
                {
                    FieldInfo? field = typeof(ContentFiles).GetField(cref.Substring(prefix.Length), BindingFlags.Public | BindingFlags.Static);
                    if (field?.GetRawConstantValue() is string value)
                    {
                        file = value;
                    }
                }
            }

            if (file == "—" && DocNames.Simple(rowType).StartsWith("Mod", StringComparison.Ordinal))
            {
                file = "mod.json（各 mod 合并）";
            }

            rows.Add(new ContentFileRow(file, property.Name, DocNames.Display(rowType), DocNames.Type(rowType), key));
        }

        return rows;
    }

    private static void VerifyContentCoverage(IReadOnlyList<TypeDoc> types, IReadOnlyDictionary<string, string> fileOfType, List<string> warnings)
    {
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (TypeDoc type in types)
        {
            if (type.Category != Category.Content)
            {
                continue;
            }

            foreach (MemberDoc member in type.Members)
            {
                Collect(member.MemberType, referenced);
            }
        }

        foreach (TypeDoc type in types)
        {
            if (type.Category != Category.Content
                || type.Kind is TypeKind.Enum or TypeKind.StaticClass
                || fileOfType.ContainsKey(type.FullName)
                || referenced.Contains(type.FullName))
            {
                continue;
            }

            warnings.Add("内容定义 " + type.Name + " 既没有被 IContent 暴露，也没有被其他定义引用");
        }
    }

    private static void Collect(Type type, HashSet<string> sink)
    {
        if (type.IsByRef || type.IsArray)
        {
            Collect(type.GetElementType()!, sink);
            return;
        }

        if (type.IsGenericParameter)
        {
            return;
        }

        if (type.IsGenericType)
        {
            foreach (Type argument in type.GetGenericArguments())
            {
                Collect(argument, sink);
            }
        }

        if (type.Namespace == "Funfun.Sim.Content")
        {
            sink.Add(DocNames.Type(type));
        }
    }

    private static object? TryCreate(Type type)
    {
        try
        {
            return Activator.CreateInstance(type);
        }
        catch (MissingMethodException)
        {
            return null;
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private static string JsonKey(string name, string? explicitName) =>
        explicitName ?? JsonNamingPolicy.SnakeCaseLower.ConvertName(name);

    private static bool IsInitOnly(PropertyInfo property) =>
        property.SetMethod is { } setter
        && setter.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.Name == "IsExternalInit");

    private static bool IsStatic(PropertyInfo property) =>
        property.GetMethod?.IsStatic ?? property.SetMethod?.IsStatic ?? false;

    private static bool IsCompilerGenerated(MemberInfo member) =>
        member.GetCustomAttributes(typeof(CompilerGeneratedAttribute), false).Length > 0;
}
