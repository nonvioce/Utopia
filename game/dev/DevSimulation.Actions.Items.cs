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

    private CommandResult StartFactory(StartFactoryJob start)
    {
        _content.FactoryRecipes.TryGet(start.RecipeId, out FactoryRecipeDef recipe, out int recipeHandle);
        if (!TryFindBuilding(recipe.Building, out GridPosition origin, out _))
        {
            return CommandResult.Fail(CommandError.BuildingRequired);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            AddToBarn(recipe.Inputs[i].Crop, -recipe.Inputs[i].Units);
        }

        // 同一格上的旧作业已经完成时清掉，保证「新作业」只有一份可观察进度。
        for (int i = _jobs.Count - 1; i >= 0; i--)
        {
            EntityId old = _jobs[i];
            if (_world.TryGet(old, out FactoryJob oldJob)
                && _world.TryGet(old, out GridPosition oldAt)
                && oldAt.X == origin.X && oldAt.Y == origin.Y
                && oldJob.Done)
            {
                _world.Destroy(old.Value);
                _jobs.RemoveAt(i);
            }
        }

        int duration = Math.Max(1, recipe.DurationTicks);
        int job = _world.Create();
        _world.Add(job, new GridPosition { X = origin.X, Y = origin.Y });
        _world.Add(job, new FactoryJob
        {
            RecipeHandle = recipeHandle,
            StartTick = _tick,
            EndTick = _tick + duration,
            Done = false,
            Quality = 0,
        });
        _jobs.Add(new EntityId(job));
        Emit(new FactoryJobStarted(_tick, ++_seq, new EntityId(job), recipeHandle, _tick + duration));
        return CommandResult.Ok(entity: new EntityId(job), amount: recipe.OutputUnits);
    }

    /// <summary>组合是即时命令：扣两组原料与金币，产物按两组原料的较低品质入仓。</summary>
    private CommandResult CombineNow(Combine combine)
    {
        _content.CombinationRecipes.TryGet(
            combine.RecipeId, out CombinationRecipeDef recipe, out int recipeHandle);

        int quality = int.MaxValue;
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            quality = Math.Min(quality, QualityOf(input.Crop));
            AddToBarn(input.Crop, -input.Units);
        }

        if (quality == int.MaxValue)
        {
            quality = 0;
        }

        AddToBarn(recipe.OutputCrop, recipe.OutputUnits, quality);
        SetGold(_gold - recipe.GoldCost);
        _content.Crops.TryGetHandle(recipe.OutputCrop, out int outputHandle);
        Emit(new Combined(
            _tick,
            ++_seq,
            recipeHandle,
            outputHandle,
            recipe.OutputUnits,
            quality));
        AppendLog(LogTrigger.Combined, recipe.OutputUnits);
        RegisterBibleFor("product", recipe.OutputCrop);
        return CommandResult.Ok(goldDelta: -recipe.GoldCost, amount: recipe.OutputUnits);
    }

    private CommandResult Feed(FeedAnimals feed)
    {
        _content.Animals.TryGet(feed.AnimalId, out AnimalDef def, out int handle);
        int count = 0;
        IReadOnlyList<EntityId> animals = _world.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            EntityId entity = animals[i];
            if (!_world.TryGet(entity, out Animal animal) || animal.AnimalHandle != handle)
            {
                continue;
            }

            animal.FeedCycles += FeedCyclesPerFeed;
            _world.Set(entity, animal);
            count++;
        }

        long feedUnits = (long)def.FeedUnits * count;
        AddToBarn(def.FeedCrop, -(int)feedUnits);
        Emit(new AnimalsFed(_tick, ++_seq, handle, count, (int)feedUnits));
        AppendLog(LogTrigger.AnimalsFed, count);
        return CommandResult.Ok(amount: count);
    }

    /// <summary>
    /// 买一头动物：扣买入价，在畜栏空地新建实体，事件交给表现层刷新。
    /// 初始化口径与 <see cref="BuildAnimals"/> 一致。
    /// </summary>
    private CommandResult Buy(BuyAnimal buy)
    {
        _content.Animals.TryGet(buy.AnimalId, out AnimalDef animal, out int handle);
        if (!TryFindPenCell(out GridPoint cell))
        {
            return CommandResult.Fail(CommandError.NoFreeCell);
        }

        SetGold(_gold - animal.BuyCost);
        int entity = _world.Create();
        _world.Add(entity, new Animal
        {
            AnimalHandle = handle,
            FeedCycles = 1,
            MatureTick = _tick,
            NextProduceTick = _tick + animal.ProduceTicks,
        });
        _world.Add(entity, new GridPosition { X = cell.X, Y = cell.Y });
        Emit(new AnimalBought(_tick, ++_seq, new EntityId(entity), handle));
        AppendLog(LogTrigger.AnimalBought, 1);
        return CommandResult.Ok(-animal.BuyCost, new EntityId(entity));
    }

    /// <summary>某道具的当前持有数；0 表示没有库存。</summary>
    public int ItemUnitsOf(int itemHandle) =>
        _itemUnits.TryGetValue(itemHandle, out int units) ? units : 0;

    /// <summary>
    /// 买一件道具：扣价、持有数 +1，并发出 <see cref="ItemBought"/>。
    /// 上限与金币在 <see cref="ValidateBuyItem"/> 里判定，这里不重复算规则。
    /// </summary>
    private CommandResult BuyOneItem(BuyItem buy)
    {
        _content.Items.TryGet(buy.ItemId, out ItemDef item, out int handle);
        int units = ItemUnitsOf(handle) + 1;
        SetGold(_gold - item.Price);
        SetItemUnits(handle, units);
        Emit(new ItemBought(_tick, ++_seq, handle, units));
        AppendLog(LogTrigger.ItemBought, units);
        return CommandResult.Ok(-item.Price, amount: units);
    }

    /// <summary>
    /// 全田使用一件道具：先扣持有数（到 0 销毁 ItemStack 实体），再按 Kind 作用到
    /// 每个带作物的地块；事件只发一条，<see cref="ItemUsed.Plot"/> = None。
    /// </summary>
    private CommandResult UseOneItem(UseItem use)
    {
        _content.Items.TryGet(use.ItemId, out ItemDef item, out int handle);
        int units = ItemUnitsOf(handle);
        SetItemUnits(handle, units - 1);

        IReadOnlyList<EntityId> plots = _world.EntitiesWith<Crop>();
        int affected = 0;
        for (int i = 0; i < plots.Count; i++)
        {
            EntityId plot = plots[i];
            if (!_world.TryGet(plot, out Crop crop))
            {
                continue;
            }

            ApplyItemToCrop(plot, crop, item);
            affected++;
        }

        Emit(new ItemUsed(_tick, ++_seq, handle, EntityId.None, affected));
        return CommandResult.Ok(amount: affected);
    }

    /// <summary>
    /// 单地块使用一件道具：扣 1（到 0 销毁 ItemStack 实体），只对目标地块的作物应用
    /// 与全田版同源的 <see cref="ApplyItemToCrop"/>；事件带目标地块，<c>Amount = 1</c>。
    /// 校验已保证目标有作物，这里不重复判定规则。
    /// </summary>
    private CommandResult UseOneItemAt(UseItemAt use)
    {
        _content.Items.TryGet(use.ItemId, out ItemDef item, out int handle);
        SetItemUnits(handle, ItemUnitsOf(handle) - 1);

        if (_world.TryGet(use.Plot, out Crop crop))
        {
            ApplyItemToCrop(use.Plot, crop, item);
        }

        Emit(new ItemUsed(_tick, ++_seq, handle, use.Plot, 1));
        return CommandResult.Ok(amount: 1);
    }

    /// <summary>把道具效果写到一株作物上；不重算价格/产量，只改契约定义的叠加字段。</summary>
    private void ApplyItemToCrop(EntityId plot, Crop crop, ItemDef item)
    {
        switch (item.Kind)
        {
            case ItemKind.Water:
                crop.Water = _content.Constants.WaterMax;
                crop.WateredFromTick = _tick;
                crop.WateredUntilTick = _tick + _content.Constants.WaterWindowTicks;
                crop.DryTicks = 0;
                break;

            case ItemKind.Work:
                crop.StageProgress += item.Value;
                AdvanceCropByWork(plot, ref crop);
                break;

            case ItemKind.Price:
                crop.BonusPrice += item.Value;
                break;

            case ItemKind.Quantity:
                crop.BonusQuantity += item.Value;
                break;
        }

        _world.Set(plot, crop);
    }

    /// <summary>
    /// 工量道具推进阶段：阈值沿用 <see cref="RuleUnits.ProgressPerTick"/> 与现有
    /// <see cref="GrowCrops"/> 一致；成熟作物只累加进度，不再升阶。
    /// </summary>
    private void AdvanceCropByWork(EntityId plot, ref Crop crop)
    {
        if (crop.Mature)
        {
            return;
        }

        int stageCount = _content.Crops[crop.CropHandle].StageCount;
        while (crop.StageProgress >= RuleUnits.ProgressPerTick)
        {
            crop.StageProgress = 0;
            if (crop.Stage + 1 >= stageCount)
            {
                crop.Stage = stageCount - 1;
                crop.Mature = true;
                Emit(new CropMatured(_tick, ++_seq, plot, crop.CropHandle));
                return;
            }

            crop.Stage++;
            Emit(new CropStageAdvanced(_tick, ++_seq, plot, crop.CropHandle, crop.Stage));
        }
    }

    /// <summary>调试发放道具；不产生购买事件，成功时 Amount = 发放后持有数。</summary>
    private CommandResult GrantOneItem(GrantItem grant)
    {
        _content.Items.TryGet(grant.ItemId, out ItemDef _, out int handle);
        int units = ItemUnitsOf(handle) + grant.Units;
        SetItemUnits(handle, units);
        return CommandResult.Ok(amount: units);
    }

    /// <summary>持有数落地到字典与 ItemStack 实体：0 持有销毁实体，避免空摞残留。</summary>
    private void SetItemUnits(int handle, int units)
    {
        bool hasEntity = _itemStackIds.TryGetValue(handle, out int entity);
        if (units <= 0)
        {
            if (hasEntity)
            {
                _world.Destroy(entity);
                _itemStackIds.Remove(handle);
            }

            _itemUnits.Remove(handle);
            return;
        }

        _itemUnits[handle] = units;
        if (hasEntity)
        {
            _world.Set(entity, new ItemStack { ItemHandle = handle, Units = units });
            return;
        }

        entity = _world.Create();
        _world.Add(entity, new ItemStack { ItemHandle = handle, Units = units });
        _itemStackIds[handle] = entity;
    }

    private int CountCropPlots() => _world.Count<Crop>();
}
