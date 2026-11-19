using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace SimCore.Infra
{
    /// <summary>
    /// TickArena:tick 级载荷暂存区(02 §2.4)。
    ///
    /// <para><b>用途</b>:<see cref="SimEvent.Payload"/> / <see cref="SimCommand.Payload"/> 指向的结构化载荷
    /// (掉落列表、状态变更、生成规格、JSON 串等)都在本区分配。事件同步派发(T-03)保证载荷在
    /// tick 内消费完毕;跨 tick 载荷必须由域模块拷贝出 arena(如任务状态)。</para>
    ///
    /// <para><b>实现</b>:分块数组(64KB/块)链表;<c>Alloc&lt;T&gt;</c> 返回 uint 句柄 =
    /// (块索引 &lt;&lt; 13) | 槽位(槽 = 8 字节对齐单位)。每 tick 开始 <see cref="Reset"/> 游标归零,
    /// 零逐条释放成本——整块在后续 tick 被覆盖重用。</para>
    ///
    /// <para><b>预算</b>:单 tick 分配超过 256KB 记一次性能警告(02 §2.4,开发期面板可见)。</para>
    ///
    /// <para><b>确定性</b>:句柄分配顺序 = 事件发布顺序,即确定性顺序;跨平台只依赖字节布局与
    /// 8 字节对齐(所有平台一致),不依赖 GC/分配器行为。</para>
    /// </summary>
    public sealed class TickArena
    {
        // ==================== 布局常量 ====================

        /// <summary>每块字节数(64KB)。</summary>
        private const int BlockSize = 64 * 1024;

        /// <summary>每块槽位数(8 字节一槽)。</summary>
        private const int SlotsPerBlock = BlockSize >> 3;

        /// <summary>句柄中块索引的位移(低 13 位为槽位)。</summary>
        private const int SlotShift = 13;

        /// <summary>句柄槽位掩码。</summary>
        private const int SlotMask = SlotsPerBlock - 1;

        /// <summary>块数上限(句柄 19 位块索引 → 512MB 总量,防御性上限)。</summary>
        private const int MaxBlocks = 1 << 19;

        /// <summary>单 tick 分配警告阈值(字节,02 §2.4)。</summary>
        public const long WarnBytesPerTick = 256 * 1024;

        // ==================== 状态 ====================

        private readonly List<byte[]> _blocks = new List<byte[]>();
        private int _blockIndex;           // 当前使用的物理块(Reset 归零,跨 tick 复用旧块)
        private int _cursor;               // 当前块分配游标(字节,恒为 8 的倍数)
        private long _allocatedThisTick;   // 本 tick 已分配字节(性能预算观察)
        private bool _warnedThisTick;      // 本 tick 是否已发预算警告(去重)

        /// <summary>本 tick 已分配字节数(性能面板)。</summary>
        public long BytesAllocatedThisTick => _allocatedThisTick;

        /// <summary>当前块数(诊断用)。</summary>
        public int BlockCount => _blocks.Count;

        // ==================== 分配 ====================

        /// <summary>
        /// 每 tick 开始调用:游标归零,所有块整体复用(不逐条释放,02 §2.4)。
        /// 上一 tick 的句柄全部作废——调用方绝不跨 tick 持有句柄。
        /// </summary>
        public void Reset()
        {
            _blockIndex = 0; // 从块 0 重新开始,复用上一 tick 已分配的物理块
            _cursor = 0;
            _allocatedThisTick = 0;
            _warnedThisTick = false;
        }

        /// <summary>
        /// 分配一个非托管结构体并返回句柄。结构体大小按 8 字节向上对齐
        /// (保证所有内置类型对齐,GetRef 无对齐陷阱)。
        /// </summary>
        public uint Alloc<T>(in T value) where T : unmanaged
        {
            int size = (Unsafe.SizeOf<T>() + 7) & ~7;
            int slot = Reserve(size);
            int blockIndex = slot >> SlotShift;
            int byteOffset = (slot & SlotMask) << 3;
            Unsafe.As<byte, T>(ref _blocks[blockIndex][byteOffset]) = value;
            return (uint)slot;
        }

        /// <summary>分配一段原始字节(长度前缀 + 数据,GetBytes 读回),用于变长载荷(基因组/路径等)。</summary>
        public uint AllocBytes(ReadOnlySpan<byte> data)
        {
            int payloadSize = (4 + data.Length + 7) & ~7;
            int slot = Reserve(payloadSize);
            int blockIndex = slot >> SlotShift;
            int byteOffset = (slot & SlotMask) << 3;
            ref byte dst = ref _blocks[blockIndex][byteOffset];
            Unsafe.WriteUnaligned(ref dst, data.Length);
            data.CopyTo(_blocks[blockIndex].AsSpan(byteOffset + 4, data.Length));
            return (uint)slot;
        }

        /// <summary>分配 UTF-8 字符串(长度前缀 + 字节,GetString 读回)。低频命令 JSON 载荷走此入口。</summary>
        public uint AllocString(string text)
        {
            int maxBytes = Encoding.UTF8.GetMaxByteCount(text.Length);
            byte[] tmp = new byte[maxBytes];
            int byteCount = Encoding.UTF8.GetBytes(text, tmp);
            return AllocBytes(tmp.AsSpan(0, byteCount));
        }

        // ==================== 读取 ====================

        /// <summary>由句柄取结构体引用(零拷贝;句柄非法 = 内部不变量破坏,抛 <see cref="SimException"/>)。</summary>
        public ref T GetRef<T>(uint handle) where T : unmanaged
        {
            ValidateHandle(handle, Unsafe.SizeOf<T>());
            int blockIndex = (int)(handle >> SlotShift);
            int byteOffset = (int)(handle & SlotMask) << 3;
            return ref Unsafe.As<byte, T>(ref _blocks[blockIndex][byteOffset]);
        }

        /// <summary>读回 <see cref="AllocBytes"/> 写入的字节段(只读视图)。</summary>
        public ReadOnlySpan<byte> GetBytes(uint handle)
        {
            ValidateHandle(handle, 4);
            int blockIndex = (int)(handle >> SlotShift);
            int byteOffset = (int)(handle & SlotMask) << 3;
            int length = Unsafe.ReadUnaligned<int>(ref _blocks[blockIndex][byteOffset]);
            ValidateHandle(handle, 4 + length);
            return _blocks[blockIndex].AsSpan(byteOffset + 4, length);
        }

        /// <summary>读回 <see cref="AllocString"/> 写入的字符串。</summary>
        public string GetString(uint handle)
        {
            ReadOnlySpan<byte> bytes = GetBytes(handle);
            return Encoding.UTF8.GetString(bytes);
        }

        // ==================== 内部 ====================

        /// <summary>预留 size 字节(8 对齐),返回槽位号;跨块自动新建。</summary>
        private int Reserve(int size)
        {
            // 单次分配不得超过一块:否则 _cursor = size 会污染游标,
            // Alloc<T> 的无边界写入会越界写堆内存。
            if (size <= 0 || size > BlockSize)
                throw new SimException($"TickArena 单次分配尺寸非法:{size}(块大小 {BlockSize})");
            if (_blocks.Count == 0)
                _blocks.Add(new byte[BlockSize]); // 首个 tick:建立块 0
            if (_cursor + size > BlockSize)
            {
                _blockIndex++;
                if (_blockIndex >= _blocks.Count)
                {
                    if (_blocks.Count >= MaxBlocks)
                        throw new SimException("TickArena 块数超上限(512MB)");
                    _blocks.Add(new byte[BlockSize]);
                }
                _cursor = 0;
            }
            int slot = (_blockIndex << SlotShift) | (_cursor >> 3);
            _cursor += size;

            _allocatedThisTick += size;
            if (!_warnedThisTick && _allocatedThisTick > WarnBytesPerTick)
            {
                _warnedThisTick = true;
                SimLog.Warn($"TickArena 单 tick 分配 {_allocatedThisTick} 字节,超过预算 {WarnBytesPerTick}(02 §2.4)");
            }
            return slot;
        }

        /// <summary>句柄合法性校验:块存在、偏移+大小不越界。</summary>
        private void ValidateHandle(uint handle, int size)
        {
            int blockIndex = (int)(handle >> SlotShift);
            int byteOffset = (int)(handle & SlotMask) << 3;
            if (blockIndex >= _blocks.Count || byteOffset + size > BlockSize)
                throw new SimException($"TickArena 句柄非法:0x{handle:X8}");
        }
    }
}
