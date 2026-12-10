using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Funfun.Sim.DocGen;

/// <summary>
/// 编译器生成的 XML 文档注释：按成员键查询，并把注释内容转换成 Markdown。
/// </summary>
internal sealed class XmlDoc
{
    private static readonly Regex HorizontalSpaces = new(@"[ \t]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>BCL 基础类型在文档里写 C# 关键字（`long` 而不是 `Int64`）。</summary>
    private static readonly Dictionary<string, string> Keywords = new(StringComparer.Ordinal)
    {
        ["System.Boolean"] = "bool",
        ["System.Byte"] = "byte",
        ["System.SByte"] = "sbyte",
        ["System.Int16"] = "short",
        ["System.UInt16"] = "ushort",
        ["System.Int32"] = "int",
        ["System.UInt32"] = "uint",
        ["System.Int64"] = "long",
        ["System.UInt64"] = "ulong",
        ["System.Single"] = "float",
        ["System.Double"] = "double",
        ["System.Decimal"] = "decimal",
        ["System.Char"] = "char",
        ["System.String"] = "string",
        ["System.Object"] = "object",
        ["System.Void"] = "void",
    };

    private readonly Dictionary<string, XElement> _members = new(StringComparer.Ordinal);
    private readonly List<string> _keys = [];
    private Func<string, (string Display, string File, string Anchor)?>? _resolver;

    private XmlDoc()
    {
    }

    /// <summary>正在渲染的文件（相对 docs 目录）；为 null 时引用只输出为代码文本，不生成链接。</summary>
    public string? CurrentFile { get; set; }

    public static XmlDoc Load(string path)
    {
        var doc = new XmlDoc();
        XElement root = XDocument.Load(path).Root ?? throw new InvalidDataException("XML 文档没有根元素：" + path);
        foreach (XElement member in root.Element("members")?.Elements("member") ?? Enumerable.Empty<XElement>())
        {
            string? name = member.Attribute("name")?.Value;
            if (name is not null && !doc._members.ContainsKey(name))
            {
                doc._members.Add(name, member);
                doc._keys.Add(name);
            }
        }

        return doc;
    }

    public void SetTypeResolver(Func<string, (string Display, string File, string Anchor)?> resolver) => _resolver = resolver;

    public XElement? Find(string key) => _members.TryGetValue(key, out XElement? element) ? element : null;

    /// <summary>查方法的文档；精确键找不到时按「同名且参数个数相同」兜底。</summary>
    public XElement? FindMethod(MethodBase method)
    {
        if (_members.TryGetValue(DocNames.Method(method), out XElement? exact))
        {
            return exact;
        }

        string prefix = "M:" + DocNames.Type(method.DeclaringType!) + "." + DocNames.MethodName(method) + "(";
        int count = method.GetParameters().Length;
        foreach (string key in _keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal)
                && key.EndsWith(')')
                && CountParameters(key, prefix.Length) == count)
            {
                return _members[key];
            }
        }

        return null;
    }

    /// <summary>该成员的文档是否只有 &lt;inheritdoc /&gt;（样板成员，文档里不列）。</summary>
    public bool IsInheritOnly(string key)
    {
        XElement? element = Find(key);
        return element is not null
            && element.Element("inheritdoc") is not null
            && element.Element("summary") is null
            && element.Element("returns") is null
            && !element.Elements("param").Any();
    }

    public string Summary(string key) => Block(Find(key)?.Element("summary"));

    public string Remarks(string key) => Block(Find(key)?.Element("remarks"));

    public string Param(string key, string name) =>
        Block(Find(key)?.Elements("param").FirstOrDefault(e => e.Attribute("name")?.Value == name));

    /// <summary>某个文档元素里全部 &lt;see cref="…"/&gt; 的 cref。</summary>
    public IReadOnlyList<string> Crefs(string key, string elementName)
    {
        XElement? element = Find(key)?.Element(elementName);
        if (element is null)
        {
            return [];
        }

        var crefs = new List<string>();
        foreach (XElement see in element.Descendants("see"))
        {
            if (see.Attribute("cref")?.Value is { } cref)
            {
                crefs.Add(cref);
            }
        }

        return crefs;
    }

    /// <summary>把一个文档元素的内容渲染成 Markdown 块（保留源码里的换行）。</summary>
    public string Block(XElement? element)
    {
        if (element is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        AppendNodes(element.Nodes(), sb);
        return Normalize(sb.ToString());
    }

    /// <summary>把块压成一行（表格单元用）。</summary>
    public static string Inline(string block) => Whitespace.Replace(block, " ").Trim();

    /// <summary>引用的短显示名：`T:System.ArgumentNullException` → `ArgumentNullException`。</summary>
    public static string ShortCref(string? cref)
    {
        if (string.IsNullOrEmpty(cref))
        {
            return string.Empty;
        }

        string rest = cref.Length > 2 && cref[1] == ':' ? cref.Substring(2) : cref;
        int paren = rest.IndexOf('(');
        if (paren >= 0)
        {
            rest = rest.Substring(0, paren);
        }

        if (Keywords.TryGetValue(rest, out string? keyword))
        {
            return keyword;
        }

        int dot = rest.LastIndexOf('.');
        return StripArity(dot < 0 ? rest : rest.Substring(dot + 1));
    }

    private static string StripArity(string name)
    {
        int tick = name.IndexOf('`');
        return tick < 0 ? name : name.Substring(0, tick);
    }

    private static int CountParameters(string key, int start)
    {
        if (start < key.Length && key[start] == ')')
        {
            return 0;
        }

        int depth = 0;
        int count = 0;
        for (int i = start; i < key.Length - 1; i++)
        {
            char c = key[i];
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                count++;
            }
        }

        return count + 1;
    }

    private static string Normalize(string text)
    {
        var sb = new StringBuilder();
        bool pendingBlank = false;
        foreach (string line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                pendingBlank = sb.Length > 0;
                continue;
            }

            if (pendingBlank)
            {
                sb.Append('\n');
                pendingBlank = false;
            }

            sb.Append(trimmed).Append('\n');
        }

        return sb.ToString().Trim('\n');
    }

    private void AppendNodes(IEnumerable<XNode> nodes, StringBuilder sb)
    {
        foreach (XNode node in nodes)
        {
            if (node is XText text)
            {
                sb.Append(HorizontalSpaces.Replace(text.Value, " "));
                continue;
            }

            if (node is not XElement element)
            {
                continue;
            }

            switch (element.Name.LocalName)
            {
                case "para":
                    sb.Append("\n\n");
                    AppendNodes(element.Nodes(), sb);
                    sb.Append("\n\n");
                    break;
                case "code":
                    sb.Append("\n```").Append(element.Attribute("lang")?.Value ?? "text").Append('\n')
                        .Append(element.Value.TrimEnd()).Append("\n```\n");
                    break;
                case "list":
                    sb.Append('\n');
                    foreach (XElement item in element.Elements("item"))
                    {
                        var inner = new StringBuilder();
                        AppendNodes((item.Element("description") ?? item).Nodes(), inner);
                        sb.Append("- ").Append(Inline(inner.ToString())).Append('\n');
                    }

                    break;
                case "see":
                case "seealso":
                    sb.Append(Reference(element));
                    break;
                case "paramref":
                case "typeparamref":
                    sb.Append('`').Append(element.Attribute("name")?.Value ?? string.Empty).Append('`');
                    break;
                case "c":
                    sb.Append('`').Append(element.Value).Append('`');
                    break;
                case "b":
                case "strong":
                    sb.Append("**").Append(Inline(Flatten(element))).Append("**");
                    break;
                case "i":
                case "em":
                    sb.Append('*').Append(Inline(Flatten(element))).Append('*');
                    break;
                case "br":
                    sb.Append('\n');
                    break;
                default:
                    AppendNodes(element.Nodes(), sb);
                    break;
            }
        }
    }

    private string Flatten(XElement element)
    {
        var sb = new StringBuilder();
        AppendNodes(element.Nodes(), sb);
        return sb.ToString();
    }

    private string Reference(XElement element)
    {
        if (element.Attribute("cref")?.Value is { } cref)
        {
            return FormatCref(cref);
        }

        if (element.Attribute("langword")?.Value is { } langword)
        {
            return "`" + langword + "`";
        }

        if (element.Attribute("href")?.Value is { } href)
        {
            string label = element.Value.Length > 0 ? element.Value : href;
            return "[" + label + "](" + href + ")";
        }

        return "`" + element.Value + "`";
    }

    private string FormatCref(string cref)
    {
        if (cref.Length < 2 || cref[1] != ':')
        {
            return "`" + cref + "`";
        }

        char kind = cref[0];
        string rest = cref.Substring(2);
        int paren = rest.IndexOf('(');
        string head = paren < 0 ? rest : rest.Substring(0, paren);
        int dot = head.LastIndexOf('.');
        string typeName = dot < 0 ? string.Empty : head.Substring(0, dot);
        string member = dot < 0 ? head : head.Substring(dot + 1);

        switch (kind)
        {
            case 'T':
                return TypeRef(head, null);
            case 'M':
            case 'P':
            case 'F':
            case 'E':
                string display = member == "#ctor"
                    ? "new " + ShortCref(typeName) + "(…)"
                    : ShortCref(typeName) + "." + StripArity(member);
                return TypeRef(typeName, display);
            default:
                return "`" + rest + "`";
        }
    }

    private string TypeRef(string typeFullName, string? memberDisplay)
    {
        if (_resolver?.Invoke(typeFullName) is not { } target)
        {
            return "`" + (memberDisplay ?? ShortCref(typeFullName)) + "`";
        }

        string display = memberDisplay ?? target.Display;
        if (CurrentFile is null)
        {
            return "`" + display + "`";
        }

        string path = CurrentFile.StartsWith("reference/", StringComparison.Ordinal) ? target.File : "reference/" + target.File;
        return "[`" + display + "`](" + path + "#" + target.Anchor + ")";
    }
}
