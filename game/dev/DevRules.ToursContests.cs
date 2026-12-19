using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 规则查询分片：只实现表现层与假模拟器自身用得到的部分，其余返回 0 / false / 空。</summary>
public sealed partial class DevRules
{
    // —— ITourRules ——

    /// <summary>
    /// 按当前局面评分：评分基数 + 吸引力 + 人气 + 建筑贡献 + 角色满足度贡献，
    /// 每一项按 <see cref="TourTuning.ComponentCap"/> 截断，最后按评分上限截断。
    /// dev 没有角色与生效组合，角色项恒 0，组合项不接；正式口径由模拟层负责。
    /// </summary>
    public int TourScore(int tourHandle)
    {
        if (!Content.Tours.Contains(tourHandle))
        {
            return 0;
        }

        TourDef def = Content.Tours[tourHandle];
        TourTuning tuning = Content.Tuning.Tour;
        int score = def.ScoreBase;
        score += Math.Min(tuning.ComponentCap, Math.Max(0, def.Appeal));
        score += Math.Min(tuning.ComponentCap, Math.Max(0, def.Popular));
        score += Math.Min(
            tuning.ComponentCap,
            World.Count<Building>() * tuning.RebuildBuildingScore);
        score += Math.Min(
            tuning.ComponentCap,
            AverageCharacterSatisfaction() / Math.Max(1, tuning.RebuildCharacterDivisor));
        return Math.Clamp(score, 0, tuning.ScoreCap);
    }

    /// <summary>已发现观光点的吸引力合计；未发现的点不计入。</summary>
    public int TourAppeal()
    {
        int total = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (IsTourDiscovered(handle))
            {
                total += Math.Max(0, Content.Tours[handle].Appeal);
            }
        }

        return total;
    }

    public bool IsTourDiscovered(int tourHandle) =>
        Content.Tours.Contains(tourHandle)
        && _owner.TourStateOf(tourHandle).Phase != TourPhase.Unfound;

    /// <summary>从未执行过不冷却；冷却月数按绝对月序号比较，跨年不会回绕。</summary>
    public bool IsTourOnCooldown(int tourHandle)
    {
        if (!Content.Tours.Contains(tourHandle))
        {
            return false;
        }

        TourDef def = Content.Tours[tourHandle];
        TourState state = _owner.TourStateOf(tourHandle);
        if (state.Phase == TourPhase.Unfound
            || state.LastExecMonth < 0
            || def.CooldownMonths <= 0)
        {
            return false;
        }

        long monthIndex = _owner.Calendar.MonthIndex(Tick);
        return monthIndex < (long)state.LastExecMonth + def.CooldownMonths;
    }

    public int FoundCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (IsTourDiscovered(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int FinishedCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (Content.Tours.Contains(handle)
                && _owner.TourStateOf(handle).Phase == TourPhase.Finished)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>dev 没有角色内容，平均满足度固定为 0。</summary>
    public int AverageCharacterSatisfaction() => 0;

    // —— IContestRules ——

    /// <summary>本月是否开放：本月记录存在且不是隐藏阶段；已评后仍算本月赛事。</summary>
    public bool IsOpen(int contestHandle)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return false;
        }

        ContestState state = _owner.ContestStateOf(contestHandle);
        long monthIndex = _owner.Calendar.MonthIndex(Tick);
        return state.Phase != ContestPhase.Hidden
            && state.LastMonthIndex == monthIndex;
    }

    public bool IsEntered(int contestHandle)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return false;
        }

        ContestPhase phase = _owner.ContestStateOf(contestHandle).Phase;
        return phase is ContestPhase.Entered or ContestPhase.Judged;
    }

    public bool IsJudged(int contestHandle) =>
        Content.Contests.Contains(contestHandle)
        && _owner.ContestStateOf(contestHandle).Phase == ContestPhase.Judged;

    /// <summary>
    /// 第 N 位对手的分数：没有评分表时按底分 + 确定性浮动。
    /// 随机量由「赛事 id + 月序号 + 对手下标」的 FNV-1a 种子驱动。
    /// </summary>
    public int RivalScore(int contestHandle, int monthIndex, int rivalIndex)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return 0;
        }

        ContestDef def = Content.Contests[contestHandle];
        if (rivalIndex < 0 || rivalIndex >= ContestRivalCount(def))
        {
            return 0;
        }

        int spread = Math.Max(0, def.RivalSpread);
        uint seed = DevSimulation.Fnv1a(def.Id + ":" + monthIndex + ":" + rivalIndex);
        int roll = spread > 0 ? (int)(seed % (uint)(spread + 1)) : 0;
        return Math.Max(0, def.RivalBaseScore + roll);
    }

    /// <summary>名次 = 1 + 分数严格高于玩家的对手数（同分对手排在玩家之后）。</summary>
    public int RankOf(int contestHandle, int monthIndex, int playerScore)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return 0;
        }

        ContestDef def = Content.Contests[contestHandle];
        int rank = 1;
        int count = ContestRivalCount(def);
        for (int i = 0; i < count; i++)
        {
            if (RivalScore(contestHandle, monthIndex, i) > playerScore)
            {
                rank++;
            }
        }

        return rank;
    }

    /// <summary>对手数：有评分表按行数，否则按 RivalCount，统一受 RivalCountMax 截断。</summary>
    internal int ContestRivalCount(ContestDef def)
    {
        int count = def.Judgement.Count > 0 && def.RivalTaste.Count > 0
            ? def.RivalTaste.Count
            : def.RivalCount;
        return Math.Clamp(count, 0, Math.Max(0, Content.Tuning.Contest.RivalCountMax));
    }

    /// <summary>已夺冠赛事给该作物的人气加成百分比合计。</summary>
    public int CropPopularBonus(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        int total = 0;
        for (int handle = 0; handle < Content.Contests.Count; handle++)
        {
            ContestDef def = Content.Contests[handle];
            if (string.Equals(def.Crop, cropId, StringComparison.Ordinal)
                && _owner.ContestStateOf(handle).Won)
            {
                total += Math.Max(0, def.PopularBonusPercent);
            }
        }

        return total;
    }

    // —— IProductionRules ——

    public int AnimalCount(int animalHandle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = World.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            if (World.Get<Animal>(animals[i]).AnimalHandle == animalHandle)
            {
                count++;
            }
        }

        return count;
    }

    public int HungryAnimalCount(int animalHandle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = World.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            Animal animal = World.Get<Animal>(animals[i]);
            if (animal.AnimalHandle == animalHandle && animal.FeedCycles <= 0)
            {
                count++;
            }
        }

        return count;
    }

    public long FeedUnitsNeeded(int animalHandle)
    {
        if (!Content.Animals.Contains(animalHandle))
        {
            return 0;
        }

        AnimalDef def = Content.Animals[animalHandle];
        return string.IsNullOrEmpty(def.FeedCrop) || def.FeedUnits <= 0
            ? 0
            : (long)def.FeedUnits * HungryAnimalCount(animalHandle);
    }

    public bool IsNodeReady(int nodeHandle) =>
        World.TryFind<GatherNode>(nodeHandle, out EntityId node)
        && World.Get<GatherNode>(node).Remaining > 0;

    public int NodeRemaining(int nodeHandle) =>
        World.TryFind<GatherNode>(nodeHandle, out EntityId node)
            ? World.Get<GatherNode>(node).Remaining
            : 0;

    public long NodeTicksUntilRegrow(int nodeHandle)
    {
        if (!World.TryFind<GatherNode>(nodeHandle, out EntityId entity))
        {
            return -1;
        }

        GatherNode node = World.Get<GatherNode>(entity);
        if (node.Remaining > 0 || node.RegrowTick <= 0)
        {
            return -1;
        }

        return Math.Max(0, node.RegrowTick - Tick);
    }

    public int VehicleCapacity(EntityId vehicle)
    {
        if (!World.TryGet(vehicle, out Vehicle state)
            || !Content.Vehicles.Contains(state.VehicleHandle))
        {
            return 0;
        }

        VehicleDef definition = Content.Vehicles[state.VehicleHandle];
        int maxLevel = Math.Max(1, definition.MaxLevel);
        int level = Math.Clamp(state.Level, 1, maxLevel);
        return definition.Capacity + (level - 1) * definition.UpgradeCapacity;
    }

    public long VehicleUpgradeCost(EntityId vehicle)
    {
        if (!World.TryGet(vehicle, out Vehicle state)
            || !Content.Vehicles.Contains(state.VehicleHandle))
        {
            return -1;
        }

        VehicleDef definition = Content.Vehicles[state.VehicleHandle];
        if (state.Level >= Math.Max(1, definition.MaxLevel))
        {
            return -1;
        }

        return definition.UpgradeCost * Math.Max(1, state.Level);
    }
}
