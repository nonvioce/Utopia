using System;
using System.Collections.Generic;

namespace DataEditor.Core.Schema
{
    /// <summary>schema/tables.json 的内存模型；GUI 与 MCP 共用。</summary>
    public sealed class SchemaDocument
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, List<string>> Enums { get; set; } =
            new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public List<TableSchema> Tables { get; set; } = new List<TableSchema>();

        private Dictionary<string, TableSchema>? _byKey;

        public IReadOnlyDictionary<string, TableSchema> ByKey
        {
            get
            {
                if (_byKey == null)
                {
                    _byKey = new Dictionary<string, TableSchema>(StringComparer.Ordinal);
                    foreach (TableSchema table in Tables)
                        _byKey[table.Key] = table;
                }
                return _byKey;
            }
        }

        public TableSchema? Table(string key)
        {
            return ByKey.TryGetValue(key, out TableSchema? table) ? table : null;
        }

        public IReadOnlyList<string> EnumValues(string? enumRef)
        {
            if (string.IsNullOrEmpty(enumRef))
                return Array.Empty<string>();
            return Enums.TryGetValue(enumRef, out List<string>? values)
                ? values
                : Array.Empty<string>();
        }

        public void InvalidateIndex()
        {
            _byKey = null;
        }
    }
}
