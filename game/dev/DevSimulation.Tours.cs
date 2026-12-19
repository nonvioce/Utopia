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

    /// <summary>
    /// 发现条件：建筑总数（工地不计）、指定已建成建筑、仓库指定作物三项全部满足。
    /// 表现层不复制这套判定，只调用 <see cref="DiscoverTours"/>。
    /// </summary>
    private bool TourDiscoverable(TourDef def)
    {
        if (def.MinBuildings > 0 && _world.Count<Building>() < def.MinBuildings)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.DiscoverBuilding)
            && !TryFindBuilding(def.DiscoverBuilding, out _, out _))
        {
            return false;
        }

        return string.IsNullOrEmpty(def.DiscoverCrop) || StockOf(def.DiscoverCrop) > 0;
    }

    private CommandResult DiscoverToursNow()
    {
        int found = 0;
        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            TourState state = TourStateOf(handle);
            if (state.Phase != TourPhase.Unfound || !TourDiscoverable(_content.Tours[handle]))
            {
                continue;
            }

            SetTourState(handle, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Found,
                ExecNum = state.ExecNum,
                BestScore = state.BestScore,
                LastExecMonth = state.LastExecMonth,
            });
            Emit(new TourDiscovered(_tick, ++_seq, handle));
            found++;
        }

        return CommandResult.Ok(amount: found);
    }

    /// <summary>观光校验：内容 → 已发现 → 冷却 → 金币，与契约失败码一一对应。</summary>
    private CommandResult ValidateExecuteTour(ExecuteTour tour)
    {
        if (!_content.Tours.TryGet(tour.TourId, out TourDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        TourState state = TourStateOf(handle);
        if (state.Phase == TourPhase.Unfound)
        {
            return CommandResult.Fail(CommandError.TourNotFound);
        }

        if (_rules.Tours.IsTourOnCooldown(handle))
        {
            return CommandResult.Fail(CommandError.TourOnCooldown);
        }

        if (_gold < def.ExecCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.ExecCost - _gold);
        }

        return CommandResult.Ok(-def.ExecCost);
    }

    private CommandResult ExecuteTourNow(ExecuteTour tour)
    {
        _content.Tours.TryGet(tour.TourId, out TourDef def, out int handle);
        int entity = _tourStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        TourState state = TourStateOf(handle);
        int score = _rules.Tours.TourScore(handle);

        // 金币、研究点与道具都用同一颗确定性种子：同一局面与执行次数必得同一结果。
        ulong rng = TourRollSeed(handle, state.ExecNum);
        long moneyLow = Math.Max(0, def.MoneyMin);
        long moneyHigh = Math.Max(moneyLow, def.MoneyMax);
        long money = moneyLow + (long)(NextRandom(ref rng) % (ulong)(moneyHigh - moneyLow + 1));

        int research = 0;
        if (def.RatioResearchPoint > 0
            && (int)(NextRandom(ref rng) % 100UL) < def.RatioResearchPoint)
        {
            int researchLow = Math.Max(0, def.ResearchMin);
            int researchHigh = Math.Max(researchLow, def.ResearchMax);
            research = researchLow
                + (int)(NextRandom(ref rng) % (ulong)(researchHigh - researchLow + 1));
        }

        int itemHandle = -1;
        int itemUnits = 0;
        if (def.RatioItem > 0
            && def.DropItems.Count > 0
            && (int)(NextRandom(ref rng) % 100UL) < def.RatioItem)
        {
            int rollRange = Math.Max(1, _content.Tuning.Tour.DropRollRange);
            int roll = (int)(NextRandom(ref rng) % (ulong)rollRange);
            int cumulative = 0;
            for (int i = 0; i < def.DropItems.Count; i++)
            {
                TourDropDef drop = def.DropItems[i];
                cumulative += Math.Max(0, drop.ThresholdPercent);
                if (roll < cumulative
                    && _content.Items.TryGetHandle(drop.ItemId, out int droppedHandle))
                {
                    itemHandle = droppedHandle;
                    itemUnits = 1;
                    break;
                }
            }
        }

        long goldDelta = money + research - def.ExecCost;
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        if (entity != 0)
        {
            _world.Set(entity, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Finished,
                ExecNum = state.ExecNum + 1,
                BestScore = Math.Max(state.BestScore, score),
                LastExecMonth = monthIndex,
            });
        }

        SetGold(_gold + goldDelta);
        if (itemHandle >= 0)
        {
            SetItemUnits(itemHandle, ItemUnitsOf(itemHandle) + itemUnits);
        }

        Emit(new TourExecuted(
            _tick,
            ++_seq,
            handle,
            score,
            goldDelta,
            research,
            itemHandle,
            itemUnits));
        return CommandResult.Ok(goldDelta, new EntityId(entity), score);
    }

    private void SetTourState(int handle, TourState state)
    {
        if (_tourStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, state);
        }
    }

    /// <summary>SplitMix64 种子：tick、句柄、已执行次数三者混合，不依赖 System.Random。</summary>
    private ulong TourRollSeed(int handle, int execNum)
    {
        ulong seed = (ulong)(handle + 1) * 0x9E3779B97F4A7C15UL;
        seed ^= (ulong)(execNum + 1) * 0xBF58476D1CE4E5B9UL;
        seed ^= (ulong)(_tick + 1) * 0x94D049BB133111EBUL;
        return seed == 0 ? 1UL : seed;
    }

    /// <summary>FNV-1a：评鉴玩家/对手随机量共用，输入是 UTF-8 文本，跨平台结果一致。</summary>
    internal static uint Fnv1a(string text)
    {
        uint hash = 2166136261u;
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 16777619u;
        }

        return hash;
    }
}
