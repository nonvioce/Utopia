using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using System.Text.Json.Nodes;
using SimCore.Save;


namespace SimCore.Domain.QuestCore
{
    public sealed partial class QuestCore : IQuestQuery, ISaveSource
    {
        /// <summary>读回:重建任务实例。</summary>
        public void LoadSave(SaveReader r)
        {
            _quests.Clear();
            _board.Clear();
            JsonObject? s = r.Section("quests");
            if (s == null) return;
            if (s["board_rng"] is JsonObject boardRng)
                _boardRng = RngStream.FromState(
                    boardRng["s0"]!.GetValue<ulong>(), boardRng["s1"]!.GetValue<ulong>());
            if (s["board"] is JsonArray board)
            {
                foreach (JsonNode? node in board)
                {
                    if (node is not JsonObject o) continue;
                    _board.Add(new BoardOffer
                    {
                        QuestRef = (ushort)o["q"]!.GetValue<int>(),
                        Type = (QuestObjectiveType)o["type"]!.GetValue<int>(),
                        TargetRef = (ushort)o["target"]!.GetValue<int>(),
                        Count = o["count"]!.GetValue<int>(),
                        RewardItem = (ushort)o["reward"]!.GetValue<int>(),
                        RewardExp = o["exp"]!.GetValue<int>(),
                        Taken = o["taken"]?.GetValue<bool>() ?? false,
                    });
                }
            }
            if (s["owners"] is not JsonObject owners) return;
            foreach (KeyValuePair<string, JsonNode?> kv in owners)
            {
                var owned = new Dictionary<ushort, QuestInstance>();
                if (kv.Value is JsonArray list)
                {
                    foreach (JsonNode? node in list)
                    {
                        if (node is not JsonObject q) continue;
                        ushort questRef = (ushort)q["ref"]!.GetValue<int>();
                        if (!_content.TryGetQuest(questRef, out QuestDto questDto))
                        {
                            SimLog.Warn($"读档:任务 {questRef} 不存在,跳过");
                            continue;
                        }
                        bool completed = q["done"]?.GetValue<bool>() ?? false;
                        int stage = Math.Clamp(q["stage"]?.GetValue<int>() ?? 0, 0,
                            completed ? questDto.Stages.Length : Math.Max(0, questDto.Stages.Length - 1));
                        int objectiveCount = stage < questDto.Stages.Length
                            ? questDto.Stages[stage].Objectives.Length : 0;
                        var counts = new int[objectiveCount];
                        if (q["counts"] is JsonArray countsArr)
                            for (int i = 0; i < counts.Length && i < countsArr.Count; i++)
                                counts[i] = Math.Max(0, countsArr[i]!.GetValue<int>());
                        owned[questRef] = new QuestInstance
                        {
                            QuestRef = questRef,
                            Stage = (byte)stage,
                            Counts = counts,
                            Completed = completed,
                            DynamicTarget = (ushort)(q["dt"]?.GetValue<int>() ?? 0),
                            DynamicCount = q["dc"]?.GetValue<int>() ?? 0,
                            DynamicRewardItem = (ushort)(q["dri"]?.GetValue<int>() ?? 0),
                            DynamicRewardExp = q["dre"]?.GetValue<int>() ?? 0,
                        };
                    }
                }
                _quests[new EntityId(uint.Parse(kv.Key))] = owned;
            }
        }
    }
}
