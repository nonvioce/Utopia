using System;

namespace SimCore.Content
{
    /// <summary>成就分类(M5;表现层分组用)。</summary>
    public enum AchievementCategory : byte
    {
        /// <summary>主线(新手引导)。</summary>
        Main = 0,
        /// <summary>生活(锻造/交易/建造…)。</summary>
        Life = 1,
        /// <summary>探索(抵达群系)。</summary>
        Explore = 2,
    }

    /// <summary>
    /// 成就(M5):每档独立记录,达成后一次性发放奖励。
    /// 目标复用 <see cref="QuestObjectiveSpec"/>(kill/collect/talk/build/reach/gather)。
    /// </summary>
    public readonly struct AchievementDto
    {
        public readonly ushort Id;
        public readonly string Name;
        public readonly string Description;
        public readonly AchievementCategory Category;
        /// <summary>未解锁时在面板显示「???」。</summary>
        public readonly bool Hidden;
        public readonly QuestObjectiveSpec[] Objectives;
        /// <summary>奖励(当前只结算 exp;items/passive 预留)。</summary>
        public readonly QuestRewardSpec Reward;

        public AchievementDto(ushort id, string name, string description, AchievementCategory category,
            bool hidden, QuestObjectiveSpec[] objectives, QuestRewardSpec reward)
        {
            Id = id;
            Name = name;
            Description = description;
            Category = category;
            Hidden = hidden;
            Objectives = objectives;
            Reward = reward;
        }
    }
}
