using System;
using System.IO;
using DataEditor.Core.Data;

namespace DataEditor.Tests
{
    internal static class TestPaths
    {
        public static string UtopiaRoot { get; } = FindUtopiaRoot();
        public static string DataRoot => Path.Combine(UtopiaRoot, "data");
        public static string SchemaPath => Path.Combine(UtopiaRoot, "tools", "DataEditor", "schema", "tables.json");

        public static ContentStoreOptions Options(bool readOnly = true)
        {
            ContentStoreOptions options = ContentStoreOptions.Create(DataRoot, SchemaPath, readOnly);
            options.BackupRoot = Path.Combine(Path.GetTempPath(), "UtopiaDataEditorTests", "backups");
            options.LocalizationRoot = Path.Combine(UtopiaRoot, "assets", "lang");
            return options;
        }

        private static string FindUtopiaRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "data", "items")) &&
                    File.Exists(Path.Combine(dir.FullName, "tools", "DataEditor", "schema", "tables.json")))
                    return dir.FullName;
                string nested = Path.Combine(dir.FullName, "Utopia");
                if (Directory.Exists(Path.Combine(nested, "data", "items")) &&
                    File.Exists(Path.Combine(nested, "tools", "DataEditor", "schema", "tables.json")))
                    return nested;
                dir = dir.Parent;
            }
            throw new InvalidOperationException("找不到 Utopia 根目录: " + AppContext.BaseDirectory);
        }
    }
}
