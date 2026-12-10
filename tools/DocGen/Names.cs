using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;

namespace Funfun.Sim.DocGen;

/// <summary>XML 文档文件里的成员键与类型名。</summary>
internal static class DocNames
{
    public static string Type(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    public static string Simple(Type type)
    {
        string name = type.Name;
        int tick = name.IndexOf('`');
        return tick < 0 ? name : name.Substring(0, tick);
    }

    public static string Display(Type type)
    {
        if (!type.IsGenericType)
        {
            return type.Name;
        }

        return Simple(type) + "<" + string.Join(", ", type.GetGenericArguments().Select(Display)) + ">";
    }

    /// <summary>文档键里的类型写法：泛型实参用花括号，引用类型带 @。</summary>
    public static string Of(Type type)
    {
        if (type.IsByRef)
        {
            return Of(type.GetElementType()!) + "@";
        }

        if (type.IsArray)
        {
            return Of(type.GetElementType()!) + "[]";
        }

        if (type.IsGenericParameter)
        {
            string prefix = type.DeclaringMethod is null ? "`" : "``";
            return prefix + type.GenericParameterPosition.ToString(CultureInfo.InvariantCulture);
        }

        if (type.IsGenericType && !type.IsGenericTypeDefinition)
        {
            string definition = Type(type.GetGenericTypeDefinition());
            int tick = definition.IndexOf('`');
            string stem = tick < 0 ? definition : definition.Substring(0, tick);
            return stem + "{" + string.Join(",", type.GetGenericArguments().Select(Of)) + "}";
        }

        return Type(type);
    }

    public static string MethodName(MethodBase method)
    {
        if (method.IsConstructor)
        {
            return "#ctor";
        }

        string name = method.Name;
        if (method is MethodInfo { IsGenericMethodDefinition: true } generic)
        {
            name += "``" + generic.GetGenericArguments().Length.ToString(CultureInfo.InvariantCulture);
        }

        return name;
    }

    public static string Method(MethodBase method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        string arguments = parameters.Length == 0
            ? string.Empty
            : "(" + string.Join(",", parameters.Select(p => Of(p.ParameterType))) + ")";
        return "M:" + Type(method.DeclaringType!) + "." + MethodName(method) + arguments;
    }

    public static string Property(Type declaringType, string name) => "P:" + Type(declaringType) + "." + name;

    public static string Field(Type declaringType, string name) => "F:" + Type(declaringType) + "." + name;
}

/// <summary>把反射类型与值格式化成文档里显示的 C# / JSON 文本。</summary>
internal static class TypeNames
{
    private static readonly NullabilityInfoContext Context = new();

    public static NullabilityInfo? Nullability(MemberInfo member) => member switch
    {
        PropertyInfo property => Create(() => Context.Create(property)),
        FieldInfo field => Create(() => Context.Create(field)),
        _ => null,
    };

    public static NullabilityInfo? Nullability(ParameterInfo parameter) => Create(() => Context.Create(parameter));

    public static string Format(Type type, NullabilityInfo? nullability = null)
    {
        if (type.IsByRef)
        {
            return Format(type.GetElementType()!);
        }

        if (type.IsArray)
        {
            return Format(type.GetElementType()!, nullability?.ElementType) + "[]";
        }

        if (type.IsGenericParameter)
        {
            return type.Name;
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return Format(underlying) + "?";
        }

        string keyword = Keyword(type);
        if (keyword.Length > 0)
        {
            return keyword + (nullability is { ReadState: NullabilityState.Nullable } ? "?" : string.Empty);
        }

        string name = type.IsGenericType ? DocNames.Simple(type) : type.Name;
        if (type.IsGenericType)
        {
            Type[] arguments = type.GetGenericArguments();
            IReadOnlyList<NullabilityInfo> infos = nullability?.GenericTypeArguments ?? [];
            var parts = new List<string>(arguments.Length);
            for (int i = 0; i < arguments.Length; i++)
            {
                parts.Add(Format(arguments[i], i < infos.Count ? infos[i] : null));
            }

            name += "<" + string.Join(", ", parts) + ">";
        }

        return name + (nullability is { ReadState: NullabilityState.Nullable } ? "?" : string.Empty);
    }

    public static string Constraints(Type[] genericArguments)
    {
        var clauses = new List<string>();
        foreach (Type argument in genericArguments)
        {
            var constraints = new List<string>();
            GenericParameterAttributes attributes = argument.GenericParameterAttributes;
            bool valueType = (attributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0;
            if ((attributes & GenericParameterAttributes.ReferenceTypeConstraint) != 0)
            {
                constraints.Add("class");
            }

            if (valueType)
            {
                constraints.Add("struct");
            }

            foreach (Type constraint in argument.GetGenericParameterConstraints())
            {
                if (constraint != typeof(ValueType))
                {
                    constraints.Add(Format(constraint));
                }
            }

            if ((attributes & GenericParameterAttributes.DefaultConstructorConstraint) != 0 && !valueType)
            {
                constraints.Add("new()");
            }

            if (constraints.Count > 0)
            {
                clauses.Add("where " + argument.Name + " : " + string.Join(", ", constraints));
            }
        }

        return clauses.Count == 0 ? string.Empty : " " + string.Join(" ", clauses);
    }

    public static string Parameter(ParameterInfo parameter)
    {
        Type type = parameter.ParameterType;
        string modifier = parameter.IsOut ? "out " : type.IsByRef ? (parameter.IsIn ? "in " : "ref ") : string.Empty;
        if (type.IsByRef)
        {
            type = type.GetElementType()!;
        }

        string text = modifier + Format(type, Nullability(parameter)) + " " + parameter.Name;
        if (parameter.HasDefaultValue)
        {
            text += " = " + Literal(parameter.DefaultValue, type);
        }

        return text;
    }

    /// <summary>C# 字面量。</summary>
    public static string Literal(object? value, Type type)
    {
        if (value is null)
        {
            return type.IsValueType ? "default" : "null";
        }

        if (value is string text)
        {
            return "\"" + text + "\"";
        }

        if (value is bool flag)
        {
            return flag ? "true" : "false";
        }

        if (type.IsEnum)
        {
            return Enum.GetName(type, value) ?? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "default";
        }

        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "default";
    }

    /// <summary>JSON 里会出现的值（内容表默认值列用）。</summary>
    public static string JsonValue(object? value, Type type)
    {
        if (value is null)
        {
            return "null";
        }

        if (value is string text)
        {
            return "\"" + text + "\"";
        }

        if (value is bool flag)
        {
            return flag ? "true" : "false";
        }

        if (type.IsEnum)
        {
            string? name = Enum.GetName(type, value);
            if (name is not null
                && type.GetField(name)?.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name is { } json)
            {
                return "\"" + json + "\"";
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
        }

        if (value is IEnumerable sequence)
        {
            Type element = type.IsArray
                ? type.GetElementType()!
                : type.IsGenericType ? type.GetGenericArguments()[0] : typeof(object);
            var items = new List<string>();
            foreach (object? item in sequence)
            {
                items.Add(JsonValue(item, element));
            }

            return "[" + string.Join(", ", items) + "]";
        }

        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
    }

    private static NullabilityInfo? Create(Func<NullabilityInfo> factory)
    {
        try
        {
            return factory();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Keyword(Type type)
    {
        if (type == typeof(void)) return "void";
        if (type == typeof(bool)) return "bool";
        if (type == typeof(int)) return "int";
        if (type == typeof(long)) return "long";
        if (type == typeof(uint)) return "uint";
        if (type == typeof(ulong)) return "ulong";
        if (type == typeof(short)) return "short";
        if (type == typeof(ushort)) return "ushort";
        if (type == typeof(byte)) return "byte";
        if (type == typeof(sbyte)) return "sbyte";
        if (type == typeof(char)) return "char";
        if (type == typeof(string)) return "string";
        if (type == typeof(object)) return "object";
        if (type == typeof(double)) return "double";
        if (type == typeof(float)) return "float";
        if (type == typeof(decimal)) return "decimal";
        return string.Empty;
    }
}

/// <summary>GitHub 风格的标题锚点。</summary>
internal static class Anchors
{
    public static string Of(string heading)
    {
        var sb = new StringBuilder();
        foreach (char c in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
            {
                sb.Append(c);
            }
            else if (c == ' ')
            {
                sb.Append('-');
            }
        }

        return sb.ToString();
    }
}
