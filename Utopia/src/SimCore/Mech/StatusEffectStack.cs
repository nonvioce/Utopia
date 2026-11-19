using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// StatusEffectStack:CompStatuses 上的状态施加/衰减与属性修正合并(03 §3.4)。
    ///
    /// <para><b>栈规则</b>(05 statuses.stack_rule):
    /// <list type="bullet">
    /// <item><b>refresh</b>:层数保留(可再叠)、剩余时间重置为 def.DurationTicks;</item>
    /// <item><b>replace</b>:清旧再插、层数重置;</item>
    /// <item><b>independent</b>:按 source 独立成条,总层数 ≤ maxStacks。</item>
    /// </list></para>
    ///
    /// <para><b>条目序 = 应用顺序</b>:冲突组移除后追加到末尾;TickDecay/QueryModifiers 按行序,
    /// 乘法修正的舍入依赖顺序——顺序即契约(03 §3.4)。</para>
    ///
    /// <para><b>职责边界</b>:Apply 返回 false(满层且规则不允许/未定义 statusId)时调用方
    /// (EntityCore)不得发 0x10D;免疫/驱散不在此模块;tick_effects(DoT/HoT)由域模块执行,本模块不执行。</para>
    ///
    /// <para><b>M0 调整</b>:Apply 增补 IContent 参数——冲突组互斥需要查现有条目的状态定义
    /// (组件不冗余存 conflict_group),03 的签名在冲突组逻辑落地时校准。</para>
    /// </summary>
    public static class StatusEffectStack
    {
        /// <summary>
        /// 应用状态:返回 true = 栈发生变化(调用方发 0x10D);
        /// 返回 false = 满层且规则不允许 / statusId 未定义,栈无变化(不得发 0x10D)。
        /// </summary>
        public static bool Apply(ref CompStatuses s, in StatusDef def, in StatusApplyArgs args, in IContent content)
        {
            Span<StatusEntry> entries = s.Entries.AsSpan();

            // ---- 1. 找同 statusId 的既有条目(independent 规则可能有多条,取同 source 优先) ----
            int existing = -1;
            int sameSource = -1;
            for (int i = 0; i < s.Count; i++)
            {
                if (entries[i].StatusId != args.StatusId) continue;
                if (existing < 0) existing = i;
                if (entries[i].Source == args.Source) { sameSource = i; break; }
            }

            if (sameSource >= 0)
            {
                ref StatusEntry e = ref entries[sameSource];
                switch (def.StackRule)
                {
                    case StatusStackRule.Refresh:
                        // 层数保留(不变)、剩余时间重置(03 §3.4 测试:refresh 两层 → 层数不变、时间回满)
                        e.RemainingTicks = PickDuration(args.DurationTicks, def.DurationTicks);
                        return true;

                    case StatusStackRule.Independent:
                    {
                        // 同源:层数可再叠,但所有来源的总层数不得超过 maxStacks
                        int total = TotalStacks(in s, args.StatusId);
                        int room = def.MaxStacks - total;
                        if (room <= 0) return false;
                        int add = Math.Min(Math.Max(1, (int)args.Stacks), room);
                        e.Stacks = (byte)Math.Min(e.Stacks + add, def.MaxStacks);
                        e.RemainingTicks = PickDuration(args.DurationTicks, def.DurationTicks);
                        return true;
                    }

                    default: // Replace:清旧再插 → 层数/时间整体重置
                        e.Stacks = (byte)Math.Min(Math.Max(1, (int)args.Stacks), def.MaxStacks);
                        e.RemainingTicks = PickDuration(args.DurationTicks, def.DurationTicks);
                        return true;
                }
            }

            // ---- 2. 冲突组互斥:按行序移除同 conflict_group 的其他状态(03 §3.4) ----
            if (def.ConflictGroup != 0)
            {
                RemoveByConflictGroup(ref s, def.ConflictGroup, in content);
                // 同 statusId 共享同一个 conflict_group,existing 指向的条目已被移除;
                // 旧索引在压缩后可能越界或指向别的状态,必须作废。
                existing = -1;
            }

            // ---- 3. independent 且已有异源条目:总层数校验 ----
            int totalStacks = TotalStacks(in s, args.StatusId);
            if (def.StackRule == StatusStackRule.Independent && totalStacks >= def.MaxStacks)
                return false; // 总层数 ≤ maxStacks
            if (def.StackRule != StatusStackRule.Independent && existing >= 0)
            {
                // refresh/replace 但既有条目 source 不同(理论上同 statusId 只应有一条,除非历史数据):
                // replace 语义 → 移除旧条目
                RemoveAt(ref s, existing);
                totalStacks = TotalStacks(in s, args.StatusId);
            }

            // ---- 4. 追加新条目(条目序 = 应用顺序) ----
            if (s.Count >= Buf16<StatusEntry>.Capacity)
                throw new SimException("CompStatuses 容量溢出(>16,02 §2.7 装配期校验应已拒绝)");
            int addStacks = Math.Max(1, (int)args.Stacks);
            if (def.StackRule == StatusStackRule.Independent)
                addStacks = Math.Min(addStacks, def.MaxStacks - totalStacks);
            entries[s.Count] = new StatusEntry
            {
                StatusId = args.StatusId,
                RemainingTicks = PickDuration(args.DurationTicks, def.DurationTicks),
                Stacks = (byte)Math.Min(addStacks, def.MaxStacks),
                Source = args.Source,
            };
            s.Count++;
            return true;
        }

        /// <summary>
        /// 每 tick 衰减:行序递减 RemainingTicks(0 = 永久,跳过),到期收集到 removedOut 后单趟压缩。
        /// 输出缓冲不足的到期项置 RemainingTicks=1 留到下 tick 再报(有界,03 §3.4)。
        /// 返回写入 removedOut 的数量(调用方逐个发 0x10E)。
        /// </summary>
        public static int TickDecay(ref CompStatuses s, Span<ushort> removedOut)
        {
            Span<StatusEntry> entries = s.Entries.AsSpan();
            int write = 0;
            int emitted = 0;

            for (int i = 0; i < s.Count; i++)
            {
                ref StatusEntry e = ref entries[i];
                if (e.RemainingTicks == 0) { entries[write++] = e; continue; } // 永久状态
                e.RemainingTicks--;
                if (e.RemainingTicks > 0) { entries[write++] = e; continue; }
                // 到期:
                if (emitted < removedOut.Length)
                {
                    removedOut[emitted++] = e.StatusId;
                    continue; // 移出栈
                }
                // 缓冲不足:置 1 保序暂留,下 tick 再衰减到期(有界语义)
                e.RemainingTicks = 1;
                entries[write++] = e;
            }
            s.Count = (byte)write;
            return emitted;
        }

        /// <summary>
        /// 查询状态携带的属性修正(03 §3.4):状态行序 → stat_mods 行序,
        /// 加法累加 Raw、乘法按行序连乘(Fp32 舍入依赖顺序,顺序即契约)。
        /// 输出按 StatKey 首次出现序,每键先 Add 条目(Σ)后 Mult 条目(Π);返回条目数(超出缓冲截断)。
        /// </summary>
        public static int QueryModifiers(in CompStatuses s, in IContent content, Span<StatModifier> outMods)
        {
            ReadOnlySpan<StatusEntry> entries = s.Entries.AsReadOnlySpan();

            Span<int> addRaw = stackalloc int[24];
            Span<int> multRaw = stackalloc int[24];
            multRaw.Fill(Fp32.OneRaw);
            Span<bool> seen = stackalloc bool[24];
            // stackalloc 内容是未定义的:必须显式清零,否则会读到栈上垃圾值。
            addRaw.Fill(0);
            seen.Fill(false);
            Span<ushort> order = stackalloc ushort[24];
            int keyCount = 0;

            // 第一趟:按行序聚合
            for (int i = 0; i < s.Count; i++)
            {
                if (!content.TryGetStatus(entries[i].StatusId, out StatusDto dto)) continue;
                for (int m = 0; m < dto.StatMods.Length; m++)
                {
                    StatModifier mod = dto.StatMods[m];
                    int k = mod.StatKey;
                    if (k <= 0 || k >= 24)
                        throw new SimException($"状态 {entries[i].StatusId} 引用非法 StatKey {k}");
                    if (!seen[k]) { seen[k] = true; order[keyCount++] = (ushort)k; }
                    if (mod.Mode == StatMode.Add)
                    {
                        long sum = (long)addRaw[k] + mod.Value.Raw;
                        if (sum > int.MaxValue || sum < int.MinValue)
                            throw new SimException($"StatKey {k} 加法修正溢出");
                        addRaw[k] = (int)sum;
                    }
                    else
                    {
                        multRaw[k] = (Fp32.FromRaw(multRaw[k]) * mod.Value).Raw;
                    }
                }
            }

            // 第二趟:按出现序输出(Add 在前,Mult 在后)
            int emitted = 0;
            for (int i = 0; i < keyCount && emitted < outMods.Length; i++)
            {
                int k = order[i];
                if (addRaw[k] != 0)
                    outMods[emitted++] = new StatModifier((ushort)k, Fp32.FromRaw(addRaw[k]), StatMode.Add);
                if (multRaw[k] != Fp32.OneRaw && emitted < outMods.Length)
                    outMods[emitted++] = new StatModifier((ushort)k, Fp32.FromRaw(multRaw[k]), StatMode.Mult);
            }
            return emitted;
        }

        /// <summary>是否持有状态。</summary>
        public static bool Has(in CompStatuses s, ushort statusId)
        {
            ReadOnlySpan<StatusEntry> entries = s.Entries.AsReadOnlySpan();
            for (int i = 0; i < s.Count; i++)
                if (entries[i].StatusId == statusId) return true;
            return false;
        }

        /// <summary>查询状态总层数(无 = 0;independent 多条目求和)。</summary>
        public static int TotalStacks(in CompStatuses s, ushort statusId)
        {
            ReadOnlySpan<StatusEntry> entries = s.Entries.AsReadOnlySpan();
            int total = 0;
            for (int i = 0; i < s.Count; i++)
                if (entries[i].StatusId == statusId) total += entries[i].Stacks;
            return total;
        }

        // ==================== 内部 ====================

        /// <summary>持续 tick 解析:args &gt; 0 覆盖;args &lt; 0 用 def;args == 0 永久(03 §3.4)。</summary>
        private static int PickDuration(int argsDuration, int defDuration)
        {
            if (argsDuration > 0) return argsDuration;
            if (argsDuration < 0) return defDuration;
            return 0;
        }

        /// <summary>按行序移除指定冲突组的条目(保序压缩)。</summary>
        private static void RemoveByConflictGroup(ref CompStatuses s, ushort conflictGroup, in IContent content)
        {
            Span<StatusEntry> entries = s.Entries.AsSpan();
            int write = 0;
            for (int i = 0; i < s.Count; i++)
            {
                ushort group = 0;
                if (content.TryGetStatus(entries[i].StatusId, out StatusDto dto))
                    group = dto.ConflictGroup;
                if (group == conflictGroup) continue; // 冲突移除
                entries[write++] = entries[i];
            }
            s.Count = (byte)write;
        }

        /// <summary>移除位置 i 的条目(保序压缩)。</summary>
        private static void RemoveAt(ref CompStatuses s, int index)
        {
            if (index < 0 || index >= s.Count)
                throw new SimException($"StatusEffectStack.RemoveAt 索引非法:{index}(count {s.Count})");
            Span<StatusEntry> entries = s.Entries.AsSpan();
            for (int i = index; i < s.Count - 1; i++)
                entries[i] = entries[i + 1];
            s.Count--;
        }
    }
}
