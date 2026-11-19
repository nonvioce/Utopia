using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    public sealed partial class ContentStore
    {
        private WatermarkStore _watermarks = WatermarkStore.Load(null);

        private void InitializeWatermarks()
        {
            _watermarks = WatermarkStore.Load(Options.HandleWatermarkPath);
        }

        private void SeedWatermarks()
        {
            if (ReadOnly)
                return;
            foreach (TableData table in _tables.Values)
            {
                if (table.Schema.Handle != HandleKind.None)
                {
                    long max = MaxHandle(table.Rows);
                    _watermarks.Set(HandleKey(table.Schema), max);
                }
                if (table.Schema.Key == "blocks")
                    _watermarks.Set("special:blocks.block_id", MaxSpecial(table.Rows, "block_id"));
                else if (table.Schema.Key == "morality")
                    _watermarks.Set("special:morality.act_type", MaxSpecial(table.Rows, "act_type"));
                else if (table.Schema.Key == "difficulties")
                    _watermarks.Set("special:difficulties.order", MaxSpecial(table.Rows, "order"));
            }
            _watermarks.Save();
        }

        private static long MaxHandle(IEnumerable<RowDocument> rows)
        {
            long max = 0;
            foreach (RowDocument row in rows)
            {
                long? value = row.Node == null ? null : JsonIO.Int64(row.Node, "handle");
                if (value.HasValue && value.Value > max)
                    max = value.Value;
            }
            return max;
        }

        private static long MaxSpecial(IEnumerable<RowDocument> rows, string field)
        {
            long max = 0;
            foreach (RowDocument row in rows)
            {
                long? value = row.Node == null ? null : JsonIO.Int64(row.Node, field);
                if (value.HasValue && value.Value > max)
                    max = value.Value;
            }
            return max;
        }

        private static string HandleKey(TableSchema schema)
        {
            return string.IsNullOrEmpty(schema.HandlePool)
                ? "handle:" + schema.Key
                : "pool:" + schema.HandlePool;
        }

        private long HandleCap(TableSchema schema)
        {
            long cap = schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue;
            if (string.IsNullOrEmpty(schema.HandlePool))
                return cap;
            foreach (TableSchema other in Schema.Tables)
            {
                if (other.Handle != HandleKind.None && other.HandlePool == schema.HandlePool)
                    cap = Math.Min(cap, other.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue);
            }
            return cap;
        }

        /// <summary>取共享池/单表的下一句柄；高水位持久化，删除后不回收。</summary>
        public long? NextHandle(TableData table, bool reserve = true)
        {
            if (table.Schema.Handle == HandleKind.None)
                return null;
            string key = HandleKey(table.Schema);
            long next = Math.Max(_watermarks.Get(key), MaxHandle(table.Rows)) + 1;
            if (next > HandleCap(table.Schema))
                return null;
            if (reserve && !ReadOnly)
                _watermarks.Set(key, next);
            return next;
        }

        private void AssignSpecialIds(TableSchema schema, TableData table, JsonObject obj)
        {
            if (schema.Key == "blocks")
                AssignSpecial(table, obj, "block_id", "special:blocks.block_id");
            else if (schema.Key == "morality")
                AssignSpecial(table, obj, "act_type", "special:morality.act_type");
            else if (schema.Key == "difficulties")
                AssignSpecial(table, obj, "order", "special:difficulties.order");
        }

        private void AssignSpecial(TableData table, JsonObject obj, string field, string key)
        {
            long next = Math.Max(_watermarks.Get(key), MaxSpecial(table.Rows, field)) + 1;
            long cap = field == "block_id" ? ushort.MaxValue : int.MaxValue;
            if (next > cap)
                throw new InvalidOperationException(field + " 已耗尽");
            obj[field] = next;
            _watermarks.Set(key, next);
        }

        /// <summary>重建 block_id 索引（创建/删除/更新/导入后调用）。</summary>
        public void RebuildBlockIds()
        {
            _blockIds.Clear();
            if (!_tables.TryGetValue("blocks", out TableData? blocks))
                return;
            foreach (RowDocument row in blocks.Rows)
            {
                long? blockId = row.Node == null ? null : JsonIO.Int64(row.Node, "block_id");
                if (blockId.HasValue && blockId.Value > 0 && blockId.Value <= int.MaxValue)
                    _blockIds.Add((int)blockId.Value);
            }
        }

        public static string MakeRowKey(JsonObject obj, string identityField, string fallback)
        {
            if (!obj.TryGetPropertyValue(identityField, out JsonNode? node) || node == null)
                return fallback;
            if (node is JsonValue value)
            {
                if (value.TryGetValue(out string? text) && !string.IsNullOrEmpty(text))
                    return text!;
                if (value.TryGetValue(out long number))
                    return identityField + ":" + number;
                if (value.TryGetValue(out int intValue))
                    return identityField + ":" + intValue;
            }
            return fallback;
        }
    }
}
