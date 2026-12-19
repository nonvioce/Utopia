using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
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

    /// <summary>截图演示模式：invest。</summary>
    private async Task RunDemoInvestAsync(ISimulation sim)
    {
        // 城镇-投资：入一股面包坊债券，滚到投资区；截图里同时有已入股
        // 的份额/分红与未入股的一次性基金。
        AdvanceToDaytime(sim);
        _hud.OpenTown();
        if (_hud.InvestmentBuyEnabled("bakery_bond"))
        {
            _hud.PressInvestmentBuy("bakery_bond");
        }

        _hud.RefreshTown();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _hud.ScrollTownToInvestments();
        return;
    }

    /// <summary>截图演示模式：town-detail。</summary>
    private void RunDemoTownDetail(ISimulation sim)
    {
        // 城镇-详情：打开农夫市集详情浮层，标题/说明与各字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenTown();
        _hud.OpenTownDetailPlace("farmers_market");
        return;
    }

    /// <summary>截图演示模式：tours。</summary>
    private void RunDemoTours(ISimulation sim)
    {
        // 观光：发现两处观光点后执行农场巡游；截图里同时有已发现行、
        // 冷却行、未发现行与奖励飘字。
        AdvanceToDaytime(sim);
        _hud.OpenTours();
        if (_hud.TourDiscoverEnabled)
        {
            _hud.PressTourDiscover();
        }

        _hud.RefreshTours();
        if (_hud.TourActionEnabled("farm_walk"))
        {
            _hud.PressTourExecute("farm_walk");
        }

        _hud.RefreshTours();
        return;
    }

    /// <summary>截图演示模式：tour-detail。</summary>
    private void RunDemoTourDetail(ISimulation sim)
    {
        // 观光-详情：打开星光露营详情浮层，标题与各字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenTours();
        _hud.OpenTourDetail("starlight");
        return;
    }

    /// <summary>截图演示模式：contest。</summary>
    private void RunDemoContest(ISimulation sim)
    {
        // 评鉴：报名并提交鲜蛋品鉴（夺冠），再报名草莓品鉴；
        // 截图同帧可见「已评」「开放」「已报名」三种行与奖金飘字。
        AdvanceToDaytime(sim);
        _hud.OpenContests();
        if (_hud.ContestEnterEnabled("egg_show"))
        {
            _hud.PressContestEnter("egg_show");
        }

        if (_hud.ContestSubmitEnabled("egg_show"))
        {
            _hud.PressContestSubmit("egg_show");
        }

        if (_hud.ContestEnterEnabled("berry_show"))
        {
            _hud.PressContestEnter("berry_show");
        }

        _hud.RefreshContests();
        _hud.RefreshOpportunities();
        return;
    }

    /// <summary>截图演示模式：contest-detail。</summary>
    private void RunDemoContestDetail(ISimulation sim)
    {
        // 评鉴详情：打开鲜蛋品鉴详情浮层，标题/类型与 12 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenContests();
        _hud.OpenContestDetail("egg_show");
        return;
    }

    /// <summary>截图演示模式：story。</summary>
    private void RunDemoStory(ISimulation sim)
    {
        // 剧情：打开事件弹窗，截图里同时有标题、正文与选项按钮。
        AdvanceToDaytime(sim);
        _hud.OpenStories();
        return;
    }

    /// <summary>截图演示模式：order。</summary>
    private void RunDemoOrder(ISimulation sim)
    {
        // 顾客订单：推进 20 tick 让时间文案与默认图区分，订单条与交付按钮同帧可见。
        AdvanceToDaytime(sim);
        _simHost.StepTicks(20);
        _hud.RefreshOrder();
        _hud.RefreshOpportunities();
        return;
    }

    /// <summary>截图演示模式：craft。</summary>
    private void RunDemoCraft(ISimulation sim)
    {
        // 加工/组合：打开建造 tab，加工配方与组合配方两段同帧可见；
        // 点第一条可用加工配方，截图里能同时看到开工后的按钮禁用与配方明细。
        AdvanceToDaytime(sim);
        _hud.OpenBuilds();
        for (int handle = 0; handle < sim.Content.FactoryRecipes.Count; handle++)
        {
            string recipeId = sim.Content.FactoryRecipes[handle].Id;
            if (sim.Validate(new StartFactoryJob(recipeId)).IsSuccess)
            {
                _hud.PressFactoryRecipe(recipeId);
                break;
            }
        }

        return;
    }

    /// <summary>截图演示模式：recipe-detail。</summary>
    private void RunDemoRecipeDetail(ISimulation sim)
    {
        // 配方详情浮层：清空胡萝卜/南瓜库存后打开炖菜预制详情，
        // 标题/类型与 8 行只读字段（含「不可开工 · 原料不够」）同帧可见。
        AdvanceToDaytime(sim);
        string[] clearRecipesCrops = { "carrot", "pumpkin" };
        for (int i = 0; i < clearRecipesCrops.Length; i++)
        {
            if (sim.Content.Crops.TryGetHandle(clearRecipesCrops[i], out int clearHandle))
            {
                int units = sim.Rules.Inventory.CountUnits(clearHandle);
                if (units > 0)
                {
                    _simHost.TrySell(clearRecipesCrops[i], units);
                }
            }
        }

        _hud.OpenBuilds();
        _hud.OpenFactoryRecipeDetail("stew_pot");
        return;
    }

    /// <summary>截图演示模式：building。</summary>
    private void RunDemoBuilding(ISimulation sim)
    {
        // 点加工坊 → 面板开工 → 推进 90 tick，截图里同时有选中框、进度条和按钮。
        AdvanceToDaytime(sim);
        if (TryFindBuilding(sim, "workshop", out int workshop, out Vector2 workshopPosition))
        {
            _world.SelectBuilding(workshop);
            BuildingInfo info = _world.GetBuildingInfo(workshop);
            if (info.HasRecipe && _simHost.CanStartFactoryJob(info.RecipeId))
            {
                _simHost.TryStartFactoryJob(info.RecipeId);
            }

            _simHost.StepTicks(90);
            _world.SelectBuilding(workshop);
            _cameraRig.FocusOn(workshopPosition, 2.6f);
            RevealSelection(instant: true);
        }

        return;
    }

    /// <summary>截图演示模式：empty-warehouse。</summary>
    private void RunDemoEmptyWarehouse(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenWarehouse();
        return;
    }

    /// <summary>截图演示模式：empty-shop。</summary>
    private void RunDemoEmptyShop(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenShop();
        return;
    }

    /// <summary>截图演示模式：empty-workers。</summary>
    private void RunDemoEmptyWorkers(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenWorkers();
        return;
    }

    /// <summary>截图演示模式：empty-log。</summary>
    private void RunDemoEmptyLog(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenLog();
        return;
    }

    /// <summary>截图演示模式：toast-fail。</summary>
    private void RunDemoToastFail(ISimulation sim)
    {
        // 失败 toast 证据：清空金币后走真实买入命令，触发红色失败提示 + 告警图标。
        AdvanceToDaytime(sim);
        sim.Execute(new Funfun.Sim.Commands.GrantGold(-GoldOf(sim)));
        _simHost.StepTicks(0);
        _simHost.TryBuyVehicle("handcart");
        return;
    }

    /// <summary>截图演示模式：shop。</summary>
    private void RunDemoShop(ISimulation sim)
    {
        // 商店面板：金币充足，价目、产量与已养数都来自内容表与 Rules。
        AdvanceToDaytime(sim);
        _hud.OpenShop();
        return;
    }

    /// <summary>截图演示模式：animal-detail。</summary>
    private void RunDemoAnimalDetail(ISimulation sim)
    {
        // 动物详情浮层：动物商店面板上方居中打开奶牛详情，7 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenShop();
        _hud.OpenAnimalDetail("cow");
        return;
    }

    /// <summary>截图演示模式：bought。</summary>
    private void RunDemoBought(ISimulation sim)
    {
        // 买完一只鸡：面板已养数 +1、金币扣减、牧场多一只，飘字同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenShop();
        _simHost.TryBuyAnimal("chicken");
        return;
    }

    /// <summary>截图演示模式：requests。</summary>
    private void RunDemoRequests(ISimulation sim)
    {
        // 委托面板：两条开局可接委托，需求、期限与奖励都来自内容表。
        AdvanceToDaytime(sim);
        _hud.OpenRequests();
        return;
    }

    /// <summary>截图演示模式：request-delivered。</summary>
    private async Task RunDemoRequestDeliveredAsync(ISimulation sim)
    {
        // 接单 → 等接单飘字过去 → 一键交付：截图里能看到完成状态、金币变化与完成飘字。
        AdvanceToDaytime(sim);
        _hud.OpenRequests();
        _simHost.TryAcceptRequest("carrot_order");
        _shotFramesLeft = -1;
        await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
        _simHost.TryDeliverRequestAll("carrot_order");
        _shotFramesLeft = 30;
        return;
    }
}
