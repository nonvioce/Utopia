using System.Text;

namespace Funfun.Sim.DocGen;

/// <summary>按块拼装 Markdown 的小工具：块之间恰好一个空行，表格单元压成一行。</summary>
internal sealed class MarkdownBuilder
{
    private readonly StringBuilder _sb = new();

    public void Line(string text)
    {
        _sb.Append(text).Append('\n');
    }

    public void Blank() => EnsureBlank();

    public void Heading(int level, string text)
    {
        EnsureBlank();
        _sb.Append('#', level).Append(' ').Append(text).Append('\n');
    }

    public void Paragraph(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        EnsureBlank();
        _sb.Append(text).Append('\n');
    }

    public void Code(string code, string language = "csharp")
    {
        EnsureBlank();
        _sb.Append("```").Append(language).Append('\n').Append(code.TrimEnd('\n')).Append("\n```\n");
    }

    public void Table(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        EnsureBlank();
        _sb.Append("| ").Append(string.Join(" | ", headers.Select(Cell))).Append(" |\n");
        _sb.Append('|');
        foreach (string _ in headers)
        {
            _sb.Append("---|");
        }

        _sb.Append('\n');
        foreach (IReadOnlyList<string> row in rows)
        {
            _sb.Append("| ").Append(string.Join(" | ", row.Select(Cell))).Append(" |\n");
        }
    }

    /// <summary>表格单元：压成一行并转义竖线。</summary>
    public static string Cell(string text) => XmlDoc.Inline(text).Replace("|", "\\|", StringComparison.Ordinal);

    public override string ToString()
    {
        string text = _sb.ToString().TrimEnd('\n');
        return text.Length == 0 ? string.Empty : text + "\n";
    }

    private void EnsureBlank()
    {
        if (_sb.Length == 0)
        {
            return;
        }

        if (_sb[^1] != '\n')
        {
            _sb.Append('\n');
        }

        if (_sb.Length < 2 || _sb[^2] != '\n')
        {
            _sb.Append('\n');
        }
    }
}
