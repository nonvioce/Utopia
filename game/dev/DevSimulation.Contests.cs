using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    /// <summary>报名：只允许在 Phase = Open 时扣费；已报名/已评都按未开放处理。</summary>
    private CommandResult ValidateEnterContest(EnterContest enter)
    {
        if (!_content.Contests.TryGet(enter.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        if (state.Phase != ContestPhase.Open)
        {
            return CommandResult.Fail(CommandError.ContestNotOpen);
        }

        if (_gold < def.EntryFee)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.EntryFee - _gold);
        }

        return CommandResult.Ok(-def.EntryFee);
    }

    private CommandResult EnterContestNow(EnterContest enter)
    {
        if (!_content.Contests.TryGet(enter.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        SetContestState(handle, new ContestState
        {
            ContestHandle = handle,
            Phase = ContestPhase.Entered,
            LastMonthIndex = monthIndex,
            EnteredTick = _tick,
            Score = state.Score,
            Quality = state.Quality,
            PrizeGold = state.PrizeGold,
            Rank = state.Rank,
            RivalCount = state.RivalCount,
            Won = state.Won,
        });
        SetGold(_gold - def.EntryFee);
        Emit(new ContestEntered(_tick, ++_seq, handle, def.EntryFee));
        return CommandResult.Ok(-def.EntryFee);
    }

    /// <summary>提交：内容 → 已评 → 未报名 → 库存，与契约失败码一一对应。</summary>
    private CommandResult ValidateSubmitContest(SubmitContest submit)
    {
        if (!_content.Contests.TryGet(submit.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        if (state.Phase == ContestPhase.Judged)
        {
            return CommandResult.Fail(CommandError.AlreadyJudged);
        }

        if (state.Phase != ContestPhase.Entered)
        {
            return CommandResult.Fail(CommandError.NotEntered);
        }

        int required = Math.Max(0, def.RequiredUnits);
        int stock = StockOf(def.Crop);
        if (stock < required)
        {
            return CommandResult.Fail(CommandError.NotEnoughProduce, required - stock);
        }

        return CommandResult.Ok();
    }

    private CommandResult SubmitContestNow(SubmitContest submit)
    {
        if (!_content.Contests.TryGet(submit.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        int required = Math.Max(0, def.RequiredUnits);
        int quality = Math.Max(0, QualityOf(def.Crop));
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        int score = ContestPlayerScore(def, quality, monthIndex);
        int rivalCount = _rules.ContestRivalCount(def);
        int rank = _rules.Contests.RankOf(handle, monthIndex, score);
        long prize = ContestPrize(def, score, rank);
        bool won = rank == 1 && score >= def.MinScore;

        // 提交即从仓库取货：dev 每作物一摞，数量与品质在扣除前一次取出。
        AddToBarn(def.Crop, -required);
        int monthNow = (int)_calendar.MonthIndex(_tick);
        SetContestState(handle, new ContestState
        {
            ContestHandle = handle,
            Phase = ContestPhase.Judged,
            LastMonthIndex = monthNow,
            EnteredTick = state.EnteredTick,
            Score = score,
            Quality = quality,
            PrizeGold = prize,
            Rank = rank,
            RivalCount = rivalCount,
            Won = state.Won || won,
        });

        SetGold(_gold + prize);
        int entity = _contestStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        Emit(new ContestJudged(
            _tick,
            ++_seq,
            handle,
            score,
            quality,
            rank,
            prize,
            rivalCount,
            won));
        return CommandResult.Ok(prize, new EntityId(entity), rank);
    }

    /// <summary>
    /// 玩家得分：口味基数 + 作品基础分，乘品质加成，再加确定性随机量。
    /// 随机量上限来自 <see cref="ContestTuning"/>，种子只用「赛事 id + 月序号」。
    /// </summary>
    private int ContestPlayerScore(ContestDef def, int quality, int monthIndex)
    {
        ContestTuning tuning = _content.Tuning.Contest;
        int tasteBase = ContestTasteBase(def);
        long baseScore = Math.Max(0, tasteBase)
            + (long)Math.Max(0, def.ScorePerUnit) * Math.Max(0, def.RequiredUnits);
        int qualityBp = 10000 + Math.Max(0, quality) * Math.Max(0, def.QualityBonusBp);
        baseScore = baseScore * qualityBp / 10000;

        bool element = def.Type is >= ContestType.Element0 and <= ContestType.Element7;
        int cap = Math.Max(0, element ? tuning.PlayerRandomElement : tuning.PlayerRandomTaste);
        uint seed = Fnv1a(def.Id + ":" + monthIndex + ":player");
        int random = cap > 0 ? (int)(seed % (uint)(cap + 1)) : 0;
        long score = baseScore + random;
        return (int)Math.Clamp(score, 0, int.MaxValue);
    }

    /// <summary>按计分维度取口味基数；元素型需要 8 维表，dev 内容不启用，按 0 计。</summary>
    private int ContestTasteBase(ContestDef def)
    {
        if (!_content.Crops.TryGet(def.Crop, out CropDef crop, out _) || crop is null)
        {
            return 0;
        }

        IReadOnlyList<int> taste = crop.Taste;
        int sum = 0;
        for (int i = 0; i < Math.Min(4, taste.Count); i++)
        {
            sum += Math.Max(0, Math.Min(_content.Tuning.Contest.TasteClamp, taste[i]));
        }

        return def.Type switch
        {
            ContestType.TasteSum or ContestType.TasteSumAlt => sum,
            ContestType.Taste0 => TasteAt(taste, 0),
            ContestType.Taste1 => TasteAt(taste, 1),
            ContestType.Taste2 => TasteAt(taste, 2),
            ContestType.Taste3 => TasteAt(taste, 3),
            _ => 0,
        };
    }

    private int TasteAt(IReadOnlyList<int> taste, int index) =>
        index < taste.Count
            ? Math.Max(0, Math.Min(_content.Tuning.Contest.TasteClamp, taste[index]))
            : 0;

    /// <summary>奖金：低于获奖线为 0，否则按名次取对应比例。</summary>
    private long ContestPrize(ContestDef def, int score, int rank)
    {
        if (score < def.MinScore)
        {
            return 0;
        }

        ContestTuning tuning = _content.Tuning.Contest;
        int bp = rank switch
        {
            1 => tuning.PrizeRank1Bp,
            2 => def.SecondPrizeBp,
            3 => def.ThirdPrizeBp,
            _ => tuning.PrizeOtherBp,
        };
        return Math.Max(0, def.PrizeGold) * Math.Max(0, bp) / 10000;
    }

    private void SetContestState(int handle, ContestState state)
    {
        if (_contestStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, state);
        }
    }

    /// <summary>跨月把本月赛事重置为 Open（保留夺冠记录），并逐场广播开放事件。</summary>
    private void AdvanceContests()
    {
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            ContestState state = ContestStateOf(handle);
            if (state.LastMonthIndex >= monthIndex)
            {
                continue;
            }

            SetContestState(handle, new ContestState
            {
                ContestHandle = handle,
                Phase = ContestPhase.Open,
                LastMonthIndex = monthIndex,
                EnteredTick = 0,
                Score = 0,
                Quality = 0,
                PrizeGold = 0,
                Rank = 0,
                RivalCount = 0,
                Won = state.Won,
            });
            Emit(new ContestOpened(_tick, ++_seq, handle));
        }
    }

    private CommandResult ValidateChooseStory(ChooseStory choose)
    {
        if (!_content.Stories.TryGet(choose.StoryId, out StoryDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_storyStateIds.TryGetValue(handle, out int entity)
            || !_world.TryGet(new EntityId(entity), out StoryState state))
        {
            return CommandResult.Fail(CommandError.StoryNotAvailable);
        }

        if (state.Resolved)
        {
            return CommandResult.Fail(CommandError.StoryResolved);
        }

        IReadOnlyList<StoryChoiceDef> choices = ChoicesOf(definition, state.NodeIndex);
        return choose.ChoiceIndex < 0 || choose.ChoiceIndex >= choices.Count
            ? CommandResult.Fail(CommandError.InvalidChoice)
            : CommandResult.Ok();
    }
}
