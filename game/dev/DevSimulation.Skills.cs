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

    /// <summary>新档首次上架：RefreshCount = 0，NextRefreshTick 从 0 起算一个刷新周期。</summary>
    private void InitializeSkillShop()
    {
        _skillShopId = _world.Create();
        _grantOrder.Clear();
        _grantedTicks.Clear();
        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        _world.Add(_skillShopId, new SkillShopState
        {
            RefreshCount = 0,
            NextRefreshTick = period,
        });
        RerollSkillShop(0);
    }

    private void SetSkillShopState(long refreshCount, long nextRefreshTick)
    {
        _world.Set(_skillShopId, new SkillShopState
        {
            RefreshCount = refreshCount,
            NextRefreshTick = nextRefreshTick,
        });
    }

    private void ClearSkillOffers()
    {
        for (int i = 0; i < _skillOfferIds.Count; i++)
        {
            _world.Destroy(_skillOfferIds[i]);
        }

        _skillOfferIds.Clear();
    }

    /// <summary>按刷新序号确定性重掷货架；返回实际上架的技能数（空槽不计）。</summary>
    private int RerollSkillShop(long refreshCount)
    {
        ClearSkillOffers();
        int[] handles = DrawSkillOffers(refreshCount);
        int offers = 0;
        for (int slot = 0; slot < handles.Length; slot++)
        {
            int handle = handles[slot];
            var offer = new SkillOffer
            {
                Slot = slot,
                SkillHandle = handle,
                Price = handle >= 0 ? _content.Skills[handle].Price : 0,
                Sold = false,
            };
            if (handle >= 0)
            {
                offers++;
            }

            int entity = _world.Create();
            _world.Add(entity, offer);
            _skillOfferIds.Add(entity);
        }

        return offers;
    }

    /// <summary>
    /// 以 RefreshCount 为种子、按「基础权重 × 稀有度权重」不放回抽槽位数。
    /// 排除已拥有与 Weight ≤ 0 的技能；候选不足时剩余槽位为 -1。
    /// </summary>
    private int[] DrawSkillOffers(long refreshCount)
    {
        int slotCount = Math.Max(1, _content.SkillShop.SlotCount);
        var picks = new int[slotCount];
        for (int i = 0; i < picks.Length; i++)
        {
            picks[i] = -1;
        }

        IReadOnlyList<int> rarityBp = _content.SkillShop.RarityWeightBp;
        var candidates = new List<(int Handle, long Weight)>();
        for (int handle = 0; handle < _content.Skills.Count; handle++)
        {
            SkillDef def = _content.Skills[handle];
            if (def.Weight <= 0 || _grantedTicks.ContainsKey(handle))
            {
                continue;
            }

            int rarity = (int)def.Rarity;
            if (rarityBp is null || rarity < 0 || rarity >= rarityBp.Count)
            {
                continue;
            }

            long weight = (long)def.Weight * rarityBp[rarity];
            if (weight <= 0)
            {
                continue;
            }

            candidates.Add((handle, weight));
        }

        // SplitMix64：同一 RefreshCount 必得同一组货架，不依赖 System.Random 的实现细节。
        ulong rng = unchecked(((ulong)refreshCount * 0x9E3779B97F4A7C15UL) + 0xD1B54A32D192ED03UL);
        for (int slot = 0; slot < slotCount && candidates.Count > 0; slot++)
        {
            long total = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                total += candidates[i].Weight;
            }

            long pick = (long)(NextRandom(ref rng) % (ulong)total);
            int chosen = 0;
            long accumulated = 0;
            for (; chosen < candidates.Count; chosen++)
            {
                accumulated += candidates[chosen].Weight;
                if (pick < accumulated)
                {
                    break;
                }
            }

            if (chosen >= candidates.Count)
            {
                chosen = candidates.Count - 1;
            }

            picks[slot] = candidates[chosen].Handle;
            candidates.RemoveAt(chosen);
        }

        return picks;
    }

    private static ulong NextRandom(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }

    private int FindShopSlot(int skillHandle)
    {
        for (int slot = 0; slot < _skillOfferIds.Count; slot++)
        {
            SkillOffer offer = SkillOfferAt(slot);
            if (!offer.Sold && offer.SkillHandle == skillHandle)
            {
                return slot;
            }
        }

        return -1;
    }

    private CommandResult ValidateBuySkill(BuySkill buy)
    {
        if (!_content.Skills.TryGet(buy.SkillId, out SkillDef _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_grantedTicks.ContainsKey(handle))
        {
            return CommandResult.Fail(CommandError.SkillAlreadyGranted);
        }

        int slot = FindShopSlot(handle);
        if (slot < 0)
        {
            return CommandResult.Fail(CommandError.SkillNotInShop);
        }

        long price = SkillOfferAt(slot).Price;
        if (_gold < price)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, price - _gold);
        }

        return CommandResult.Ok(-price, new EntityId(_skillOfferIds[slot]), slot);
    }

    /// <summary>系统/调试入口：直接授予技能，不经过货架、不扣费。</summary>
    private CommandResult GrantSkillNow(GrantSkill grant)
    {
        _content.Skills.TryGet(grant.SkillId, out SkillDef _, out int handle);
        _grantedTicks[handle] = _tick;
        _grantOrder.Add(handle);
        int entity = _world.Create();
        _world.Add(entity, new SkillGrant { SkillHandle = handle, AcquiredTick = _tick });
        Emit(new SkillGranted(_tick, ++_seq, handle, false, 0));
        return CommandResult.Ok(entity: new EntityId(entity));
    }

    private CommandResult BuySkillFromShop(BuySkill buy)
    {
        _content.Skills.TryGet(buy.SkillId, out SkillDef _, out int handle);
        int slot = FindShopSlot(handle);
        SkillOffer offer = SkillOfferAt(slot);
        offer.Sold = true;
        _world.Set(_skillOfferIds[slot], offer);

        _grantedTicks[handle] = _tick;
        _grantOrder.Add(handle);
        int grant = _world.Create();
        _world.Add(grant, new SkillGrant { SkillHandle = handle, AcquiredTick = _tick });

        SetGold(_gold - offer.Price);
        Emit(new SkillGranted(_tick, ++_seq, handle, true, offer.Price));
        return CommandResult.Ok(-offer.Price, new EntityId(_skillOfferIds[slot]), slot);
    }

    /// <summary>付费立即重掷：扣刷新费、RefreshCount++、货架清零已售、下次刷新顺延一个周期。</summary>
    private CommandResult RefreshSkillShopNow(bool paid)
    {
        long cost = paid ? _content.SkillShop.RefreshCost : 0;
        if (paid && _gold < cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, cost - _gold);
        }

        SkillShopState state = ShopStateTyped;
        long count = state.RefreshCount + 1;
        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        SetSkillShopState(count, _tick + period);
        int offers = RerollSkillShop(count);

        if (cost > 0)
        {
            SetGold(_gold - cost);
        }

        Emit(new SkillShopRefreshed(_tick, ++_seq, paid, cost, offers));
        return CommandResult.Ok(-cost, default, offers);
    }
}
