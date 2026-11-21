using System.Collections.Generic;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// S2 投递:采集产出按「投放点 → 队友背包 → 地面 + 0x1F1」的优先级写入口径。
    ///
    /// <para>投放点由工作区持有(每区最多一个仓廪格),<see cref="DomainWorld.IWorkAreaQuery"/>
    /// 负责解析并在拆仓廪/拆区/换绑后立即失效;本文件只消费解析结果,不持有工作区状态。</para>
    ///
    /// <para>仓廪与背包共用 <c>AddToStacks</c> 入账规则(原子:满则整体拒绝),因此仓廪满时
    /// 调用方可以安全地退回背包,不会出现半堆入库。落地提示按「同目标同 tick 一次」限频,
    /// 避免一次多段采集刷屏。</para>
    /// </summary>
    public sealed partial class ItemCore
    {
        /// <summary>0x1F1 落地提示限频表:目标 → 最近一次提示的 tick(每 tick 起始清空)。</summary>
        private readonly Dictionary<EntityId, ulong> _storageFullTick = new Dictionary<EntityId, ulong>();

        /// <summary>
        /// 尝试把采集产出放进目标队友所在工作区的投放点仓廪。
        /// 返回 true = 已入库(不再进背包);false = 无投放点/仓廪满/格已不是仓廪,调用方退回背包。
        /// </summary>
        private bool TryDepositToDropoff(EntityId owner, ushort itemId, int qty, int stackSize,
            int maxDurability, byte[]? genome, byte quality)
        {
            if (_workAreaQuery == null) return false;
            if (!_workAreaQuery.TryGetDropoffCell(owner, out Cell cell)) return false;
            if (!TryGetOrCreateStorage(cell, out List<StackEntry>? container) || container == null)
                return false;
            List<StackEntry>? merged = AddToStacks(container, itemId, qty, stackSize, maxDurability,
                genome, quality, StorageSlotCapacity);
            if (merged == null) return false; // 仓廪满:整体拒绝,调用方退回背包
            _storages[cell] = merged;
            return true;
        }

        /// <summary>
        /// 0x1F1:产出入不了投放点也入不了背包、改为落地时的可见事实。
        /// 同目标同 tick 只发一次(多段采集/多堆产出不刷屏);落地本身失败也发,提示不静默。
        /// </summary>
        private void PublishStorageFull(EntityId owner, Cell cell, ushort itemId, int qty)
        {
            if (_storageFullTick.TryGetValue(owner, out ulong last) && last == _tick) return;
            _storageFullTick[owner] = _tick;
            var payload = new StorageFullPayload(cell, itemId, qty);
            uint handle = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.StorageFull, owner, owner,
                Fp32.FromInt(qty), handle));
        }
    }
}
