using System;
using System.IO;

namespace DataEditor.App.Services
{
    /// <summary>从任意启动目录定位 Utopia/data 与 schema/tables.json。</summary>
    public static class AppPaths
    {
        public static string FindDataRoot(string? explicitPath)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
                return Path.GetFullPath(explicitPath!);
            string? env = Environment.GetEnvironmentVariable("UTOPIA_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(env))
                return Path.GetFullPath(env!);
            string? root = FindUtopiaRootFrom(Environment.CurrentDirectory) ?? FindUtopiaRoot();
            if (root == null)
                throw new DirectoryNotFoundException("找不到 Utopia/data；请用 --data 指定数据目录。");
            return Path.Combine(root, "data");
        }

        public static string FindSchemaPath(string? explicitPath, string dataRoot)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
                return Path.GetFullPath(explicitPath!);
            string? root = FindUtopiaRootFrom(dataRoot) ?? FindUtopiaRoot();
            if (root != null)
            {
                string candidate = Path.Combine(root, "tools", "DataEditor", "schema", "tables.json");
                if (File.Exists(candidate))
                    return candidate;
            }
            string sibling = Path.GetFullPath(Path.Combine(dataRoot, "..", "tools", "DataEditor", "schema", "tables.json"));
            if (File.Exists(sibling))
                return sibling;
            throw new FileNotFoundException("找不到 schema/tables.json；请用 --schema 指定。");
        }

        public static string? FindUtopiaRoot()
        {
            return FindUtopiaRootFrom(AppContext.BaseDirectory);
        }

        private static string? FindUtopiaRootFrom(string start)
        {
            var dir = new DirectoryInfo(Path.GetFullPath(start));
            if (File.Exists(Path.Combine(dir.FullName, "data", "items", "acorn.json")))
                return dir.FullName;
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "data", "items")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "tools", "DataEditor")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }
    }
}
