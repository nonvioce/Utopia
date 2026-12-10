using System.Text;

namespace Funfun.Sim.DocGen;

internal sealed record GeneratedFile(string Path, string Content);

internal sealed record Injection(string Path, string Marker, string Content);

/// <summary>生成文件的清单，以及写盘与过期校验。</summary>
internal static class DocSet
{
    public static IReadOnlyList<GeneratedFile> Render(Model model)
    {
        var files = new List<GeneratedFile>();
        Add(files, model, "docs/reference/api.md", "reference/api.md", Renderers.RenderApi);
        Add(files, model, "docs/reference/commands.md", "reference/commands.md", Renderers.RenderCommands);
        Add(files, model, "docs/reference/events.md", "reference/events.md", Renderers.RenderEvents);
        Add(files, model, "docs/reference/state.md", "reference/state.md", Renderers.RenderState);
        Add(files, model, "docs/reference/content.md", "reference/content.md", Renderers.RenderContent);
        return files;
    }

    /// <summary>写盘；返回没能注入的块数（目标文件或标记缺失）。</summary>
    public static int Write(string root, Model model, IReadOnlyList<GeneratedFile> files)
    {
        foreach (GeneratedFile file in files)
        {
            string path = Resolve(root, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Content, new UTF8Encoding(false));
        }

        int skipped = 0;
        foreach (Injection injection in Injections(model))
        {
            string path = Resolve(root, injection.Path);
            if (!File.Exists(path))
            {
                Console.WriteLine("警告：缺少 " + injection.Path + "，未注入 " + injection.Marker);
                skipped++;
                continue;
            }

            if (TryReplace(File.ReadAllText(path), injection.Marker, injection.Content, out string updated))
            {
                File.WriteAllText(path, updated, new UTF8Encoding(false));
            }
            else
            {
                Console.WriteLine("警告：" + injection.Path + " 里没有标记 docgen:" + injection.Marker);
                skipped++;
            }
        }

        return skipped;
    }

    /// <summary>校验磁盘上的文档是否与契约一致；返回不一致的处数。</summary>
    public static int Check(string root, Model model, IReadOnlyList<GeneratedFile> files)
    {
        int problems = 0;
        foreach (GeneratedFile file in files)
        {
            string path = Resolve(root, file.Path);
            if (!File.Exists(path))
            {
                Console.WriteLine("缺失：" + file.Path);
                problems++;
            }
            else if (!string.Equals(File.ReadAllText(path), file.Content, StringComparison.Ordinal))
            {
                Console.WriteLine("已过期：" + file.Path);
                problems++;
            }
        }

        foreach (Injection injection in Injections(model))
        {
            string path = Resolve(root, injection.Path);
            if (!File.Exists(path) || !TryExtract(File.ReadAllText(path), injection.Marker, out string current))
            {
                Console.WriteLine("缺少标记 docgen:" + injection.Marker + "（" + injection.Path + "）");
                problems++;
            }
            else if (!string.Equals(current, injection.Content.Trim('\n'), StringComparison.Ordinal))
            {
                Console.WriteLine("已过期：docgen:" + injection.Marker + "（" + injection.Path + "）");
                problems++;
            }
        }

        return problems;
    }

    private static IReadOnlyList<Injection> Injections(Model model)
    {
        model.Xml.CurrentFile = null;
        return
        [
            new Injection("README.md", "counts", Renderers.Counts(model)),
            new Injection("docs/03-命令目录.md", "commands-index", Renderers.CommandsIndex(model)),
            new Injection("docs/04-事件目录.md", "events-index", Renderers.EventsIndex(model)),
            new Injection("docs/05-状态模型.md", "components-index", Renderers.ComponentsIndex(model)),
            new Injection("docs/06-数据格式.md", "content-files", Renderers.ContentFilesTable(model)),
        ];
    }

    private static void Add(List<GeneratedFile> files, Model model, string path, string docsRelative, Func<Model, string> render)
    {
        model.Xml.CurrentFile = docsRelative;
        files.Add(new GeneratedFile(path, render(model)));
    }

    private static string Resolve(string root, string relative) =>
        Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static bool TryExtract(string text, string marker, out string content)
    {
        string open = Open(marker);
        string close = Close(marker);
        int start = text.IndexOf(open, StringComparison.Ordinal);
        int end = text.IndexOf(close, StringComparison.Ordinal);
        if (start < 0 || end < 0 || end < start + open.Length)
        {
            content = string.Empty;
            return false;
        }

        content = text.Substring(start + open.Length, end - start - open.Length).Trim('\n');
        return true;
    }

    private static bool TryReplace(string text, string marker, string content, out string updated)
    {
        if (!TryExtract(text, marker, out string _))
        {
            updated = text;
            return false;
        }

        string open = Open(marker);
        int start = text.IndexOf(open, StringComparison.Ordinal);
        int end = text.IndexOf(Close(marker), StringComparison.Ordinal);
        updated = text.Substring(0, start + open.Length) + "\n" + content.Trim('\n') + "\n" + text.Substring(end);
        return true;
    }

    private static string Open(string marker) => "<!-- docgen:" + marker + " -->";

    private static string Close(string marker) => "<!-- /docgen:" + marker + " -->";
}
