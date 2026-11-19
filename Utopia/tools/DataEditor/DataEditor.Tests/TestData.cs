using System;
using System.IO;
using DataEditor.Core.Data;

namespace DataEditor.Tests
{
    /// <summary>每个测试一份临时 data 副本，绝不动仓库 data/。</summary>
    internal sealed class TestData : IDisposable
    {
        public TestData()
        {
            Root = Path.Combine(Path.GetTempPath(), "UtopiaDataEditorTests", Guid.NewGuid().ToString("N"));
            DataRoot = Path.Combine(Root, "data");
            CopyDirectory(TestPaths.DataRoot, DataRoot);
            Options = ContentStoreOptions.Create(DataRoot, TestPaths.SchemaPath, readOnly: false);
            Options.BackupRoot = Path.Combine(Root, "backups");
            Options.LocalizationRoot = Path.Combine(TestPaths.UtopiaRoot, "assets", "lang");
            Options.HandleWatermarkPath = Path.Combine(Root, "watermarks.json");
            // 逐用例 CRUD 只验 Schema/写入管线；全库 SimCore 校验由 StoreTests 单独覆盖。
            Options.SkipSimValidation = true;
        }

        public string Root { get; }
        public string DataRoot { get; }
        public ContentStoreOptions Options { get; }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                string destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                    Directory.Delete(Root, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
