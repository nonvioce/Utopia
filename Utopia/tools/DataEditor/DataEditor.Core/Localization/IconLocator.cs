using System;
using System.IO;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Localization
{
    /// <summary>按 Schema 的 iconPattern 解析图标路径；不存在返回 null。</summary>
    public static class IconLocator
    {
        public static string? Resolve(string dataRoot, TableSchema table, RowDocument row)
        {
            if (string.IsNullOrWhiteSpace(table.IconPattern) || row.Node == null)
                return null;
            string? id = JsonIO.String(row.Node, "id");
            if (string.IsNullOrEmpty(id))
                return null;
            string suffix = JsonIO.IdSuffix(id, table.IdPrefix);
            string relative = table.IconPattern!
                .Replace("{idSuffix}", suffix, StringComparison.Ordinal)
                .Replace("{id}", id!, StringComparison.Ordinal);
            if (string.IsNullOrWhiteSpace(relative) || relative.StartsWith("{", StringComparison.Ordinal))
                return null;
            string assetsRoot = Path.GetFullPath(Path.Combine(dataRoot, ".."));
            string path = Path.GetFullPath(Path.Combine(assetsRoot, relative));
            return File.Exists(path) ? path : null;
        }
    }
}
