using System;
using SimCore.Components;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// TimerSystem:CompTimers 上的绝对 tick 定时器(03 §3.3)——设置、查询、消费与批量到期清除。
    ///
    /// <para><b>数据结构约定</b>:条目按 TimerId 升序维持(≤16 项,线性插入;容量小,线性优于
    /// 对数+重排);到期语义 nowTick &gt;= DueTick;nowTick 单调,存档只存 dueTick 绝对值,
    /// 读档不回拨。组件不持回调,到期动作由域模块读 expiredOut 决定。</para>
    ///
    /// <para><b>纯函数纪律</b>:本模块无状态(状态存于 CompTimers 组件),全部方法确定性。</para>
    /// </summary>
    public static class TimerSystem
    {
        /// <summary>
        /// 设置/覆盖定时器:DueTick = nowTick + durationTicks;duration ≤ 0 立即到期。
        /// 同 timerId 再次 Set 即覆盖(调用序最后写入生效),记开发日志;
        /// 不同用途禁止借用同一 ID(TimerId 1-8 引擎内建,0x0100+ ContentDB 分配且全局唯一)。
        /// </summary>
        public static void Set(ref CompTimers t, ushort timerId, ulong nowTick, int durationTicks)
        {
            ulong dueTick = durationTicks <= 0 ? nowTick : nowTick + (ulong)durationTicks;

            Span<TimerEntry> entries = t.Entries.AsSpan();
            for (int i = 0; i < t.Count; i++)
            {
                if (entries[i].TimerId == timerId)
                {
                    entries[i].DueTick = dueTick;
                    SimLog.Debug($"TimerSystem.Set 覆盖 timerId={timerId}(同 ID 再次设置,调用序最后写入生效)");
                    return;
                }
                if (entries[i].TimerId > timerId)
                {
                    InsertAt(ref t, i, timerId, dueTick);
                    return;
                }
            }
            InsertAt(ref t, t.Count, timerId, dueTick);
        }

        /// <summary>是否已设置该定时器(无论到期与否;M0 补充,平 A 计时器初始化判断用)。</summary>
        public static bool Has(in CompTimers t, ushort timerId)
        {
            ReadOnlySpan<TimerEntry> entries = t.Entries.AsReadOnlySpan();
            for (int i = 0; i < t.Count; i++)
            {
                if (entries[i].TimerId == timerId) return true;
                if (entries[i].TimerId > timerId) return false;
            }
            return false;
        }

        /// <summary>是否就绪(nowTick &gt;= dueTick);未设置返回 false。</summary>
        public static bool IsReady(in CompTimers t, ushort timerId, ulong nowTick)
        {
            ReadOnlySpan<TimerEntry> entries = t.Entries.AsReadOnlySpan();
            for (int i = 0; i < t.Count; i++)
            {
                if (entries[i].TimerId == timerId) return nowTick >= entries[i].DueTick;
                if (entries[i].TimerId > timerId) return false; // 升序,未找到
            }
            return false;
        }

        /// <summary>就绪即消费(移除该条目):返回 true;未设置或未到期返回 false(条目不动)。</summary>
        public static bool Consume(ref CompTimers t, ushort timerId, ulong nowTick)
        {
            Span<TimerEntry> entries = t.Entries.AsSpan();
            for (int i = 0; i < t.Count; i++)
            {
                if (entries[i].TimerId == timerId)
                {
                    if (nowTick < entries[i].DueTick) return false;
                    RemoveAt(ref t, i);
                    return true;
                }
                if (entries[i].TimerId > timerId) return false;
            }
            return false;
        }

        /// <summary>
        /// 批量到期清除:按数组行序收集 dueTick ≤ nowTick 的 timerId 到 expiredOut,
        /// 再单趟压缩(保留项保序)。输出缓冲不足的到期项留下 tick 再清(有界)。
        /// 返回写入 expiredOut 的数量。
        /// </summary>
        public static int TickExpire(ref CompTimers t, ulong nowTick, Span<ushort> expiredOut)
        {
            Span<TimerEntry> entries = t.Entries.AsSpan();
            int write = 0; // 压缩写入位
            int emitted = 0;

            for (int i = 0; i < t.Count; i++)
            {
                if (nowTick >= entries[i].DueTick)
                {
                    // 到期:输出缓冲有余量才移出,否则留到下 tick
                    if (emitted < expiredOut.Length)
                    {
                        expiredOut[emitted++] = entries[i].TimerId;
                        continue; // 不移入压缩区 = 删除
                    }
                }
                entries[write++] = entries[i]; // 未到期(或缓冲不足暂留),保序前移
            }
            t.Count = (byte)write;
            return emitted;
        }

        // ==================== 内部 ====================

        /// <summary>在位置 i 插入新条目(容量检查:超 16 = 内部错误,抛 <see cref="SimException"/>)。</summary>
        private static void InsertAt(ref CompTimers t, int index, ushort timerId, ulong dueTick)
        {
            if (t.Count >= Buf16<TimerEntry>.Capacity)
                throw new SimException($"CompTimers 容量溢出(>16):实体定时器超限(03 §3.3)");
            Span<TimerEntry> entries = t.Entries.AsSpan();
            for (int i = t.Count; i > index; i--)
                entries[i] = entries[i - 1];
            entries[index] = new TimerEntry { TimerId = timerId, DueTick = dueTick };
            t.Count++;
        }

        /// <summary>移除位置 i 的条目(保序压缩)。</summary>
        private static void RemoveAt(ref CompTimers t, int index)
        {
            Span<TimerEntry> entries = t.Entries.AsSpan();
            for (int i = index; i < t.Count - 1; i++)
                entries[i] = entries[i + 1];
            t.Count--;
        }
    }
}
