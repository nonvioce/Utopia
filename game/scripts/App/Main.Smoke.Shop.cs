using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 商店闭环 smoke：BuyAnimal 命令、金币差额、实体数、已养数、世界节点与存档往返。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunShopSmoke(ISimulation active, out string report)
    {
        // 商店闭环：真实 BuyAnimal 命令走 Validate → Execute → AnimalBought；
        // 同时断言金币差额、实体数、已养数、世界节点与存档往返，失败分支逐项验证。
        bool shopBuyOk = false;
        bool shopSaveOk = false;
        bool shopUnknownOk = false;
        bool shopGoldOk = false;
        bool shopFullOk = false;
        long shopCost = 0;
        int shopAnimalsBefore = 0;
        int shopAnimalsAfter = 0;
        int shopEventCount = 0;
        int shopUnknownCode = 0;
        int shopFullCode = 0;
        if (active.Content.Animals.TryGet("chicken", out AnimalDef? chickenDef, out int chickenHandle)
            && chickenDef is not null)
        {
            shopCost = chickenDef.BuyCost;
            shopAnimalsBefore = active.World.Count<Animal>();
            int chickenBefore = active.Rules.Production.AnimalCount(chickenHandle);
            long goldBefore = GoldOf(active);
            int nodesBefore = _world.AnimalCount;

            SimHost.AnimalBoughtEventHandler onBought = (animalValue, animalHandle) =>
            {
                if (animalHandle == chickenHandle)
                {
                    shopEventCount++;
                }
            };
            _simHost.AnimalBought += onBought;
            bool bought = _simHost.TryBuyAnimal("chicken");
            _simHost.AnimalBought -= onBought;

            shopAnimalsAfter = active.World.Count<Animal>();
            long goldAfter = GoldOf(active);
            shopBuyOk = bought
                && shopEventCount == 1
                && shopAnimalsAfter == shopAnimalsBefore + 1
                && goldBefore - goldAfter == shopCost
                && active.Rules.Production.AnimalCount(chickenHandle) == chickenBefore + 1
                && _world.AnimalCount == nodesBefore + 1;

            if (shopBuyOk && _factory is not null && _content is not null)
            {
                SimulationLoadResult loadedShop = _factory.Load(
                    _content,
                    active.Save(),
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                shopSaveOk = loadedShop.IsSuccess
                    && loadedShop.Simulation is not null
                    && loadedShop.Simulation.World.Count<Animal>() == shopAnimalsAfter
                    && loadedShop.Simulation.Rules.Production.AnimalCount(chickenHandle) == chickenBefore + 1;
            }

            CommandResult unknown = active.Validate(new BuyAnimal("no_such_animal"));
            shopUnknownCode = (int)unknown.Error;
            shopUnknownOk = !unknown.IsSuccess && unknown.Error == CommandError.UnknownContent;

            // dev 的 GrantGold 支持负值：先把金币清零，再验证金币不足与缺口数值。
            long current = GoldOf(active);
            if (current > 0)
            {
                active.Execute(new GrantGold(-current));
                active.DrainEvents();
            }

            CommandResult poor = active.Validate(new BuyAnimal("chicken"));
            shopGoldOk = !poor.IsSuccess
                && poor.Error == CommandError.InsufficientGold
                && poor.Required == shopCost;

            // 补足金币后把畜栏买满，直到 Validate 返回 NoFreeCell。
            active.Execute(new GrantGold(1000000));
            CommandResult full = active.Validate(new BuyAnimal("chicken"));
            int guard = 0;
            while (full.IsSuccess && guard < 64)
            {
                active.Execute(new BuyAnimal("chicken"));
                guard++;
                full = active.Validate(new BuyAnimal("chicken"));
            }

            active.DrainEvents();
            shopFullCode = (int)full.Error;
            shopFullOk = !full.IsSuccess && full.Error == CommandError.NoFreeCell;
        }

        report = "shop: cost=" + shopCost
            + " animals=" + shopAnimalsBefore + "->" + shopAnimalsAfter
            + " events=" + shopEventCount + " buyOk=" + shopBuyOk
            + " saveOk=" + shopSaveOk + "\n"
            + "shopFail: unknown=" + shopUnknownOk + "(code " + shopUnknownCode + ")"
            + " insufficientGold=" + shopGoldOk
            + " penFull=" + shopFullOk + "(code " + shopFullCode + ")\n";
        return shopBuyOk && shopSaveOk && shopUnknownOk && shopGoldOk && shopFullOk;
    }
}
