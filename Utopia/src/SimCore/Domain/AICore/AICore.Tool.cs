using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.Domain.AICore
{
    /// <summary>
    /// S3 工具供给(队友侧):接采集目标前检查 <c>ToolType/ToolTier</c>。
    ///
    /// <para><b>检查顺序</b>:背包已有匹配工具 → 直接用;否则向所属工作区投放点
    /// 领用一件(<see cref="DomainItem.IItemQuery.TryBorrowToolFromDropoff"/>);
    /// 都失败 → 不接该目标,发一次「缺工具」0x19A(同目标只提示一次)。</para>
    ///
    /// <para><b>不空转</b>:失败仍按 B2b 口径记目标失败/冷却(<see cref="NoteTargetFailure"/>),
    /// 连续失败达阈值后该格被放弃,队友改去区内其它目标。</para>
    ///
    /// <para>宠物/野生怪不经工作区门控,不参与工具供给(保持既有行为)。</para>
    /// </summary>
    public sealed partial class AICore
    {
        /// <summary>已提示过「缺工具」的目标格(同目标一次;成功/读档后清除)。</summary>
        private readonly HashSet<Cell> _noToolNotified = new HashSet<Cell>();

        /// <summary>
        /// 队友接采集目标前的工具闸门:true = 可接(已有或已领到);false = 不接并给出原因。
        /// 领用即所有权转移,解绑/拆区由 ItemCore 归还。
        /// </summary>
        private bool TryAcquireToolForGather(EntityId worker, Cell cell, out byte reason)
        {
            reason = 0;
            if (!IsWorkGated(worker)) return true;
            ushort gid = _content.GatherableOfTerrain(_worldQuery.GetBlock(cell));
            if (gid == 0 || !_content.TryGetGatherable(gid, out GatherableDto dto)) return true;
            if (dto.ToolTier == 0) return true;   // 与 GatheringCore 口径对齐：类型只在 ToolTier > 0 时校验
            if (_items.HasMatchingTool(worker, dto.ToolType, dto.ToolTier)) return true;
            if (_items.TryBorrowToolFromDropoff(worker, dto.ToolType, dto.ToolTier, out _)) return true;
            reason = HasLowerTierTool(worker, in dto)
                ? WorkFailureReasons.ToolTier : WorkFailureReasons.NoTool;
            return false;
        }

        /// <summary>有同类型但等级不够的工具(用于区分「没工具」与「工具等级不足」提示)。</summary>
        private bool HasLowerTierTool(EntityId worker, in GatherableDto dto)
            => dto.ToolType != ToolKind.None && _items.BestToolFor(worker, dto.ToolType, 0) != 0;

        /// <summary>
        /// 缺工具:记目标失败(冷却/最终放弃),并且同一目标只发一次 0x19A,
        /// 避免 60 tick 冷却到期后反复刷屏。
        /// </summary>
        private void NotifyMissingTool(EntityId worker, Cell cell, byte reason)
        {
            bool first = _noToolNotified.Add(cell);
            NoteTargetFailure(worker, cell, TaskTypes.Gather, reason, publish: first);
        }
    }
}
