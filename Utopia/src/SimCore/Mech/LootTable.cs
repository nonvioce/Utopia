using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>单条掉落结果(03 §3.12 补充定义)。</summary>
    public readonly struct LootEntryResult
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Count;

        public LootEntryResult(ushort itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>
    /// LootTable:加权掉落抽取(03 §3.12)——稀有权重 luck 加成、数量区间、条件、嵌套表。
    ///
    /// <para><b>算法</b>:条目按表数组行序遍历;有效权重 = RoundHalfUp(weight × (Rare ? 1+luck : 1),
    /// luck 入参 clamp ≥ 0),long 累加;total=0 返回 0;一次 NextInt(0,total) 后同一行序累减定位;
    /// 数量 NextInt(CountMin, CountMax+1)。</para>
    ///
    /// <para><b>嵌套表</b>:深度优先展开,深度 ≤ 3(ContentDB 校验无环),共享同一 rng 顺序消耗;
    /// 输出上限 64,溢出截断 + 日志。</para>
    ///
    /// <para><b>M0 简化</b>:条件(等级/群系/任务标记)不参与过滤(LootContext M1 随任务系统);
    /// 本模块只产 itemId+count,归属/入包由 ItemCore 处理,结果经 TickArena 作为 0x12B 载荷。</para>
    /// </summary>
    public static class LootTable
    {
        /// <summary>嵌套深度上限(03 §3.12)。</summary>
        public const int MaxNesting = 3;

        /// <summary>单次 Roll 输出上限(03 §3.12)。</summary>
        public const int MaxOutput = 64;

        /// <summary>
        /// 按表抽取一次,结果写入 outResults(截断即止),返回写入数。
        /// 抽取序 = 条目行序 → 嵌套深度优先,随机消耗顺序固定。
        /// </summary>
        public static int Roll(ref RngStream rng, Fp32 luck, Fp32 dropRate, in LootTableDto table, in IContent content, Span<LootEntryResult> outResults)
        {
            int written = 0;
            RollTable(ref rng, luck, table, in content, outResults, ref written, 0);
            // drop_rate:额外掉落概率(每次 Roll 最多多滚一整份);0 = 不消耗 rng,旧内容基线不变
            if (written > 0 && dropRate.Raw > 0)
            {
                Fp32 chance = Fp32.Clamp(dropRate, Fp32.Zero, Fp32.FromInt(4));
                if (rng.NextInt(0, Fp32.OneRaw) < chance.Raw)
                    RollTable(ref rng, luck, table, in content, outResults, ref written, 0);
            }
            return written;
        }

        private static void RollTable(ref RngStream rng, Fp32 luck, in LootTableDto table, in IContent content,
            Span<LootEntryResult> outResults, ref int written, int depth)
        {
            if (depth > MaxNesting)
            {
                SimLog.Warn($"LootTable 嵌套深度超限(>{MaxNesting}),表 {table.Id} 截断");
                return;
            }

            // 1. 有效权重(行序累加)
            Fp32 luckClamped = luck.Raw < 0 ? Fp32.Zero : luck;
            long total = 0;
            for (int i = 0; i < table.Entries.Length; i++)
            {
                LootEntrySpec e = table.Entries[i];
                if (e.Weight <= 0) continue;
                Fp32 effective = Fp32.FromInt(e.Weight) * (e.Rare ? Fp32.One + luckClamped : Fp32.One);
                total += Math.Max(0, effective.ToIntRounded());
            }
            if (total == 0) return;

            // 2. 一次抽取定位(同一行序累减)
            long x = total > int.MaxValue ? (long)rng.NextLong((ulong)total) : rng.NextInt(0, (int)total);
            int hit = -1;
            long cum = 0;
            for (int i = 0; i < table.Entries.Length; i++)
            {
                LootEntrySpec e = table.Entries[i];
                if (e.Weight <= 0) continue;
                Fp32 effective = Fp32.FromInt(e.Weight) * (e.Rare ? Fp32.One + luckClamped : Fp32.One);
                cum += Math.Max(0, effective.ToIntRounded());
                if (x < cum) { hit = i; break; }
            }
            if (hit < 0) return; // 不可达(同一行序定位)

            LootEntrySpec entry = table.Entries[hit];

            // 3. 嵌套表:深度优先展开(共享 rng 顺序)
            if (entry.NestedTableId != 0)
            {
                if (content.TryGetLootTable(entry.NestedTableId, out LootTableDto nested))
                    RollTable(ref rng, luckClamped, in nested, in content, outResults, ref written, depth + 1);
                return;
            }

            // 4. 数量区间
            int count = rng.NextInt(entry.CountMin, entry.CountMax + 1);
            if (count <= 0 || entry.ItemId == 0) return;

            // 5. 输出(截断)
            if (written >= outResults.Length || written >= MaxOutput)
            {
                SimLog.Warn("LootTable 输出超上限 64,截断");
                return;
            }
            outResults[written++] = new LootEntryResult(entry.ItemId, count);
        }
    }
}
