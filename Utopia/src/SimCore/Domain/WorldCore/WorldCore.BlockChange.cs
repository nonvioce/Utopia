using System;
using SimCore.Content;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// WorldCore 0x110 方块变更请求的校验/执行/事实发布片段(REV-6):
    /// 从 <c>OnBlockChangeRequest</c> 等价提取,只搬家不改顺序。
    /// </summary>
    public sealed partial class WorldCore
    {
        /// <summary>原 OnBlockChangeRequest 校验段:格已加载 + 执行者存在/可达(actor=0 = 系统行为跳过)。</summary>
        private bool ValidateBlockChange(in BlockChangePayload payload)
        {
            if (!IsCellLoaded(payload.Cell))
            {
                SimLog.Debug($"0x110 拒绝:格 {payload.Cell} 区块未加载");
                return false;
            }
            // 执行者无效 = 系统行为(采集物再生恢复等,v0.3):跳过可达性校验
            if (payload.Actor.IsValid)
            {
                if (!_world.Exists(payload.Actor))
                {
                    SimLog.Debug($"0x110 拒绝:执行者 {payload.Actor} 不存在");
                    return false;
                }
                ref CompPosition actorPos = ref _world.Get<CompPosition>(payload.Actor);
                if (GridMath.Chebyshev(actorPos.Cell, payload.Cell) > BuildReach)
                {
                    SimLog.Debug($"0x110 拒绝:格 {payload.Cell} 超出建造距离 {BuildReach}");
                    return false;
                }
            }
            return true;
        }

        /// <summary>原 OnBlockChangeRequest 放置分支:占用校验 + 建造材料校验 + 原子消耗,返回是否变更。</summary>
        private bool TryPlaceBlock(in BlockChangePayload payload, ushort oldId)
        {
            // 放置:目标须为可通行且未被非空覆盖;Air 覆盖(被采空/清除格)允许重新写入,
            // 否则采集物再生永远无法恢复地形(M1 修复)。
            // B3c/B4b:门族开/关是同格状态切换,允许同族覆盖自身(关闭态虽是阻挡块)。
            bool doorSwap = IsDoor(payload.BlockId) && DoorFamilies.SameFamily(oldId, payload.BlockId);
            bool occupied = !doorSwap && HasOverride(payload.Cell) && GetOverride(payload.Cell) != BlockIds.Air;
            // P4/B4b:桥与允许架水的门族(吊桥)可铺在水面;其余阻挡块仍拒绝。
            bool bridgeOnWater = CanPlaceOnWater(payload.BlockId) && oldId == BlockIds.Water;
            if (payload.BlockId == BlockIds.Air || occupied || (!doorSwap && IsBlocked(oldId) && !bridgeOnWater))
            {
                SimLog.Debug($"0x110 拒绝:格 {payload.Cell} 不可放置(阻挡 {oldId} 或已覆盖)");
                return false;
            }
            // 建造材料:玩家行为必须携带对应可放置物品(M1;系统行为 actor=0 跳过)
            ushort material = 0;
            if (payload.Actor.IsValid && _itemQuery != null)
            {
                material = _itemQuery.FindPlaceableForBlock(payload.Actor, payload.BlockId);
                if (material == 0)
                {
                    SimLog.Debug($"0x110 拒绝:{payload.Actor} 未携带方块 {payload.BlockId} 的建造材料");
                    return false;
                }
            }
            // B1:加载标记先占常加载配额;失败不落块、不扣材料。
            if (payload.BlockId == BlockIds.LoadMark && !TryPinChunk(payload.Cell, payload.Actor))
                return false;
            // B2a:工作区标记先创建工作区(配额/重复校验);失败不落块、不扣材料。
            if (payload.BlockId == BlockIds.WorkArea
                && !TryCreateWorkArea(payload.Cell, payload.Actor, out _))
                return false;
            SetOverride(payload.Cell, payload.BlockId);
            // 原子消耗(先校验后扣;0x160 同步结算,防同 tick 多次放置白嫖)
            if (material != 0)
                _itemQuery!.ConsumeOne(payload.Actor, material, DomainItem.TransferReasons.Consume);
            return true;
        }

        /// <summary>是否桥方块(木桥/石桥;可铺水面、可通行)。</summary>
        public static bool IsBridge(ushort blockId)
            => blockId == BlockIds.BridgeWood || blockId == BlockIds.BridgeStone;

        /// <summary>是否门族方块(关闭态/开启态;B4b 起由 <see cref="DoorFamilies"/> 配置表判定)。</summary>
        public static bool IsDoor(ushort blockId) => DoorFamilies.IsDoor(blockId);

        /// <summary>该方块能否直接架设在自然水面上(固定桥或配置了 AllowOnWater 的门族)。</summary>
        public static bool CanPlaceOnWater(ushort blockId)
            => IsBridge(blockId) || DoorFamilies.AllowsWaterPlacement(blockId);

        /// <summary>原 OnBlockChangeRequest 移除分支:撤销覆盖或写 Air 覆盖,返回是否变更。</summary>
        private bool TryRemoveBlock(in BlockChangePayload payload, ushort oldId)
        {
            // 移除:有覆盖 → 撤销覆盖;无覆盖但为自然非石方块(采集物散布等,v0.3)
            // → 写 Air 覆盖(自然地形不可再生移除的通用语义;石头为不可破坏层拒绝)
            if (HasOverride(payload.Cell))
            {
                // Air 覆盖 = 已采空/清除格:拒绝移除,防止把自然采集物"挖回来"(M1 防刷)
                if (GetOverride(payload.Cell) == BlockIds.Air)
                {
                    SimLog.Debug($"0x110 拒绝:格 {payload.Cell} 已是空覆盖,不能恢复自然地形");
                    return false;
                }
                RemoveOverride(payload.Cell);
                if (oldId == BlockIds.LoadMark) UnpinChunk(payload.Cell);
                // B2a:拆卸工作区标记 = 销毁区域并解绑全部队友。
                if (oldId == BlockIds.WorkArea) RemoveWorkAreaAt(payload.Cell);
                return true;
            }
            else if (oldId != BlockIds.Air && oldId != BlockIds.Stone)
            {
                SetOverride(payload.Cell, BlockIds.Air);
                return true;
            }
            else
            {
                SimLog.Debug($"0x110 拒绝:格 {payload.Cell} 无覆盖方块可移除");
                return false;
            }
        }

        /// <summary>
        /// B4-a 系统清格分支:仅系统行为(actor=0)可把格写为 Air 覆盖。
        /// 方块活塞移走方块后需要真正的空格;普通 Remove 会回落到自然地形(草/石)。
        /// </summary>
        private bool TryClearToAir(in BlockChangePayload payload, ushort oldId)
        {
            if (payload.Actor.IsValid)
            {
                SimLog.Debug($"0x110 拒绝:清格动作仅限系统行为(执行者 {payload.Actor})");
                return false;
            }
            if (oldId == BlockIds.Air) return false;
            SetOverride(payload.Cell, BlockIds.Air);
            return true;
        }

        /// <summary>原 OnBlockChangeRequest 事实发布段:0x119 单格变更 + 0x118 区块地形变更。</summary>
        private void PublishBlockChangeFacts(in BlockChangePayload payload, ushort oldId)
        {
            ushort newId = GetBlock(payload.Cell);

            // 0x119 单格变更
            var diff = new BlockDiffPayload(payload.Cell, oldId, newId, payload.Actor);
            uint diffHandle = _arena.Alloc(diff);
            _bus.Publish(SimEvent.Broadcast(EventIds.BlockChanged, payload.Actor, payload.Actor, Fp32.FromInt(newId), diffHandle));

            // 0x118 区块地形变更(SDF 脏标记;M0 单格立即发出)
            var cells = new Buf32<Cell>();
            cells[0] = payload.Cell;
            var chunkDiff = new ChunkDiffPayload(payload.Cell.ToChunk(), cells, 1);
            uint chunkHandle = _arena.Alloc(chunkDiff);
            _bus.Publish(SimEvent.Broadcast(EventIds.TerrainChanged, default, payload.Actor, Fp32.One, chunkHandle));
        }

    }
}
