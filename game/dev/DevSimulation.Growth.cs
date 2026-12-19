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

    /// <summary>执照校验：内容 → 是否已解锁 → 金币。默认解锁的执照也走同一失败码。</summary>
    private CommandResult ValidatePurchaseLicense(PurchaseLicense license)
    {
        if (!_content.Licenses.TryGet(license.LicenseId, out LicenseDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsLicenseUnlocked(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyUnlocked);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult PurchaseLicenseNow(PurchaseLicense license)
    {
        _content.Licenses.TryGet(license.LicenseId, out LicenseDef def, out int handle);
        int entity = _licenseStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new LicenseState { LicenseHandle = handle, Unlocked = true });
        }

        SetGold(_gold - def.Cost);
        Emit(new LicensePurchased(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>研究校验：内容 → 已完成 → 前置未满足 → 金币；顺序与契约失败码一一对应。</summary>
    private CommandResult ValidatePurchaseResearch(PurchaseResearch research)
    {
        if (!_content.Research.TryGet(research.ResearchId, out ResearchDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsResearchUnlocked(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyUnlocked);
        }

        if (!_rules.IsResearchPrerequisiteMet(handle))
        {
            return CommandResult.Fail(CommandError.PrerequisiteNotMet);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult PurchaseResearchNow(PurchaseResearch research)
    {
        _content.Research.TryGet(research.ResearchId, out ResearchDef def, out int handle);
        int entity = _researchStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new ResearchState { ResearchHandle = handle, Unlocked = true });
        }

        SetGold(_gold - def.Cost);
        Emit(new ResearchPurchased(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>场所校验：内容 → 已开放 → 开放条件 → 金币；条件判定全部交给 Rules.Unlocks。</summary>
    private CommandResult ValidateOpenPlace(OpenPlace place)
    {
        if (!_content.Places.TryGet(place.PlaceId, out PlaceDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsPlaceOpened(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyOpened);
        }

        if (!_rules.ArePlaceConditionsMet(handle))
        {
            return CommandResult.Fail(CommandError.ConditionsNotMet);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult OpenPlaceNow(OpenPlace place)
    {
        _content.Places.TryGet(place.PlaceId, out PlaceDef def, out int handle);
        int entity = _placeStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new PlaceState { PlaceHandle = handle, Phase = PlacePhase.Opened });
        }

        SetGold(_gold - def.Cost);
        Emit(new PlaceOpened(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>
    /// 投资校验：内容 → 已入股且不允许追加 → 金币。允许追加由内容表的
    /// <see cref="InvestmentDef.CostUpPercent"/> 决定（大于 0 才可追加）。
    /// </summary>
    private CommandResult ValidatePurchaseInvestment(PurchaseInvestment purchase)
    {
        if (!_content.Investments.TryGet(
                purchase.InvestmentId,
                out InvestmentDef def,
                out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (InvestmentShares(handle) > 0 && def.CostUpPercent <= 0)
        {
            return CommandResult.Fail(CommandError.AlreadyInvested);
        }

        long cost = _rules.Economy.InvestmentCost(handle);
        if (_gold < cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, cost - _gold);
        }

        return CommandResult.Ok(-cost);
    }

    private CommandResult PurchaseInvestmentNow(PurchaseInvestment purchase)
    {
        _content.Investments.TryGet(
            purchase.InvestmentId,
            out InvestmentDef def,
            out int handle);
        long cost = _rules.Economy.InvestmentCost(handle);
        int shares = InvestmentShares(handle) + 1;
        int entity = _investmentStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        int lastPaidMonth = -1;
        if (entity != 0 && _world.TryGet(new EntityId(entity), out InvestmentState current))
        {
            lastPaidMonth = current.LastPaidMonth;
        }

        if (entity != 0)
        {
            _world.Set(entity, new InvestmentState
            {
                InvestmentHandle = handle,
                Invested = true,
                ExecCount = shares,
                LastPaidMonth = lastPaidMonth,
            });
        }

        SetGold(_gold - cost);
        Emit(new InvestmentPurchased(_tick, ++_seq, handle, shares, cost));
        return CommandResult.Ok(-cost, new EntityId(entity), shares);
    }
}
