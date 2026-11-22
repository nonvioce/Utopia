using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// B4-c2 容器互联搬运:把源仓廪里的物品逐件搬到相邻目标仓廪。
    ///
    /// <para><b>速率</b>:每个源容器每 tick 最多 <see cref="ContainerHaulPerTick"/> 件;
    /// 搬运时机由 SimEngine 经 B3a 调度刻决定,本类只做一次原子的「搬一件」。</para>
    ///
    /// <para><b>容量</b>:目标仓廪满(槽位用尽且无法并入已有栈)时拒绝,物品留在源容器,
    /// 并置 <see cref="LastContainerHaulBlocked"/> / 累加 <see cref="ContainerHaulBlockedTotal"/>。</para>
    ///
    /// <para><b>筛选(B4-d)</b>:按源容器格挂 <see cref="ContainerHaulFilter"/>,取第一堆
    /// 允许搬运的物品;全部不匹配时置 <see cref="LastContainerHaulNoMatched"/> /
    /// 累加 <see cref="ContainerHaulNoMatchTotal"/>,与「目标满」区分。</para>
    /// </summary>
    public sealed partial class ItemCore
    {
        /// <summary>容器互联搬运速率上限:每个源容器每 tick 最多搬 1 件。</summary>
        public const int ContainerHaulPerTick = 1;

        private int _containerHauledTotal;
        private int _containerHaulBlockedTotal;
        private int _containerHaulNoMatchTotal;

        /// <summary>累计成功搬运件数(诊断/测试;不随档保存)。</summary>
        public int ContainerHauledTotal => _containerHauledTotal;

        /// <summary>累计因目标满被拒绝的次数(诊断/测试;不随档保存)。</summary>
        public int ContainerHaulBlockedTotal => _containerHaulBlockedTotal;

        /// <summary>累计因源容器无匹配筛选物品而跳过的次数(诊断/测试;不随档保存)。</summary>
        public int ContainerHaulNoMatchTotal => _containerHaulNoMatchTotal;

        /// <summary>最近一次搬运是否因目标仓廪已满被拒绝。</summary>
        public bool LastContainerHaulBlocked { get; private set; }

        /// <summary>最近一次搬运是否因源容器没有匹配筛选的物品而跳过(与目标满区分)。</summary>
        public bool LastContainerHaulNoMatched { get; private set; }

        /// <summary>最近一次搬运的可读失败理由(成功时为空)。</summary>
        public string LastContainerHaulError { get; private set; } = string.Empty;

        /// <summary>全部已登记仓廪格(含空容器;调度遍历用,顺序不参与确定性)。</summary>
        public IEnumerable<Cell> StorageCells => _storages.Keys;

        /// <summary>
        /// 从 <paramref name="from"/> 仓廪搬 <see cref="ContainerHaulPerTick"/> 件到
        /// <paramref name="to"/> 仓廪(slot 升序中第一堆通过筛选的物品)。成功时源扣减、目标入账,
        /// 耐久/品质/种子基因原样保留;目标满则拒绝且源不变。
        /// </summary>
        public bool TryHaulOne(Cell from, Cell to, out ushort itemId, out int count)
        {
            itemId = 0;
            count = 0;
            LastContainerHaulBlocked = false;
            LastContainerHaulNoMatched = false;
            LastContainerHaulError = string.Empty;
            if (from == to)
            {
                LastContainerHaulError = "源与目标相同";
                return false;
            }
            if (!_storages.TryGetValue(from, out List<StackEntry>? source) || source.Count == 0)
            {
                LastContainerHaulError = "源仓廪是空的";
                return false;
            }
            if (!TryGetOrCreateStorage(to, out List<StackEntry>? target) || target == null)
            {
                LastContainerHaulError = "目标格不是仓廪";
                return false;
            }
            int haulIndex = FindHaulableStack(from, source);
            if (haulIndex < 0)
            {
                LastContainerHaulNoMatched = true;
                _containerHaulNoMatchTotal++;
                LastContainerHaulError = "源仓廪没有匹配筛选的物品";
                return false;
            }
            StackEntry stack = source[haulIndex];
            if (!_content.TryGetItem(stack.ItemId, out ItemDto def))
            {
                LastContainerHaulError = $"物品 {stack.ItemId} 定义缺失";
                return false;
            }
            int qty = Math.Min(ContainerHaulPerTick, stack.Count);
            List<StackEntry>? merged = AddToStacks(target, stack.ItemId, qty, def.StackSize,
                stack.Durability, stack.Genome, stack.Quality, StorageSlotCapacity);
            if (merged == null)
            {
                LastContainerHaulBlocked = true;
                _containerHaulBlockedTotal++;
                LastContainerHaulError = $"目标仓廪已满(上限 {StorageSlotCapacity} 格),停止搬运";
                return false;
            }
            _storages[to] = merged;
            if (stack.Count <= qty) source.RemoveAt(haulIndex);
            else
            {
                stack.Count -= qty;
                source[haulIndex] = stack;
            }
            _containerHauledTotal++;
            itemId = stack.ItemId;
            count = qty;
            return true;
        }

        /// <summary>读档重建:搬运计数是会话诊断量,不跨档延续。</summary>
        private void ResetContainerHaulDiagnostics()
        {
            _containerHauledTotal = 0;
            _containerHaulBlockedTotal = 0;
            _containerHaulNoMatchTotal = 0;
            LastContainerHaulBlocked = false;
            LastContainerHaulNoMatched = false;
            LastContainerHaulError = string.Empty;
        }
    }
}
