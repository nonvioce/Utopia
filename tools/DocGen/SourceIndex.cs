using System.Text.RegularExpressions;

namespace Funfun.Sim.DocGen;

internal sealed record SourceLocation(string File, int Line);

/// <summary>契约源码的声明位置索引：类型 → 源文件与行号，带键组件的 Key 表达式。</summary>
internal sealed class SourceIndex
{
    private static readonly Regex Declaration = new(
        @"^\s*public\s+(?:(?:sealed|abstract|static|readonly|partial|unsafe|new)\s+)*(?:record\s+struct|record|class|struct|interface|enum)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex KeyPattern = new(
        @"^\s*public\s+int\s+Key\s*=>\s*(?<expr>[^;]+);",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, SourceLocation> _locations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _keyExpressions = new(StringComparer.Ordinal);

    public static SourceIndex Scan(string directory)
    {
        var index = new SourceIndex();
        foreach (string path in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal))
        {
            string file = Path.GetFileName(path);
            string? current = null;
            int lineNumber = 0;
            foreach (string line in File.ReadLines(path))
            {
                lineNumber++;
                if (Declaration.Match(line) is { Success: true } declaration)
                {
                    current = declaration.Groups["name"].Value;
                    if (!index._locations.ContainsKey(current))
                    {
                        index._locations.Add(current, new SourceLocation(file, lineNumber));
                    }

                    continue;
                }

                if (current is not null && KeyPattern.Match(line) is { Success: true } key)
                {
                    index._keyExpressions[current] = key.Groups["expr"].Value.Trim();
                }
            }
        }

        return index;
    }

    public SourceLocation? Find(string typeName) =>
        _locations.TryGetValue(typeName, out SourceLocation? location) ? location : null;

    public string? KeyExpression(string typeName) =>
        _keyExpressions.TryGetValue(typeName, out string? expression) ? expression : null;
}
