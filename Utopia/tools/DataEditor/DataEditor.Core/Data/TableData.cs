using System;
using System.Collections.Generic;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    /// <summary>一张表的全部行与容器（聚合/数组根）。</summary>
    public sealed class TableData
    {
        public TableData(TableSchema schema)
        {
            Schema = schema;
        }

        public TableSchema Schema { get; }
        public List<RowDocument> Rows { get; } = new List<RowDocument>();
        public RowDocument? Container { get; internal set; }

        private readonly Dictionary<string, RowDocument> _byKey =
            new Dictionary<string, RowDocument>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, RowDocument> ByRowKey => _byKey;

        public void Add(RowDocument row)
        {
            if (_byKey.ContainsKey(row.RowKey))
                throw new InvalidOperationException($"行键重复: {Schema.Key}/{row.RowKey}");
            Rows.Add(row);
            _byKey[row.RowKey] = row;
        }

        public void ClearRows()
        {
            Rows.Clear();
            _byKey.Clear();
        }

        public void Remove(RowDocument row)
        {
            Rows.Remove(row);
            _byKey.Remove(row.RowKey);
        }

        public RowDocument? Find(string rowKey)
        {
            if (_byKey.TryGetValue(rowKey, out RowDocument? row))
                return row;
            if (rowKey == "__root__" && Container != null)
                return Container;
            return null;
        }

        public IEnumerable<RowDocument> AllDocuments()
        {
            if (Container != null)
                yield return Container;
            foreach (RowDocument row in Rows)
                yield return row;
        }
    }
}
