using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DataEditor.Core.Data
{
    /// <summary>写入前备份与回滚；备份目录在 DataEditor/.backups，不放进 data/。</summary>
    public sealed class BackupService
    {
        public BackupService(string backupRoot)
        {
            BackupRoot = backupRoot;
        }

        public string BackupRoot { get; }

        public string CreateBackup(string dataRoot, IEnumerable<string> relativePaths)
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                           "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = Path.Combine(BackupRoot, stamp);
            Directory.CreateDirectory(dir);
            foreach (string relative in relativePaths)
            {
                if (!TryResolve(dataRoot, relative, out string source)
                    || !TryResolve(dir, relative, out string target))
                    continue; // 越界路径直接跳过,绝不备份到 root 之外
                if (!File.Exists(source))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
            }
            return dir;
        }

        public List<string> Restore(string dataRoot, string backupDir, IEnumerable<string> relativePaths)
        {
            var failures = new List<string>();
            if (!Directory.Exists(backupDir))
            {
                failures.Add("备份目录不存在: " + backupDir);
                return failures;
            }
            foreach (string relative in relativePaths)
            {
                try
                {
                    if (!TryResolve(backupDir, relative, out string backup)
                        || !TryResolve(dataRoot, relative, out string target))
                    {
                        failures.Add(relative + ": 路径越界");
                        continue;
                    }
                    if (File.Exists(backup))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(backup, target, overwrite: true);
                    }
                    else if (File.Exists(target))
                    {
                        File.Delete(target);
                    }
                }
                catch (Exception ex)
                {
                    failures.Add(relative + ": " + ex.Message);
                }
            }
            return failures;
        }

        private static bool TryResolve(string root, string relative, out string fullPath)
        {
            string rootFull = Path.GetFullPath(root);
            fullPath = Path.GetFullPath(Path.Combine(rootFull, relative));
            string prefix = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                            + Path.DirectorySeparatorChar;
            return fullPath.Equals(rootFull, StringComparison.OrdinalIgnoreCase)
                   || fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public void Prune(int keep)
        {
            if (!Directory.Exists(BackupRoot))
                return;
            if (keep < 0) keep = 0;
            var dirs = new List<DirectoryInfo>(new DirectoryInfo(BackupRoot).GetDirectories());
            // 目录名以 yyyyMMdd-HHmmss-fff 开头,按名称倒序即按时间倒序;CreationTimeUtc 在部分文件系统不可靠。
            dirs.Sort((a, b) => string.CompareOrdinal(b.Name, a.Name));
            for (int i = keep; i < dirs.Count; i++)
            {
                try { dirs[i].Delete(recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
