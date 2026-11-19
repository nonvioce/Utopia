using System;
using System.Collections.Generic;
using DataEditor.Core.Schema;

namespace DataEditor.Core.Data
{
    /// <summary>句柄校验：共享池、重复/越界、空洞区间压缩。</summary>
    public static class HandleAllocator
    {
        public static long? NextHandle(TableData table)
        {
            if (table.Schema.Handle == HandleKind.None)
                return null;
            long max = 0;
            foreach (RowDocument row in table.Rows)
            {
                long? handle = row.Node == null ? null : JsonIO.Int64(row.Node, "handle");
                if (handle.HasValue && handle.Value > max)
                    max = handle.Value;
            }
            long next = max + 1;
            long cap = table.Schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue;
            return next <= cap ? next : null;
        }

        public static List<string> ValidateHandles(IReadOnlyList<(RowDocument Row, string Table)> rows,
            long cap, string label)
        {
            var problems = new List<string>();
            var seen = new Dictionary<long, string>();
            var sorted = new List<long>();
            foreach ((RowDocument row, string table) in rows)
            {
                long? handle = row.Node == null ? null : JsonIO.Int64(row.Node, "handle");
                if (!handle.HasValue)
                {
                    problems.Add($"{table}/{row.RowKey}: 缺少 handle");
                    continue;
                }
                long value = handle.Value;
                if (value < 1 || value > cap)
                {
                    problems.Add($"{table}/{row.RowKey}: handle {value} 超出 1..{cap}");
                    continue;
                }
                if (seen.TryGetValue(value, out string? other))
                    problems.Add($"{table}/{row.RowKey}: handle {value} 与 {other} 重复");
                else
                    seen[value] = table + "/" + row.RowKey;
                sorted.Add(value);
            }
            sorted.Sort();
            var ranges = new List<string>();
            long expected = 1;
            int omitted = 0;
            foreach (long value in sorted)
            {
                if (value > expected)
                {
                    string range = value == expected + 1
                        ? expected.ToString()
                        : expected + "-" + (value - 1);
                    if (ranges.Count < 8)
                        ranges.Add(range);
                    else
                        omitted++;
                }
                expected = Math.Max(expected, value + 1);
            }
            if (ranges.Count > 0)
            {
                string text = $"句柄池 {label} 存在空洞: {string.Join(", ", ranges)}";
                if (omitted > 0)
                    text += $" 等 {omitted} 段";
                problems.Add(text);
            }
            return problems;
        }

        /// <summary>保留旧签名，供测试/单表检查；空洞仍压缩。</summary>
        public static List<string> ValidateContinuity(TableData table)
        {
            if (table.Schema.Handle == HandleKind.None)
                return new List<string>();
            var rows = new List<(RowDocument, string)>();
            foreach (RowDocument row in table.Rows)
                rows.Add((row, table.Schema.Key));
            long cap = table.Schema.Handle == HandleKind.UShort ? ushort.MaxValue : uint.MaxValue;
            return ValidateHandles(rows, cap, table.Schema.HandlePool ?? table.Schema.Key);
        }
    }
}
