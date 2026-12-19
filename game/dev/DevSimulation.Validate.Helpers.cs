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

    private CommandResult ValidateStartFactory(StartFactoryJob start)
    {
        if (!_content.FactoryRecipes.TryGet(start.RecipeId, out FactoryRecipeDef recipe, out int recipeHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsRecipeAllowed(recipeHandle))
        {
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        if (!_content.Buildings.TryGetHandle(recipe.Building, out _))
        {
            return CommandResult.Fail(CommandError.InvalidRecipe);
        }

        if (!TryFindBuilding(recipe.Building, out GridPosition origin, out _))
        {
            return CommandResult.Fail(CommandError.BuildingRequired);
        }

        if (ActiveJobAt(origin) is not null)
        {
            // dev 的加工坊一次只跑一个作业；正式模拟层若有排队规则以契约为准。
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            if (!_content.Crops.TryGetHandle(input.Crop, out int cropHandle))
            {
                return CommandResult.Fail(CommandError.InvalidRecipe);
            }

            int stock = StockOf(input.Crop);
            if (stock < input.Units)
            {
                return CommandResult.Fail(
                    CommandError.MissingIngredient,
                    required: input.Units - stock,
                    subject: cropHandle);
            }
        }

        return CommandResult.Ok(amount: recipe.OutputUnits);
    }

    /// <summary>
    /// 组合配方校验：内容 → 执照 → 配方结构 → 两组原料 → 金币。
    /// 与契约失败码一一对应，表现层只消费失败码，不重复规则。
    /// </summary>
    private CommandResult ValidateCombine(Combine combine)
    {
        if (!_content.CombinationRecipes.TryGet(
                combine.RecipeId, out CombinationRecipeDef recipe, out int recipeHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsCombinationAllowed(recipeHandle))
        {
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        if (recipe.Inputs.Count != 2
            || recipe.OutputUnits <= 0
            || !_content.Crops.TryGetHandle(recipe.OutputCrop, out _))
        {
            return CommandResult.Fail(CommandError.InvalidRecipe);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            if (input.Units <= 0 || !_content.Crops.TryGetHandle(input.Crop, out int cropHandle))
            {
                return CommandResult.Fail(CommandError.InvalidRecipe);
            }

            int stock = StockOf(input.Crop);
            if (stock < input.Units)
            {
                return CommandResult.Fail(
                    CommandError.MissingIngredient,
                    required: input.Units - stock,
                    subject: cropHandle);
            }
        }

        if (_gold < recipe.GoldCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, recipe.GoldCost - _gold);
        }

        return CommandResult.Ok(amount: recipe.OutputUnits);
    }

    private CommandResult ValidateFeed(FeedAnimals feed)
    {
        if (!_content.Animals.TryGet(feed.AnimalId, out AnimalDef animal, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int count = CountAnimals(handle);
        if (count == 0)
        {
            return CommandResult.Fail(CommandError.NoAnimals);
        }

        if (string.IsNullOrEmpty(animal.FeedCrop) || animal.FeedUnits <= 0
            || !_content.Crops.TryGetHandle(animal.FeedCrop, out int feedHandle))
        {
            return CommandResult.Fail(CommandError.FeedNotConfigured);
        }

        long needed = (long)animal.FeedUnits * count;
        int stock = StockOf(animal.FeedCrop);
        if (stock < needed)
        {
            return CommandResult.Fail(
                CommandError.MissingFeed,
                required: needed - stock,
                subject: feedHandle);
        }

        return CommandResult.Ok(amount: count);
    }

    private CommandResult ValidateBuyAnimal(BuyAnimal buy)
    {
        if (!_content.Animals.TryGet(buy.AnimalId, out AnimalDef animal, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_gold < animal.BuyCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, animal.BuyCost - _gold);
        }

        if (!TryFindPenCell(out _))
        {
            return CommandResult.Fail(CommandError.NoFreeCell);
        }

        return CommandResult.Ok(-animal.BuyCost);
    }

    private CommandResult ValidateBuyItem(BuyItem buy)
    {
        if (!_content.Items.TryGet(buy.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int units = ItemUnitsOf(handle);
        if (item.HaveMax > 0 && units >= item.HaveMax)
        {
            return CommandResult.Fail(CommandError.ItemCapReached, required: item.HaveMax);
        }

        if (_gold < item.Price)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, item.Price - _gold);
        }

        return CommandResult.Ok(-item.Price, amount: units + 1);
    }

    private CommandResult ValidateUseItem(UseItem use)
    {
        if (!_content.Items.TryGet(use.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (ItemUnitsOf(handle) <= 0)
        {
            return CommandResult.Fail(CommandError.ItemOutOfStock);
        }

        int affected = CountCropPlots();
        return affected > 0
            ? CommandResult.Ok(amount: affected)
            : CommandResult.Fail(CommandError.NoCropInField);
    }

    /// <summary>
    /// 单地块使用校验：内容 → 持有 → 是不是地块 → 地块有没有作物。
    /// 无作物与全田版一致，不消耗道具；成功时 <c>Amount = 1</c>。
    /// </summary>
    private CommandResult ValidateUseItemAt(UseItemAt use)
    {
        if (!_content.Items.TryGet(use.ItemId, out ItemDef _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (ItemUnitsOf(handle) <= 0)
        {
            return CommandResult.Fail(CommandError.ItemOutOfStock);
        }

        if (!_world.TryGet(use.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: use.Plot);
        }

        if (!_world.Has<Crop>(use.Plot))
        {
            return CommandResult.Fail(CommandError.NoCropInField, entity: use.Plot);
        }

        return CommandResult.Ok(amount: 1);
    }

    private CommandResult ValidateGrantItem(GrantItem grant)
    {
        if (!_content.Items.TryGet(grant.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (grant.Units <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        int units = ItemUnitsOf(handle);
        if (item.HaveMax > 0 && units + grant.Units > item.HaveMax)
        {
            return CommandResult.Fail(CommandError.ItemCapReached, required: item.HaveMax);
        }

        return CommandResult.Ok(amount: units + grant.Units);
    }

    private CommandResult ValidateAcceptRequest(AcceptRequest accept)
    {
        if (!_content.Requests.TryGet(accept.RequestId, out _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase != RequestPhase.Available)
        {
            // 已接、已完成、已过期、未上架都归为「当前不可接」。
            return CommandResult.Fail(CommandError.RequestNotAvailable);
        }

        return CommandResult.Ok();
    }

    private CommandResult ValidateDeliverRequestAll(DeliverRequestAll deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase == RequestPhase.Finished)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        if (runtime.Phase != RequestPhase.Accepted)
        {
            return CommandResult.Fail(CommandError.RequestNotAccepted);
        }

        int deliverable = DeliverableUnits(def, runtime);
        return deliverable > 0
            ? CommandResult.Ok(amount: deliverable)
            : CommandResult.Fail(CommandError.NothingToDeliver);
    }

    /// <summary>当前仓库里能交出的总量：逐项取「还差多少」与库存的较小值。</summary>
    private int DeliverableUnits(RequestDef def, RequestRuntime runtime)
    {
        int total = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            int remaining = Math.Max(0, requirement.Units - delivered);
            total += Math.Min(remaining, StockOf(requirement.Crop));
        }

        return total;
    }
}
