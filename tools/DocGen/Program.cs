using System.Text;

namespace Funfun.Sim.DocGen;

/// <summary>
/// 文档生成器入口：从契约工程的源码与 XML 注释生成 docs/reference，
/// 并把手写文档里标记的生成块（索引、计数）替换成最新内容。
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);

        bool check = false;
        bool strict = false;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--strict":
                    strict = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    Console.Error.WriteLine("用法：DocGen [--check] [--strict] [--root <仓库根目录>]");
                    return 2;
            }
        }

        root ??= FindRoot();
        if (root is null)
        {
            Console.Error.WriteLine("找不到仓库根目录（需要包含 src/Funfun.Sim.Abstractions/Funfun.Sim.Abstractions.csproj）。");
            return 2;
        }

        string? xmlPath = FindXmlDoc(root);
        if (xmlPath is null)
        {
            Console.Error.WriteLine("找不到契约工程的 XML 文档文件；请先构建契约工程（GenerateDocumentationFile=true）。");
            return 2;
        }

        var sources = SourceIndex.Scan(Path.Combine(root, "src", "Funfun.Sim.Abstractions"));
        var model = ModelBuilder.Build(typeof(ISimulation).Assembly, sources, xmlPath);
        IReadOnlyList<GeneratedFile> set = DocSet.Render(model);

        int problems = 0;
        foreach (string warning in model.Warnings)
        {
            Console.WriteLine("警告：" + warning);
            problems++;
        }

        if (check)
        {
            problems += DocSet.Check(root, model, set);
            Console.WriteLine(problems == 0 ? "文档与契约一致。" : "文档与契约不一致或存在警告，共 " + problems + " 处。");
            return problems == 0 ? 0 : 1;
        }

        problems += DocSet.Write(root, model, set);
        Console.WriteLine("已生成 " + set.Count + " 个参考文件。");
        Console.WriteLine(model.Summary());
        if (problems > 0)
        {
            Console.WriteLine("有 " + problems + " 处警告。");
        }

        return strict && problems > 0 ? 1 : 0;
    }

    private static string? FindRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            DirectoryInfo? dir = new(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "Funfun.Sim.Abstractions", "Funfun.Sim.Abstractions.csproj")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    private static string? FindXmlDoc(string root)
    {
        string beside = Path.ChangeExtension(typeof(ISimulation).Assembly.Location, ".xml");
        if (File.Exists(beside))
        {
            return beside;
        }

        string bin = Path.Combine(root, "src", "Funfun.Sim.Abstractions", "bin");
        return Directory.Exists(bin)
            ? Directory.EnumerateFiles(bin, "Funfun.Sim.Abstractions.xml", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
    }
}
