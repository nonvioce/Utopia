using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataEditor.Core.Data
{
    public sealed class FileWrite
    {
        public FileWrite(string relativePath, string content)
        {
            RelativePath = relativePath;
            Content = content;
        }

        public string RelativePath { get; }
        public string Content { get; }
    }

    /// <summary>同目录临时文件 + File.Move 原子替换；失败时按备份回滚。</summary>
    public static class AtomicWriter
    {
        public static string Apply(string dataRoot, IReadOnlyList<FileWrite> writes,
            IReadOnlyList<string> deletes, BackupService backups)
        {
            var affected = new List<string>();
            foreach (FileWrite write in writes)
                affected.Add(write.RelativePath);
            foreach (string delete in deletes)
                affected.Add(delete);

            string backupDir = backups.CreateBackup(dataRoot, affected);
            var temps = new List<string>();
            try
            {
                foreach (FileWrite write in writes)
                {
                    string target = Path.Combine(dataRoot, write.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string temp = target + ".tmp-" + Guid.NewGuid().ToString("N");
                    File.WriteAllText(temp, write.Content, new UTF8Encoding(false));
                    temps.Add(temp);
                    File.Move(temp, target, overwrite: true);
                }
                foreach (string relative in deletes)
                {
                    string target = Path.Combine(dataRoot, relative);
                    if (File.Exists(target))
                        File.Delete(target);
                }
            }
            catch (Exception original)
            {
                foreach (string temp in temps)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (Exception) { } // 清理尽力而为,不能因删除失败跳过回滚
                }
                List<string> failures = backups.Restore(dataRoot, backupDir, affected);
                if (failures.Count > 0)
                    throw new IOException("写入失败且部分文件回滚失败: " + string.Join("; ", failures), original);
                throw;
            }
            backups.Prune(50);
            return backupDir;
        }
    }
}
