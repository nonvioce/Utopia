using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;

namespace SimCore.Domain.QuestCore
{
    public sealed partial class QuestCore
    {
        /// <summary>
        /// 动态任务板刷新(M5):按目标类型分组,当日起点轮转类型,每种类型最多 1 条;
        /// 最多 3 条且类型不重复。RNG 抽取目标/数量/奖励,重置接取标记。
        /// </summary>
        private void RefreshBoard()
        {
            _board.Clear();
            var byType = new Dictionary<QuestObjectiveType, List<ushort>>();
            for (ushort questHandle = 1; _content.TryGetQuest(questHandle, out QuestDto q); questHandle++)
            {
                if (q.Chain != QuestChain.Dynamic || q.Stages.Length == 0
                    || q.Stages[0].Objectives.Length == 0) continue;
                QuestObjectiveType type = q.Stages[0].Objectives[0].Type;
                if (!byType.TryGetValue(type, out List<ushort>? list))
                {
                    list = new List<ushort>();
                    byType[type] = list;
                }
                list.Add(questHandle);
            }
            if (byType.Count == 0) return;

            var types = new List<QuestObjectiveType>(byType.Keys);
            types.Sort();
            int day = (int)(_tick / (ulong)SimClock.TicksPerDay);
            int slots = Math.Min(3, types.Count);
            for (int i = 0; i < slots; i++)
            {
                QuestObjectiveType type = types[(day + i) % types.Count];
                List<ushort> list = byType[type];
                ushort questRef = list[day % list.Count];
                _content.TryGetQuest(questRef, out QuestDto dto);
                QuestObjectiveSpec templateObj = dto.Stages[0].Objectives[0];
                QuestDynamicParams dyn = dto.Dynamic;

                ushort target = templateObj.TargetRef;
                if (dyn.TargetPool.Length > 0)
                    target = dyn.TargetPool[_boardRng.NextInt(0, dyn.TargetPool.Length)];
                int count = templateObj.Count > 0 ? templateObj.Count : 1;
                if (dyn.CountMax >= dyn.CountMin && dyn.CountMax > 0)
                    count = _boardRng.NextInt(Math.Max(1, dyn.CountMin), dyn.CountMax + 1);
                ushort rewardItem = dto.Stages[0].Reward.Items.Length > 0
                    ? dto.Stages[0].Reward.Items[0] : (ushort)0;
                if (dyn.RewardPool.Length > 0)
                    rewardItem = dyn.RewardPool[_boardRng.NextInt(0, dyn.RewardPool.Length)];
                int rewardExp = dto.Stages[0].Reward.Exp;

                _board.Add(new BoardOffer
                {
                    QuestRef = questRef,
                    Type = type,
                    TargetRef = target,
                    Count = Math.Max(1, count),
                    RewardItem = rewardItem,
                    RewardExp = rewardExp,
                });
            }

            var payload = new QuestBoardPayload((byte)_board.Count);
            uint ph = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.QuestBoardUpdated, default, default,
                Fp32.FromInt(_board.Count), ph));
        }
    }
}
