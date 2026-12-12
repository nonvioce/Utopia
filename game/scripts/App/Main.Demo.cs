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
    /// <summary>
    /// 读取用户参数：
    /// <list type="bullet">
    /// <item><c>--shot=&lt;绝对路径&gt;</c>：等 30 帧后保存 viewport 并退出。</item>
    /// <item><c>--demo=select|mature|warehouse|quantity|weather|sold|seeds|items|item-used|item-plot|build|build-place|land|workers|plot-plan|gather|vehicle|license|research|place|invest|tours|contest|story|order|craft|building|animal|shop|bought|requests|request-delivered|skills|skill-bought|skill-detail|bibles|bible-discovered|log|log-filter|log-unread|nightrain|system|settings-audio|slots</c>：截图前驱动对应表现层状态。</item>
    /// <item><c>--fontcheck</c>：检查默认中文字体覆盖 HUD 文案，并断言竖屏布局。</item>
    /// </list>
    /// 参数顺序无关；截图模式只在 Debug 构建下可用（依赖 dev 假模拟器）。
    /// </summary>
    private void ReadLaunchArguments()
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value.StartsWith(ShotArgumentPrefix, StringComparison.Ordinal))
            {
                string path = value.Substring(ShotArgumentPrefix.Length);
                if (path.Length == 0)
                {
                    GD.PushWarning("[Funfun] --shot= 后没有路径，忽略截图参数");
                    continue;
                }

                _shotPath = path;
                _shotFramesLeft = 30;
            }
            else if (value.StartsWith(DemoArgumentPrefix, StringComparison.Ordinal))
            {
                _demoMode = value.Substring(DemoArgumentPrefix.Length);
            }
            else if (value == FontCheckArgument)
            {
                _fontCheckRequested = true;
            }
        }
    }

    /// <summary>截图专用演示状态：只做选中/快进/相机聚焦，不重算任何规则数值。</summary>
    private async void ApplyDemoMode(ISimulation sim)
    {
        switch (_demoMode)
        {
            case "":
                AdvanceToDaytime(sim);
                return;

            case "select":
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: false, out int cropPlot, out _))
                {
                    _world.SelectPlot(cropPlot);
                }

                return;

            case "mature":
                // dev 假模拟器每阶段 150 tick；600 tick 保证预种作物进入成熟态，
                // 再推回白天，截图不会变成夜景。
                _simHost.StepTicks(600);
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int maturePlot, out Vector2 maturePosition))
                {
                    _world.SelectPlot(maturePlot);
                    _cameraRig.FocusOn(maturePosition, 3.6f);
                    RevealSelection(instant: true);
                }

                return;

            case "warehouse":
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                return;

            case "quantity":
                // 数量选择：胡萝卜 12 个库存，把滑条点到 10，截图同帧可见
                // 「×10」、1/10/全部 预设、滑条与「卖出」按钮。
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                if (sim.Content.Crops.TryGetHandle("carrot", out _))
                {
                    _hud.SelectWarehouseCrop("carrot");
                    _hud.PressWarehouseQuantityTen();
                }

                return;

            case "weather":
                // 天气/季节详情：本周、下周预告与当季可种作物同帧可见；
                // 只读内容/规则，不改天气状态。
                AdvanceToDaytime(sim);
                _hud.OpenWeatherDetail();
                return;

            case "sold":
                // 截图证据：选中番茄卖光，画面同时能看到卖货提示、库存归零与金币变化。
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                if (sim.Content.Crops.TryGetHandle("tomato", out int tomatoHandle))
                {
                    _hud.SelectWarehouseCrop("tomato");
                    int units = sim.Rules.Inventory.CountUnits(tomatoHandle);
                    if (units > 0)
                    {
                        _hud.SellSelected(units);
                    }
                }

                return;

            case "seeds":
                AdvanceToDaytime(sim);
                _hud.OpenSeeds();
                return;

            case "items":
                // 道具面板：6 条内容、持有数与单价都来自内容表与 Rules。
                AdvanceToDaytime(sim);
                _hud.OpenItems();
                return;

            case "build":
                // 建造面板：8 栋建筑按 id 序，名称/价格/占地与铺路/拆路/拆除入口同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                return;

            case "build-place":
                // 建造放置：进面板后选第一栋有可放格的建筑，地图上出现绿色可放格高亮。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                EnterBuildPlacementDemo();
                return;

            case "land":
                // 土地：建造面板展开「土地」区，买下第一块地后选中新地块；
                // 面板里同时能看到已购置灰、待售行与乱石坡的「清障」按钮。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                if (TryFindBuyableLand(sim, out string landId, out int landX, out int landY))
                {
                    _hud.PressLandBuy(landId);
                    if (TryFindPlotAt(sim, landX, landY, out int plotValue))
                    {
                        var position = new Vector2(
                            (landX + 0.5f) * WorldRoot.CellSize,
                            (landY + 0.5f) * WorldRoot.CellSize);
                        _world.SelectPlot(plotValue);
                        _cameraRig.FocusOn(position, 3.6f);
                        RevealSelection(instant: true);
                    }
                }

                return;

            case "workers":
                // 工人面板：上半区可雇模板，下半区在岗工人。雇 1 人、买 1 件装备、
                // 再点头像把相机定位到新工人，截图同时证明列表/装备/定位链路。
                AdvanceToDaytime(sim);
                _hud.OpenWorkers();
                if (TryFindHireableWorker(sim, out string hireWorkerId))
                {
                    var before = new HashSet<int>();
                    foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
                    {
                        before.Add(entity.Value);
                    }

                    _hud.PressWorkerHire(hireWorkerId);

                    int newWorkerId = 0;
                    foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
                    {
                        if (!before.Contains(entity.Value))
                        {
                            newWorkerId = entity.Value;
                        }
                    }

                    if (newWorkerId != 0
                        && TryFindEquipmentFor(sim, newWorkerId, out string equipmentId))
                    {
                        _hud.PressWorkerEquip(newWorkerId, equipmentId);
                    }

                    if (newWorkerId != 0)
                    {
                        _hud.PressWorkerPortrait(newWorkerId);
                    }
                }

                return;

            case "plot-plan":
                // 地块进阶：选一块空地 → 设种植计划 + 指定工人 → 等工人按计划播种，
                // 截图里同时能看到复耕/撂荒按钮、计划作物与指定工人下拉。
                AdvanceToDaytime(sim);
                if (TryFindEmptyPlot(sim, out int planPlot, out Vector2 planPosition))
                {
                    _world.SelectPlot(planPlot);
                    _hud.ShowPlot(_world.GetPlotInfo(planPlot));
                    string planCrop = FindPlanCrop(sim, planPlot);
                    if (planCrop.Length > 0)
                    {
                        _hud.SelectPlotPlan(planCrop);
                    }

                    if (TryFirstWorker(sim, out int planWorker))
                    {
                        _hud.SelectPreferredWorker(planWorker);
                    }

                    for (int step = 0; step < 180
                        && !sim.World.Has<Crop>(new EntityId(planPlot)); step++)
                    {
                        _simHost.StepTicks(1);
                    }

                    _world.SelectPlot(planPlot);
                    _cameraRig.FocusOn(planPosition, 3.6f);
                    RevealSelection(instant: true);
                    _hud.ShowPlot(_world.GetPlotInfo(planPlot));
                    if (!sim.World.Has<Crop>(new EntityId(planPlot)))
                    {
                        GD.PushWarning("[Funfun] plot-plan 演示没有等到工人播种");
                    }
                }

                return;

            case "item-used":
                // 买一件再全田用一件：等「已买」飘字过去，让「使用 洒水壶（N 块地）」
                // 成为画面主提示，同时金币与持有数已变化。
                AdvanceToDaytime(sim);
                _hud.OpenItems();
                _simHost.TryBuyItem("watering_can");
                _shotFramesLeft = -1;
                await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
                _simHost.TryUseItem("watering_can");
                _shotFramesLeft = 30;
                return;

            case "item-plot":
                // 选中一块带作物的地块再买单件道具：等「已买」飘字过去，
                // 让「在 #N 用了 洒水壶」成为主提示；面板目标标签同步为 #N。
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: false, out int targetPlot, out Vector2 targetPosition))
                {
                    _world.SelectPlot(targetPlot);
                    _cameraRig.FocusOn(targetPosition, 3.6f);
                    RevealSelection(instant: true);
                    _hud.OpenItems();
                    _simHost.TryBuyItem("watering_can");
                    _shotFramesLeft = -1;
                    await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
                    _simHost.TryUseItemAt("watering_can", targetPlot);
                    _shotFramesLeft = 30;
                }

                return;

            case "system":
                // 先落一次真实存档，再打开系统面板，截图里能同时看到槽位时间与 tick。
                AdvanceToDaytime(sim);
                _saveService.Save(sim, out _, out string saveError);
                if (saveError.Length > 0)
                {
                    GD.PushWarning("[Funfun] system 演示保存失败：" + saveError);
                }

                _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
                RefreshSlotPanel();
                return;

            case "settings-audio":
                // 音量设置：打开系统面板，把三条滑条拉到不同百分比；
                // 截图同帧可见主/音效/音乐滑条、百分比与系统菜单。
                AdvanceToDaytime(sim);
                _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
                RefreshSlotPanel();
                _hud.SetAudioVolume(AudioService.MasterBus, 0.7f);
                _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
                _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
                return;

            case "slots":
                RunSlotsDemo(sim);
                return;

            case "gather":
                // 采集：打开面板，把老橡树采到冷却，再选中它聚焦相机。
                // 同帧应同时看到可采（碎石坡）、冷却（老橡树）、季节关闭（红叶林）三种状态。
                AdvanceToDaytime(sim);
                _hud.OpenGathering();
                for (int i = 0; i < 8 && _hud.GatherEnabled("oak_grove"); i++)
                {
                    _hud.PressGather("oak_grove");
                }

                if (TryFindGatheringEntity(sim, "oak_grove", out int gatherEntity, out Vector2 gatherPosition))
                {
                    _cameraRig.FocusOn(gatherPosition, 3.6f);
                    _world.SelectGatheringNode(gatherEntity);
                    RevealSelection(instant: true);
                }

                _hud.RefreshGathering();
                return;

            case "vehicle":
                // 车库：买一辆手推车并升到 2 级，再选中车库里的车聚焦相机。
                AdvanceToDaytime(sim);
                _hud.OpenVehicles();
                if (_hud.VehicleBuyEnabled("handcart"))
                {
                    _hud.PressBuyVehicle("handcart");
                }

                if (_hud.VehicleUpgradeEnabled("handcart"))
                {
                    _hud.PressUpgradeVehicle("handcart");
                }

                int boughtVehicle = _hud.OwnedVehicleValue("handcart");
                if (boughtVehicle != 0
                    && sim.World.TryGet(new EntityId(boughtVehicle), out Vehicle vehicle))
                {
                    _cameraRig.FocusOn(
                        new Vector2(
                            (vehicle.GridX + 0.5f) * WorldRoot.CellSize,
                            (vehicle.GridY + 0.5f) * WorldRoot.CellSize),
                        3.6f);
                    _world.SelectVehicle(boughtVehicle);
                    RevealSelection(instant: true);
                }

                _hud.RefreshVehicles();
                return;

            case "license":
                // 成长-执照：买下草莓执照，面板里同时能看到已解锁行与另外两张默认执照。
                AdvanceToDaytime(sim);
                _hud.OpenGrowth();
                if (_hud.LicenseBuyEnabled("strawberry_license"))
                {
                    _hud.PressLicenseBuy("strawberry_license");
                }

                _hud.RefreshGrowth();
                return;

            case "research":
                // 成长-研究：不购买，滚到研究树；截图里同时有可研究的土壤学与
                // 因前置未满足而禁用的胡萝卜育种。
                AdvanceToDaytime(sim);
                _hud.OpenGrowth();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _hud.ScrollGrowthToResearch();
                return;

            case "place":
                // 城镇-场所：开放农夫市集；截图里同时有已开放行与条件未满足的天文台。
                AdvanceToDaytime(sim);
                _hud.OpenTown();
                if (_hud.PlaceOpenEnabled("farmers_market"))
                {
                    _hud.PressPlaceOpen("farmers_market");
                }

                _hud.RefreshTown();
                return;

            case "invest":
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

            case "tours":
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

            case "contest":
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
                return;

            case "story":
                // 剧情：打开事件弹窗，截图里同时有标题、正文与选项按钮。
                AdvanceToDaytime(sim);
                _hud.OpenStories();
                return;

            case "order":
                // 顾客订单：推进 20 tick 让时间文案与默认图区分，订单条与交付按钮同帧可见。
                AdvanceToDaytime(sim);
                _simHost.StepTicks(20);
                _hud.RefreshOrder();
                return;

            case "craft":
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

            case "building":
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

            case "shop":
                // 商店面板：金币充足，价目、产量与已养数都来自内容表与 Rules。
                AdvanceToDaytime(sim);
                _hud.OpenShop();
                return;

            case "bought":
                // 买完一只鸡：面板已养数 +1、金币扣减、牧场多一只，飘字同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenShop();
                _simHost.TryBuyAnimal("chicken");
                return;

            case "requests":
                // 委托面板：两条开局可接委托，需求、期限与奖励都来自内容表。
                AdvanceToDaytime(sim);
                _hud.OpenRequests();
                return;

            case "request-delivered":
                // 接单 → 等接单飘字过去 → 一键交付：截图里能看到完成状态、金币变化与完成飘字。
                AdvanceToDaytime(sim);
                _hud.OpenRequests();
                _simHost.TryAcceptRequest("carrot_order");
                _shotFramesLeft = -1;
                await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
                _simHost.TryDeliverRequestAll("carrot_order");
                _shotFramesLeft = 30;
                return;

            case "request-partial":
                // 接单后只交 3 根胡萝卜：截图同时能看到 3/6、交 1 按钮、进度与交付飘字。
                AdvanceToDaytime(sim);
                _hud.OpenRequests();
                _simHost.TryAcceptRequest("carrot_order");
                _shotFramesLeft = -1;
                await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
                _simHost.TryDeliverRequest("carrot_order", "carrot", 3);
                _shotFramesLeft = 30;
                return;

            case "skills":
                // 技能商店：三个槽位有货，技能名/稀有度/说明/售价与刷新费都来自内容与 Rules。
                AdvanceToDaytime(sim);
                _hud.OpenSkillShop();
                return;

            case "skill-bought":
                // 买下首槽：该行显示「已售」、金币已扣减、购买飘字同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenSkillShop();
                if (sim.Rules.Skills.ShopSlotCount > 0)
                {
                    int handle = sim.Rules.Skills.ShopSkillAt(0);
                    if (handle >= 0 && sim.Content.Skills.Contains(handle))
                    {
                        _simHost.TryBuySkill(sim.Content.Skills[handle].Id);
                    }
                }

                return;

            case "skill-detail":
                // 打开技能商店并点开详情：优先货架上效果 >=2 的技能，截图里至少两行效果；
                // 货架全是单效果时退回内容表里效果最多的技能（只读 Def，仍走 Rules 取价）。
                AdvanceToDaytime(sim);
                _hud.OpenSkillShop();
                var detailRules = sim.Rules.Skills;
                SkillDef? detailDef = null;
                for (int slot = 0; slot < detailRules.ShopSlotCount; slot++)
                {
                    int detailHandle = detailRules.ShopSkillAt(slot);
                    if (detailHandle < 0 || !sim.Content.Skills.Contains(detailHandle))
                    {
                        continue;
                    }

                    SkillDef candidate = sim.Content.Skills[detailHandle];
                    detailDef ??= candidate;
                    if (candidate.Effects.Count >= 2)
                    {
                        detailDef = candidate;
                        break;
                    }
                }

                if (detailDef is null || detailDef.Effects.Count < 2)
                {
                    for (int i = 0; i < sim.Content.Skills.Count; i++)
                    {
                        if (sim.Content.Skills[i].Effects.Count >= 2)
                        {
                            detailDef = sim.Content.Skills[i];
                            break;
                        }
                    }
                }

                if (detailDef is null && sim.Content.Skills.Count > 0)
                {
                    detailDef = sim.Content.Skills[0];
                }

                if (detailDef is not null)
                {
                    _hud.OpenSkillDetail(detailDef.Id);
                }

                return;

            case "animal":
                // 先推进到鸡第一次产出之后（FeedCycles=0），截图显示饥饿状态与喂食按钮。
                AdvanceToDaytime(sim);
                _simHost.StepTicks(430);
                AdvanceToDaytime(sim);
                if (TryFindAnimal(sim, "chicken", out int chicken, out Vector2 chickenPosition))
                {
                    _world.SelectAnimal(chicken);
                    _cameraRig.FocusOn(chickenPosition, 3.2f);
                    RevealSelection(instant: true);
                }

                return;

            case "bibles":
                // 收获一株成熟作物（真实 HarvestPlot）后打开图鉴：至少 1 条已发现，其余「？？？」。
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int biblePlot, out _))
                {
                    _simHost.TryHarvest(biblePlot);
                }

                _hud.OpenBible();
                return;

            case "bible-discovered":
                // 先收一株保证 1/7，再开图鉴收另一种作物；等「收获」飘字过去，
                // 让「新图鉴：X」成为画面主提示，同时面板显示 2/7。
                _shotFramesLeft = -1;
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int firstBiblePlot, out _))
                {
                    _simHost.TryHarvest(firstBiblePlot);
                }

                _hud.OpenBible();
                await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
                if (TryFindCropPlot(sim, matureOnly: true, out int discoveredPlot, out _))
                {
                    _simHost.TryHarvest(discoveredPlot);
                }

                await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
                _shotFramesLeft = 30;
                return;

            case "log":
                // 收获一株成熟作物并卖 1 单位，再打开日志：面板同帧可见
                // 「收获作物 N 单位 / 卖货收入 M 金」两条与顶栏「日志」按钮。
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int logPlot, out _))
                {
                    string logCropId = string.Empty;
                    if (sim.World.TryGet(new EntityId(logPlot), out Crop logCrop)
                        && sim.Content.Crops.Contains(logCrop.CropHandle))
                    {
                        logCropId = sim.Content.Crops[logCrop.CropHandle].Id;
                    }

                    _simHost.TryHarvest(logPlot);
                    if (logCropId.Length > 0)
                    {
                        _simHost.TrySell(logCropId, 1);
                    }
                }

                _hud.OpenLog();
                return;

            case "log-filter":
                // 分类筛选：收 2 株成熟地、各卖 1 单位，再切到「市场」只显示卖货记录；
                // 同帧可见 5 个 tab、市场行与顶栏金币/库存。
                AdvanceToDaytime(sim);
                for (int i = 0; i < 2; i++)
                {
                    if (!TryFindCropPlot(sim, matureOnly: true, out int filterPlot, out _))
                    {
                        break;
                    }

                    string filterCropId = string.Empty;
                    if (sim.World.TryGet(new EntityId(filterPlot), out Crop filterCrop)
                        && sim.Content.Crops.Contains(filterCrop.CropHandle))
                    {
                        filterCropId = sim.Content.Crops[filterCrop.CropHandle].Id;
                    }

                    _simHost.TryHarvest(filterPlot);
                    if (filterCropId.Length > 0)
                    {
                        _simHost.TrySell(filterCropId, 1);
                    }
                }

                _hud.OpenLog();
                _hud.SetLogFilter("market");
                return;

            case "log-unread":
                // 未读红点：收 1 株 + 卖 1 单位（鸡可喂时再喂一次），不开面板；
                // 顶栏「日志」按钮右上角显示未读条数。
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int unreadPlot, out _))
                {
                    string unreadCropId = string.Empty;
                    if (sim.World.TryGet(new EntityId(unreadPlot), out Crop unreadCrop)
                        && sim.Content.Crops.Contains(unreadCrop.CropHandle))
                    {
                        unreadCropId = sim.Content.Crops[unreadCrop.CropHandle].Id;
                    }

                    _simHost.TryHarvest(unreadPlot);
                    if (unreadCropId.Length > 0)
                    {
                        _simHost.TrySell(unreadCropId, 1);
                    }
                }

                bool unreadFed = TryFindAnimal(sim, "chicken", out _, out _)
                    && _simHost.CanFeedAnimals("chicken")
                    && _simHost.TryFeedAnimals("chicken");
                if (!unreadFed)
                {
                    // 开局鸡有 FeedCycles、饲料不一定够：用一条真实买道具命令补第 3 条未读，
                    // 保证截图里红点稳定为 3（仍然只走命令，不直接写世界）。
                    _simHost.TryBuyItem("watering_can");
                }

                _hud.CloseLog();
                _hud.RefreshLogBadge();
                return;

            case "nightrain":
                // 20:00 既是夜晚又落在 dev 日历的雨天时段；只推进 tick，不手改天气。
                StepToHour(sim, 20);
                if (TryFindCropPlot(sim, matureOnly: true, out int nightPlot, out _))
                {
                    _world.SelectPlot(nightPlot);
                }

                return;

            case "stress":
                // 压测画面：推进固定 tick 让工人/动物动起来，并打开调试 HUD。
                _simHost.StepTicks(120);
                _debugHud.SetEnabled(true);
                return;

            default:
                GD.PushWarning("[Funfun] 未知 --demo 模式：" + _demoMode
                    + "（支持 select / mature / warehouse / quantity / weather / sold / seeds / items / item-used / item-plot / build / build-place / land / workers / plot-plan / gather / vehicle / license / research / place / invest / tours / contest / story / order / craft / building / animal / shop / bought / requests / request-delivered / skills / skill-bought / skill-detail / bibles / bible-discovered / log / log-filter / log-unread / nightrain / system / settings-audio / slots / stress）");
                return;
        }
    }

    /// <summary>
    /// 白天四张图确保停在 09:00–18:00。dev 新档本身是 09:00，这里只兜底
    /// 其它演示模式推进过时间后的截图；只推进时钟，不改任何状态字段。
    /// </summary>
    private void AdvanceToDaytime(ISimulation sim)
    {
        int hour = sim.Date.Hour;
        if (hour >= 6 && hour < 19)
        {
            return;
        }

        StepToHour(sim, 9);
    }

    /// <summary>
    /// 截图用：按固定优先级挑一栋能放下的建筑进入放置模式。
    /// 只调 Hud 的按钮入口，不直接摸世界节点，也不执行任何建造命令。
    /// </summary>
    private void EnterBuildPlacementDemo()
    {
        string[] candidates = { "shop", "granary", "coop", "house_a", "house_b", "workshop", "warehouse", "barn" };
        for (int i = 0; i < candidates.Length; i++)
        {
            _hud.PressBuildBuilding(candidates[i]);
            if (_world.PlacementActive && _world.PlacementHighlightCount > 0)
            {
                return;
            }
        }

        GD.PushWarning("[Funfun] build-place 演示没有找到可放建筑");
    }

    /// <summary>截图用：按内容表顺序找第一块当前 Validate 可买的土地，并返回槽位格。</summary>
    private static bool TryFindBuyableLand(
        ISimulation sim,
        out string landId,
        out int x,
        out int y)
    {
        IContentTable<LandParcelDef> lands = sim.Content.LandParcels;
        for (int handle = 0; handle < lands.Count; handle++)
        {
            LandParcelDef definition = lands[handle];
            if (!sim.Validate(new BuyLand(definition.Id)).IsSuccess)
            {
                continue;
            }

            if (definition.PlotIndex < 0 || definition.PlotIndex >= sim.Content.Map.Plots.Count)
            {
                continue;
            }

            PlotSlotDef slot = sim.Content.Map.Plots[definition.PlotIndex];
            landId = definition.Id;
            x = slot.X;
            y = slot.Y;
            return true;
        }

        landId = string.Empty;
        x = 0;
        y = 0;
        return false;
    }

    /// <summary>截图用：按内容表顺序找第一个 Validate 可雇的普通工人（优先占住房的人类）。</summary>
    private static bool TryFindHireableWorker(ISimulation sim, out string workerId)
    {
        IContentTable<WorkerDef> workers = sim.Content.Workers;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int handle = 0; handle < workers.Count; handle++)
            {
                WorkerDef definition = workers[handle];
                if ((pass == 0 && definition.IsRobot) || (pass == 1 && !definition.IsRobot))
                {
                    continue;
                }

                if (sim.Validate(new HireWorker(definition.Id)).IsSuccess)
                {
                    workerId = definition.Id;
                    return true;
                }
            }
        }

        workerId = string.Empty;
        return false;
    }

    /// <summary>截图用：按内容 id 找采集点实体，并返回格中心世界坐标。</summary>
    private static bool TryFindGatheringEntity(
        ISimulation sim,
        string nodeId,
        out int entityValue,
        out Vector2 worldPosition)
    {
        if (sim.Content.GatheringNodes.TryGet(nodeId, out GatheringNodeDef? definition, out int handle)
            && definition is not null
            && sim.World.TryFind<GatherNode>(handle, out EntityId entity))
        {
            entityValue = entity.Value;
            worldPosition = new Vector2(
                (definition.X + 0.5f) * WorldRoot.CellSize,
                (definition.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        entityValue = 0;
        worldPosition = Vector2.Zero;
        return false;
    }

    /// <summary>截图用：按实体 id 顺序找一块空地，返回格中心的世界坐标。</summary>
    private static bool TryFindEmptyPlot(
        ISimulation sim,
        out int plotValue,
        out Vector2 worldPosition)
    {
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (sim.World.Has<Crop>(entity))
            {
                continue;
            }

            GridPosition at = sim.World.Get<GridPosition>(entity);
            plotValue = entity.Value;
            worldPosition = new Vector2(
                (at.X + 0.5f) * WorldRoot.CellSize,
                (at.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        plotValue = 0;
        worldPosition = Vector2.Zero;
        return false;
    }

    /// <summary>截图用：挑第一个「能设计划且能立即播种」的作物，避免截到不可种的计划。</summary>
    private static string FindPlanCrop(ISimulation sim, int plotValue)
    {
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (definition.Plantable
                && sim.Validate(new SetPlotPlan(new EntityId(plotValue), definition.Id, true)).IsSuccess
                && sim.Validate(new PlantCrop(new EntityId(plotValue), definition.Id)).IsSuccess)
            {
                return definition.Id;
            }
        }

        return string.Empty;
    }

    /// <summary>截图用：按实体 id 找第一个在岗工人。</summary>
    private static bool TryFirstWorker(ISimulation sim, out int workerValue)
    {
        int best = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            if (best == 0 || entity.Value < best)
            {
                best = entity.Value;
            }
        }

        workerValue = best;
        return best != 0;
    }

    /// <summary>截图用：找该工人当前 Validate 可买的第一个装备。</summary>
    private static bool TryFindEquipmentFor(ISimulation sim, int workerValue, out string equipmentId)
    {
        IContentTable<EquipmentDef> equipment = sim.Content.Equipment;
        for (int handle = 0; handle < equipment.Count; handle++)
        {
            EquipmentDef definition = equipment[handle];
            if (sim.Validate(new BuyEquipment(new EntityId(workerValue), definition.Id)).IsSuccess)
            {
                equipmentId = definition.Id;
                return true;
            }
        }

        equipmentId = string.Empty;
        return false;
    }

    /// <summary>按日历推进到目标小时（同小时不推进）。</summary>
    private void StepToHour(ISimulation sim, int targetHour)
    {
        int hour = sim.Date.Hour;
        int delta = ((targetHour - hour + 24) % 24) * sim.Calendar.TicksPerHour;
        if (delta > 0)
        {
            _simHost.StepTicks(delta);
        }
    }

    private static bool TryFindBuilding(
        ISimulation sim,
        string buildingId,
        out int buildingValue,
        out Vector2 worldPosition)
    {
        buildingValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Buildings.TryGetHandle(buildingId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = sim.World.Get<Building>(entity);
            if (building.BuildingHandle != handle)
            {
                continue;
            }

            BuildingDef definition = sim.Content.Buildings[handle];
            GridPosition grid = sim.World.Get<GridPosition>(entity);
            buildingValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + definition.WidthCells * 0.5f) * WorldRoot.CellSize,
                (grid.Y + definition.HeightCells * 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private static bool TryFindAnimal(
        ISimulation sim,
        string animalId,
        out int animalValue,
        out Vector2 worldPosition)
    {
        animalValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Animals.TryGetHandle(animalId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = sim.World.Get<Animal>(entity);
            if (animal.AnimalHandle != handle)
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            animalValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 1f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private static bool TryFindCropPlot(
        ISimulation sim,
        bool matureOnly,
        out int plotId,
        out Vector2 worldPosition)
    {
        plotId = 0;
        worldPosition = Vector2.Zero;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (!sim.World.TryGet(entity, out Crop crop) || (matureOnly && !crop.Mature))
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            plotId = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 中文字形 + 竖屏布局自检。任何一项失败都以非 0 退出码结束，让 CI 直接红。
    /// 只检查本项目 HUD/提示实际用到的字符，不做泛化的字体覆盖报告。
    /// </summary>
    private async void RunFontCheckAndQuit(ISimulation sim)
    {
        bool ok = true;
        var report = new StringBuilder();
        report.AppendLine("== fontcheck ==");

        Theme? theme = ResourceCatalog.Instance.UiTheme;
        Font? font = theme?.DefaultFont ?? ResourceCatalog.Instance.Font;
        int fontSize = theme?.DefaultFontSize ?? 0;
        report.AppendLine("font=" + (font?.ResourcePath ?? "<null>"));
        report.AppendLine("font_size=" + fontSize);
        if (font is null or not FontFile)
        {
            report.AppendLine("font_error=主题字体不是 FontFile");
            ok = false;
        }

        var checkedChars = new HashSet<char>();
        var missing = new List<string>();
        if (font is not null)
        {
            if (fontSize < 28)
            {
                report.AppendLine("font_error=默认字号小于 28，竖屏可读性不达标");
                ok = false;
            }

            foreach (char c in BuildFontCheckSample(sim))
            {
                if (char.IsWhiteSpace(c) || !checkedChars.Add(c))
                {
                    continue;
                }

                if (!font.HasChar(c))
                {
                    missing.Add("U+" + ((int)c).ToString("X4") + "'" + c + "'");
                }
            }
        }

        report.AppendLine("glyphs_checked=" + checkedChars.Count + " missing=" + missing.Count);
        if (missing.Count > 0)
        {
            report.AppendLine("missing_chars=" + string.Join(" ", missing));
            ok = false;
        }

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        (float bandTop, float bandBottom) = _hud.GetSafeBand();
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        float actionBarBottom = actionBar.GlobalPosition.Y + actionBar.Size.Y;
        bool barsInside = topBar.GlobalPosition.Y >= -0.5f
            && topBarBottom <= viewport.Y + 0.5f
            && actionBar.GlobalPosition.Y >= -0.5f
            && actionBarBottom <= viewport.Y + 0.5f
            && actionBarBottom > actionBar.GlobalPosition.Y;
        bool bandOk = bandTop >= 0f && bandBottom >= 0f && bandTop + bandBottom < viewport.Y;
        // 底栏下沿必须留出呼吸区（SafeArea 兜底 56 + 32），贴屏幕边就会裁切。
        // 这个检查同时守住截图里「按钮下沿被切」的回归。
        const float BottomBarMinGap = 72f;
        float bottomGap = viewport.Y - actionBarBottom;
        bool bottomGapOk = bottomGap >= BottomBarMinGap;
        if (!barsInside || !bandOk || !bottomGapOk)
        {
            ok = false;
        }

        // 白色 Logo 不能被顶栏裁切：标题必须完整落在顶栏内、也在屏幕内。
        Control titleLabel = _hud.GetNode<Control>("SafeMargin/VBox/TopBar/TopVBox/TopRow/TitleLabel");
        bool titleInside = titleLabel.GlobalPosition.X >= topBar.GlobalPosition.X - 0.5f
            && titleLabel.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && titleLabel.GlobalPosition.X + titleLabel.Size.X <= viewport.X + 0.5f
            && titleLabel.GlobalPosition.Y + titleLabel.Size.Y <= topBarBottom + 0.5f;
        if (!titleInside)
        {
            ok = false;
        }

        // 雨幕层必须在 UI 层下面，否则雨丝会盖住按钮和文字。
        var atmosphereLayer = GetNode<CanvasLayer>("Atmosphere");
        var uiLayer = GetNode<CanvasLayer>("UI");
        bool layersOk = atmosphereLayer.Layer < uiLayer.Layer;
        if (!layersOk)
        {
            ok = false;
        }

        // 仓库面板：Header + 两行格子必须落在固定 258 高的 PanelBody 内；
        // 第 37 批的数量滑条、1/10/全部 预设与卖出按钮不能被顶出底栏。
        _hud.OpenWarehouse();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panelBody = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        Control warehousePanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        Rect2 warehouseRect = warehousePanel.GetGlobalRect();
        string[] quantityControls =
        {
            "QuantityValue", "QtyOneButton", "QtyTenButton", "QtyAllButton",
            "QuantitySlider", "SellButton",
        };
        float panelBodyBottom = panelBody.GlobalPosition.Y + panelBody.Size.Y;
        float warehouseBottom = warehousePanel.GlobalPosition.Y + warehousePanel.Size.Y;
        bool warehouseFits = warehousePanel.Size.Y > 0f && warehouseBottom <= panelBodyBottom + 0.5f;
        bool quantityControlsInside = true;
        foreach (string controlName in quantityControls)
        {
            Control control = _hud.GetNode<Control>(
                "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseHeader/"
                + controlName);
            Rect2 rect = control.GetGlobalRect();
            quantityControlsInside &= rect.Size.X > 0f
                && rect.Size.Y > 0f
                && rect.Position.X >= warehousePanel.GlobalPosition.X - 0.5f
                && rect.Position.Y >= warehousePanel.GlobalPosition.Y - 0.5f
                && rect.End.X <= warehousePanel.GlobalPosition.X + warehousePanel.Size.X + 0.5f
                && rect.End.Y <= actionBarBottom + 0.5f;
        }

        _hud.SetWarehouseQuantity(2);
        bool quantityUiOk = _hud.SelectedWarehouseQuantity == 2
            && _hud.WarehouseQuantityText == "×2";
        if (!warehouseFits || !quantityControlsInside || !quantityUiOk)
        {
            ok = false;
        }

        // 天气/季节浮层：面板、关闭按钮与三块文案必须完整落在竖屏内。
        _hud.OpenWeatherDetail();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control weatherPanel = _hud.GetNode<Control>("WeatherOverlay/WeatherPanel");
        Rect2 weatherRect = weatherPanel.GetGlobalRect();
        bool weatherFits = _hud.WeatherDetailOpen
            && weatherRect.Size.X > 0f
            && weatherRect.Size.Y > 0f
            && weatherRect.Position.X >= -0.5f
            && weatherRect.Position.Y >= -0.5f
            && weatherRect.End.X <= viewport.X + 0.5f
            && weatherRect.End.Y <= viewport.Y + 0.5f;
        string[] weatherControls =
        {
            "WeatherVBox/HeaderRow/WeatherCloseButton",
            "WeatherVBox/WeatherThisWeek",
            "WeatherVBox/WeatherNextWeek",
            "WeatherVBox/WeatherSeason",
            "WeatherVBox/WeatherCropsTitle",
        };
        bool weatherControlsInside = true;
        foreach (string controlPath in weatherControls)
        {
            Control control = weatherPanel.GetNode<Control>(controlPath);
            Rect2 rect = control.GetGlobalRect();
            weatherControlsInside &= rect.Size.X > 0f
                && rect.Size.Y > 0f
                && rect.Position.X >= weatherRect.Position.X - 0.5f
                && rect.Position.Y >= weatherRect.Position.Y - 0.5f
                && rect.End.X <= weatherRect.End.X + 0.5f
                && rect.End.Y <= weatherRect.End.Y + 0.5f;
        }

        _hud.CloseWeatherDetail();
        bool weatherClosed = !_hud.WeatherDetailOpen;
        if (!weatherFits || !weatherControlsInside || !weatherClosed)
        {
            ok = false;
        }

        // 顶栏新增的菜单按钮不能被挤出顶栏；系统面板打开后必须完整落在竖屏内。
        Control menuButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton");
        bool menuInside = menuButton.Size.X > 0f
            && menuButton.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && menuButton.GlobalPosition.Y + menuButton.Size.Y <= topBarBottom + 0.5f;
        Control storyButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/StoryButton");
        bool storyButtonInside = storyButton.Size.X > 0f
            && storyButton.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && storyButton.GlobalPosition.Y + storyButton.Size.Y <= topBarBottom + 0.5f
            && storyButton.GlobalPosition.X + storyButton.Size.X <= viewport.X + 0.5f;
        // 槽位区用最长的合法文案量布局：保存时间 + 金币 + 游戏日期，避免空档文本太短造成假绿。
        string[] slotSamples =
        {
            "槽位 1 · 保存时间 12-12 21:05\n金币 1200 · Y1 M1 W1 09:00",
            "槽位 2 · 保存时间 12-12 21:06\n金币 1450 · Y1 M1 W1 10:00",
            "槽位 3\n空档",
        };
        _hud.RefreshSlots(
            slotSamples,
            new[] { true, true, false },
            "自动存档 · 保存时间 12-12 21:07\n金币 1700 · Y1 M1 W1 11:00",
            true);
        _hud.OpenSystemPanel("自动存档 · 保存时间 12-12 21:07\n金币 1700 · Y1 M1 W1 11:00");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control systemPanel = _hud.GetNode<Control>("SystemOverlay/SystemPanel");
        Rect2 systemRect = systemPanel.GetGlobalRect();
        bool systemInside = systemPanel.Visible
            && systemRect.Size.X > 0f
            && systemRect.Size.Y > 0f
            && systemRect.Position.X >= -0.5f
            && systemRect.Position.Y >= -0.5f
            && systemRect.End.X <= viewport.X + 0.5f
            && systemRect.End.Y <= viewport.Y + 0.5f;
        // 系统面板菜单改成 3 列 12 按钮后，所有按钮矩形都必须仍在面板内。
        string[] systemButtonNames =
        {
            "ShopButton", "RequestButton", "SkillShopButton", "BibleButton", "WorkerButton",
            "GatherButton", "VehicleButton", "GrowthButton", "TownButton", "TourButton",
            "ContestButton", "CloseButton",
        };
        bool systemButtonsInside = true;
        foreach (string buttonName in systemButtonNames)
        {
            Control button = _hud.GetNode<Control>(
                "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/" + buttonName);
            Rect2 buttonRect = button.GetGlobalRect();
            systemButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= systemRect.Position.X - 0.5f
                && buttonRect.Position.Y >= systemRect.Position.Y - 0.5f
                && buttonRect.End.X <= systemRect.End.X + 0.5f
                && buttonRect.End.Y <= systemRect.End.Y + 0.5f;
        }

        // 音量区：三条滑条与百分比标签必须落在系统面板内，不能被槽位区与菜单挤出去。
        string[] audioControlNames =
        {
            "MasterSlider", "MasterValue", "SfxSlider", "SfxValue", "MusicSlider", "MusicValue",
        };
        bool systemAudioInside = _hud.AudioControlsReady;
        foreach (string controlName in audioControlNames)
        {
            Control control = _hud.GetNode<Control>(
                "SystemOverlay/SystemPanel/SystemVBox/AudioGrid/" + controlName);
            Rect2 controlRect = control.GetGlobalRect();
            systemAudioInside &= controlRect.Size.X > 0f
                && controlRect.Size.Y > 0f
                && controlRect.Position.X >= systemRect.Position.X - 0.5f
                && controlRect.Position.Y >= systemRect.Position.Y - 0.5f
                && controlRect.End.X <= systemRect.End.X + 0.5f
                && controlRect.End.Y <= systemRect.End.Y + 0.5f;
        }

        string slotLayoutDetail;
        bool systemSlotsInside = MeasureSystemSlotLayout(
            systemPanel,
            systemRect,
            out slotLayoutDetail);
        _hud.CloseSystemPanel();
        bool resumePromptInside = await MeasureResumePromptLayoutAsync();
        if (!menuInside || !storyButtonInside || !systemInside || !systemButtonsInside
            || !systemAudioInside || !systemSlotsInside || !resumePromptInside)
        {
            ok = false;
        }

        // 商店面板：与信息面板同一停靠位，底边不得压到操作栏；每行都来自 Content.Animals。
        // OpenPanel 会滑入 0.15s，必须等落位后再量，否则量到的是动画中途。
        _hud.OpenShop();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control shopPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/ShopPanel");
        Rect2 shopRect = shopPanel.GetGlobalRect();
        bool shopFits = shopPanel.Visible
            && shopRect.Size.Y > 0f
            && shopRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.ShopRowCount == sim.Content.Animals.Count;
        _hud.CloseShop();
        if (!shopFits)
        {
            ok = false;
        }

        // 委托面板：与商店同一停靠位；委托行与需求行数必须与内容表一致，
        // 每个需求行的进度与「交 1」按钮必须在行内、不压 header、按钮互不重叠。
        _hud.OpenRequests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control requestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/RequestPanel");
        Rect2 requestRect = requestPanel.GetGlobalRect();
        Control requestRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll/RequestRows");
        int expectedRequestCropRows = 0;
        for (int i = 0; i < sim.Content.Requests.Count; i++)
        {
            expectedRequestCropRows += sim.Content.Requests[i].Requirements.Count;
        }

        bool requestCropRowsInside = true;
        bool requestCropButtonsSeparated = true;
        int requestCropRowsSeen = 0;
        string requestCropDetail = string.Empty;
        var requestHandInRects = new List<Rect2>();
        foreach (Node requestNode in requestRows.GetChildren())
        {
            if (requestNode is not VBoxContainer box || box.GetChildCount() < 2)
            {
                continue;
            }

            Rect2 headerRect = ((Control)box.GetChild(0)).GetGlobalRect();
            for (int i = 1; i < box.GetChildCount(); i++)
            {
                if (box.GetChild(i) is not HBoxContainer cropLine || cropLine.GetChildCount() != 2)
                {
                    requestCropRowsInside = false;
                    continue;
                }

                requestCropRowsSeen++;
                Rect2 lineRect = cropLine.GetGlobalRect();
                var progress = (Control)cropLine.GetChild(0);
                var handIn = (Control)cropLine.GetChild(1);
                Rect2 progressRect = progress.GetGlobalRect();
                Rect2 handInRect = handIn.GetGlobalRect();
                bool inside = lineRect.Size.X > 0f
                    && lineRect.Position.X >= requestRect.Position.X - 0.5f
                    && lineRect.End.X <= requestRect.End.X + 0.5f
                    && progressRect.Size.X > 0f && progressRect.Size.Y > 0f
                    && handInRect.Size.X > 0f && handInRect.Size.Y > 0f
                    && progressRect.Position.X >= lineRect.Position.X - 0.5f
                    && progressRect.Position.Y >= lineRect.Position.Y - 0.5f
                    && progressRect.End.X <= lineRect.End.X + 0.5f
                    && progressRect.End.Y <= lineRect.End.Y + 0.5f
                    && handInRect.Position.X >= lineRect.Position.X - 0.5f
                    && handInRect.Position.Y >= lineRect.Position.Y - 0.5f
                    && handInRect.End.X <= lineRect.End.X + 0.5f
                    && handInRect.End.Y <= lineRect.End.Y + 0.5f
                    && !lineRect.Intersects(headerRect);
                if (!inside && requestCropDetail.Length == 0)
                {
                    requestCropDetail = "handIn@"
                        + handInRect.Position.X.ToString("0.0") + ","
                        + handInRect.Position.Y.ToString("0.0")
                        + " line=" + lineRect.Size.X.ToString("0.0")
                        + "x" + lineRect.Size.Y.ToString("0.0");
                }

                requestCropRowsInside &= inside;
                for (int r = 0; r < requestHandInRects.Count; r++)
                {
                    requestCropButtonsSeparated &= !requestHandInRects[r].Intersects(handInRect);
                }

                requestHandInRects.Add(handInRect);
            }
        }

        bool requestCropRowsOk = requestCropRowsInside
            && requestCropButtonsSeparated
            && requestCropRowsSeen == expectedRequestCropRows
            && _hud.RequestCropRowCount == expectedRequestCropRows;
        bool requestsFit = requestPanel.Visible
            && requestRect.Size.Y > 0f
            && requestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.RequestRowCount == sim.Content.Requests.Count
            && requestCropRowsOk;
        _hud.CloseRequests();
        if (!requestsFit)
        {
            ok = false;
        }

        // 技能商店面板：与商店/委托同一停靠位，槽位数必须与 Rules.Skills.ShopSlotCount 一致。
        _hud.OpenSkillShop();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control skillPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/SkillShopPanel");
        Rect2 skillRect = skillPanel.GetGlobalRect();
        int skillSlotCount = sim.Rules.Skills.ShopSlotCount;
        bool skillsFit = skillPanel.Visible
            && skillRect.Size.Y > 0f
            && skillRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.SkillShopRowCount == skillSlotCount;
        _hud.CloseSkillShop();
        if (!skillsFit)
        {
            ok = false;
        }

        // 技能详情浮层：打开后必须完整落在竖屏内，且至少有一行内容（效果或空态）。
        bool detailFits = false;
        if (sim.Content.Skills.Count > 0)
        {
            _hud.OpenSkillDetail(sim.Content.Skills[0].Id);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Control detailPanel = _hud.GetNode<Control>("SkillDetailOverlay/SkillDetailPanel");
            Rect2 detailRect = detailPanel.GetGlobalRect();
            detailFits = _hud.SkillDetailOpen
                && detailPanel.Visible
                && detailRect.Size.X > 0f
                && detailRect.Size.Y > 0f
                && detailRect.Position.X >= -0.5f
                && detailRect.Position.Y >= -0.5f
                && detailRect.End.X <= viewport.X + 0.5f
                && detailRect.End.Y <= viewport.Y + 0.5f
                && _hud.SkillDetailEffectRows >= 1;
            _hud.CloseSkillDetail();
            detailFits &= !_hud.SkillDetailOpen;
        }

        if (!detailFits)
        {
            ok = false;
        }

        // 图鉴面板：与技能商店同一停靠位，行数必须与 Content.Bibles 一致。
        _hud.OpenBible();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control biblePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/BiblePanel");
        Rect2 bibleRect = biblePanel.GetGlobalRect();
        bool biblesFit = biblePanel.Visible
            && bibleRect.Size.Y > 0f
            && bibleRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.BibleRowCount == sim.Content.Bibles.Count;
        _hud.CloseBible();
        if (!biblesFit)
        {
            ok = false;
        }

        // 事件日志：与图鉴同一停靠位；行数取 min(20, 日志实体数)，
        // 行矩形互不重叠、不越面板右边界；顶栏「日志」按钮不压暂停按钮。
        _hud.OpenLog();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control logPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/LogPanel");
        Rect2 logRect = logPanel.GetGlobalRect();
        Control logRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogScroll/LogRows");
        int expectedLogRows = Math.Min(20, sim.World.Count<EventLogEntry>());
        bool logRowsOk = true;
        var logRowRects = new List<Rect2>();
        foreach (Node rowNode in logRows.GetChildren())
        {
            if (rowNode is not Control row)
            {
                logRowsOk = false;
                continue;
            }

            Rect2 rowRect = row.GetGlobalRect();
            logRowsOk &= rowRect.Size.X > 0f
                && rowRect.Position.X >= logRect.Position.X - 0.5f
                && rowRect.End.X <= logRect.End.X + 0.5f;
            for (int r = 0; r < logRowRects.Count; r++)
            {
                logRowsOk &= !logRowRects[r].Intersects(rowRect);
            }

            logRowRects.Add(rowRect);
        }

        bool logFits = logPanel.Visible
            && logRect.Size.Y > 0f
            && logRect.Position.X >= -0.5f
            && logRect.Position.Y >= topBarBottom - 0.5f
            && logRect.End.X <= viewport.X + 0.5f
            && logRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.LogRowCount == expectedLogRows
            && logRowsOk;
        int logRowsSeen = _hud.LogRowCount;

        // 分类 tab：5 个按钮同一行、两两不相交、不越面板右边界、不低于标题栏底边。
        Control logHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/HeaderRow");
        Control logFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/FilterRow");
        Rect2 logHeaderRect = logHeader.GetGlobalRect();
        bool logFilterRowOk = _hud.LogFilterTabs == 5;
        var logFilterRects = new List<Rect2>();
        float logFilterY = 0f;
        foreach (Node filterNode in logFilterRow.GetChildren())
        {
            if (filterNode is not Button filterButton)
            {
                logFilterRowOk = false;
                continue;
            }

            Rect2 filterRect = filterButton.GetGlobalRect();
            if (logFilterRects.Count == 0)
            {
                logFilterY = filterRect.Position.Y;
            }

            logFilterRowOk &= filterRect.Size.X > 0f
                && filterRect.Size.Y > 0f
                && Mathf.IsEqualApprox(filterRect.Position.Y, logFilterY)
                && filterRect.Position.X >= logRect.Position.X - 0.5f
                && filterRect.End.X <= logRect.End.X + 0.5f
                && filterRect.Position.Y >= logHeaderRect.End.Y - 0.5f;
            for (int r = 0; r < logFilterRects.Count; r++)
            {
                logFilterRowOk &= !logFilterRects[r].Intersects(filterRect);
            }

            logFilterRects.Add(filterRect);
        }

        logFilterRowOk &= logFilterRects.Count == 5;

        // dev 新档预种 10 株，农场分类一定有记录，且每行仍以「第 N 天」开头。
        _hud.SetLogFilter("farm");
        bool logFarmOk = _hud.LogFilter == "farm" && _hud.LogRowCount >= 1;
        foreach (Node rowNode in logRows.GetChildren())
        {
            logFarmOk &= rowNode is Label farmLabel
                && farmLabel.Text.StartsWith("第 ", StringComparison.Ordinal);
        }

        _hud.SetLogFilter(string.Empty);
        _hud.CloseLog();

        Control logButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton");
        Control pauseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        Rect2 logButtonRect = logButton.GetGlobalRect();
        Rect2 pauseButtonRect = pauseButton.GetGlobalRect();
        bool logButtonInside = logButtonRect.Size.X > 0f
            && logButtonRect.Size.Y > 0f
            && logButtonRect.Position.Y >= topBar.GlobalPosition.Y - 0.5f
            && logButtonRect.End.Y <= topBarBottom + 0.5f
            && logButtonRect.Position.X >= -0.5f
            && logButtonRect.End.X <= viewport.X + 0.5f
            && !logButtonRect.Intersects(pauseButtonRect);

        // 未读红点：先用一条真实命令产生日志让它可见，再断言完全落在「日志」按钮内。
        _simHost.TryBuyItem("watering_can");
        _hud.RefreshLogBadge();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control logBadge = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton/LogBadge");
        Rect2 logBadgeRect = logBadge.GetGlobalRect();
        bool logBadgeInside = logBadge.Visible
            && logBadgeRect.Size.X > 0f
            && logBadgeRect.Size.Y > 0f
            && logBadgeRect.Position.X >= logButtonRect.Position.X - 0.5f
            && logBadgeRect.Position.Y >= logButtonRect.Position.Y - 0.5f
            && logBadgeRect.End.X <= logButtonRect.End.X + 0.5f
            && logBadgeRect.End.Y <= logButtonRect.End.Y + 0.5f;
        if (!logFits || !logButtonInside || !logFilterRowOk || !logFarmOk || !logBadgeInside)
        {
            ok = false;
        }

        // 道具面板：第 4 个 tab 与 6 行道具必须落在 258 高的 PanelBody 内；
        // 每行的「买」「用」「用在此地块」不能越出面板且两两不重叠，
        // 目标标签必须落在 ItemHeader 内且不压金币，4 个 tab 互不重叠。
        if (TryFindCropPlot(sim, matureOnly: false, out int itemTargetPlot, out _))
        {
            _world.SelectPlot(itemTargetPlot);
        }

        _hud.OpenItems();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panelBodyForItems = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        Control itemPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel");
        Control itemRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemScroll/ItemRows");
        Rect2 itemRect = itemPanel.GetGlobalRect();
        float panelBodyBottomForItems = panelBodyForItems.GlobalPosition.Y + panelBodyForItems.Size.Y;
        bool itemsFit = itemPanel.Visible
            && itemRect.Size.Y > 0f
            && itemRect.End.Y <= panelBodyBottomForItems + 0.5f
            && _hud.ItemRowCount == sim.Content.Items.Count;
        bool itemButtonsInside = itemPanel.Visible;
        bool itemButtonsSeparated = itemPanel.Visible;
        int itemButtonsSeen = 0;
        string itemButtonsDetail = string.Empty;
        foreach (Node rowNode in itemRows.GetChildren())
        {
            int rowButtonCount = 0;
            var rowButtonRects = new List<Rect2>(3);
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button button)
                {
                    continue;
                }

                itemButtonsSeen++;
                rowButtonCount++;
                Rect2 buttonRect = button.GetGlobalRect();
                rowButtonRects.Add(buttonRect);
                bool inside = buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= itemRect.Position.X - 0.5f
                    && buttonRect.Position.Y >= itemRect.Position.Y - 0.5f
                    && buttonRect.End.X <= itemRect.End.X + 0.5f
                    && buttonRect.End.Y <= itemRect.End.Y + 0.5f;
                if (!inside && itemButtonsDetail.Length == 0)
                {
                    itemButtonsDetail = button.Text + "@"
                        + buttonRect.Position.X.ToString("0.0") + ","
                        + buttonRect.Position.Y.ToString("0.0") + " "
                        + buttonRect.Size.X.ToString("0.0") + "x"
                        + buttonRect.Size.Y.ToString("0.0");
                }

                itemButtonsInside &= inside;
            }

            itemButtonsSeparated &= rowButtonCount == 3;
            for (int a = 0; a < rowButtonRects.Count; a++)
            {
                for (int b = a + 1; b < rowButtonRects.Count; b++)
                {
                    itemButtonsSeparated &= !rowButtonRects[a].Intersects(rowButtonRects[b]);
                }
            }
        }

        Control itemHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader");
        Control itemGold = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader/ItemGold");
        Control itemTarget = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader/ItemTarget");
        Rect2 itemHeaderRect = itemHeader.GetGlobalRect();
        Rect2 itemGoldRect = itemGold.GetGlobalRect();
        Rect2 itemTargetRect = itemTarget.GetGlobalRect();
        bool itemTargetInside = itemTargetRect.Size.X > 0f
            && itemTargetRect.Size.Y > 0f
            && itemTargetRect.Position.X >= itemHeaderRect.Position.X - 0.5f
            && itemTargetRect.Position.Y >= itemHeaderRect.Position.Y - 0.5f
            && itemTargetRect.End.X <= itemHeaderRect.End.X + 0.5f
            && itemTargetRect.End.Y <= itemHeaderRect.End.Y + 0.5f;
        bool itemTargetSeparated = !itemTargetRect.Intersects(itemGoldRect);

        Control tabsRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/TabsRow");
        Rect2 tabsRect = tabsRow.GetGlobalRect();
        Control[] tabButtons =
        {
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ActionTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/WarehouseTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/SeedTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ItemTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/BuildTab"),
        };
        bool tabsInside = true;
        var tabRects = new Rect2[tabButtons.Length];
        for (int i = 0; i < tabButtons.Length; i++)
        {
            tabRects[i] = tabButtons[i].GetGlobalRect();
            tabsInside &= tabRects[i].Size.X > 0f
                && tabRects[i].Size.Y > 0f
                && tabRects[i].Position.X >= tabsRect.Position.X - 0.5f
                && tabRects[i].Position.Y >= tabsRect.Position.Y - 0.5f
                && tabRects[i].End.X <= tabsRect.End.X + 0.5f
                && tabRects[i].End.Y <= tabsRect.End.Y + 0.5f;
        }

        for (int i = 0; i < tabRects.Length; i++)
        {
            for (int j = i + 1; j < tabRects.Length; j++)
            {
                tabsInside &= !tabRects[i].Intersects(tabRects[j]);
            }
        }

        // 建造面板：第 5 个 tab、建筑行与铺路/拆路/拆除按钮必须落在 PanelBody 内。
        _hud.OpenBuilds();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control buildPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel");
        Control buildRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildRows");
        Control buildActions = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildActions");
        Control buildScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll");
        Rect2 buildRect = buildPanel.GetGlobalRect();
        Rect2 buildScrollRect = buildScroll.GetGlobalRect();
        // 8 栋建筑超出 258 高的 PanelBody，靠 ScrollContainer 滚动；
        // 这里断言滚动区在面板内、每行按钮横向不出界，纵向滚动是设计内行为。
        bool buildFits = buildPanel.Visible
            && buildRect.Size.Y > 0f
            && buildRect.End.Y <= panelBodyBottomForItems + 0.5f
            && buildScrollRect.Size.Y > 0f
            && buildScrollRect.Position.X >= buildRect.Position.X - 0.5f
            && buildScrollRect.End.X <= buildRect.End.X + 0.5f
            && buildScrollRect.Position.Y >= buildRect.Position.Y - 0.5f
            && buildScrollRect.End.Y <= buildRect.End.Y + 0.5f
            && _hud.BuildRowCount == sim.Content.Buildings.Count;
        int buildRowsSeen = 0;
        bool buildRowButtonsInside = true;
        foreach (Node rowNode in buildRowsBox.GetChildren())
        {
            buildRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                buildRowButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            buildRowButtonsInside &= rowButtons == 1;
        }

        int buildActionsSeen = 0;
        bool buildActionsInside = true;
        foreach (Node child in buildActions.GetChildren())
        {
            if (child is not Button actionButton)
            {
                continue;
            }

            buildActionsSeen++;
            Rect2 buttonRect = actionButton.GetGlobalRect();
            buildActionsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        bool buildPanelOk = buildFits
            && buildRowsSeen == _hud.BuildRowCount
            && buildRowButtonsInside
            && buildActionsSeen == 3
            && buildActionsInside;

        // 土地区：行数 = LandParcels.Count，购买/清障按钮不能横向出面板。
        Control buildLandBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildLand");
        int landRowsSeen = 0;
        bool landRowsInside = true;
        foreach (Node rowNode in buildLandBox.GetChildren())
        {
            if (rowNode.Name == "LandTitle")
            {
                continue;
            }

            landRowsSeen++;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button landButton)
                {
                    continue;
                }

                Rect2 buttonRect = landButton.GetGlobalRect();
                landRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }
        }

        bool landPanelOk = landRowsSeen == _hud.LandRowCount
            && _hud.LandRowCount == sim.Content.LandParcels.Count
            && landRowsInside;

        // 加工/组合配方：行数与内容表一致，每行恰好 1 个按钮且横向不出面板。
        Control factoryRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/FactoryRows");
        Control combineRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/CombineRows");
        int factoryRowsSeen = 0;
        bool craftRowsInside = true;
        foreach (Node rowNode in factoryRowsBox.GetChildren())
        {
            if (rowNode is not Control factoryRow)
            {
                craftRowsInside = false;
                continue;
            }

            factoryRowsSeen++;
            int factoryButtons = 0;
            foreach (Node child in factoryRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                factoryButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= factoryButtons == 1;
        }

        int combineRowsSeen = 0;
        foreach (Node rowNode in combineRowsBox.GetChildren())
        {
            if (rowNode is not Control combineRow)
            {
                craftRowsInside = false;
                continue;
            }

            combineRowsSeen++;
            int combineButtons = 0;
            foreach (Node child in combineRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                combineButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= combineButtons == 1;
        }

        bool craftPanelOk = factoryRowsSeen == _hud.FactoryRecipeRowCount
            && _hud.FactoryRecipeRowCount == sim.Content.FactoryRecipes.Count
            && combineRowsSeen == _hud.CombinationRecipeRowCount
            && _hud.CombinationRecipeRowCount == sim.Content.CombinationRecipes.Count
            && craftRowsInside;

        // 工人面板：与商店同一停靠位；雇佣行 = 模板数，在岗行 = 工人数，行内按钮不出面板。
        _hud.OpenWorkers();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control workerPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel");
        Control hireList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/HireList");
        Control workerList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/WorkerList");
        Rect2 workerRect = workerPanel.GetGlobalRect();
        bool workerPanelFits = workerPanel.Visible
            && workerRect.Size.Y > 0f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f;
        int workerHireRowsSeen = 0;
        bool workerButtonsInside = true;
        foreach (Node rowNode in hireList.GetChildren())
        {
            workerHireRowsSeen++;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button hireButton)
                {
                    continue;
                }

                Rect2 buttonRect = hireButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }
        }

        int workerRowsSeen = 0;
        foreach (Node rowNode in workerList.GetChildren())
        {
            workerRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }

            workerButtonsInside &= rowButtons == 3;
        }

        bool workerPanelOk = workerPanelFits
            && workerHireRowsSeen == _hud.WorkerHireRowCount
            && _hud.WorkerHireRowCount == sim.Content.Workers.Count
            && workerRowsSeen == _hud.WorkerRowCount
            && _hud.WorkerRowCount == sim.Rules.Workers.WorkerCount()
            && workerButtonsInside;
        _hud.CloseWorkers();

        // 采集/车库面板：与工人面板同一停靠位；行数与内容表一致，每行 1 个按钮且不出面板。
        _hud.OpenGathering();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control gatherPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control gatherRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll/GatherRows");
        Rect2 gatherRect = gatherPanel.GetGlobalRect();
        int gatherRowsSeen = 0;
        bool gatherRowsInside = gatherPanel.Visible
            && gatherRect.Size.Y > 0f
            && gatherRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && gatherRect.Position.X >= -0.5f
            && gatherRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in gatherRows.GetChildren())
        {
            gatherRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button gatherButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = gatherButton.GetGlobalRect();
                gatherRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= gatherRect.Position.X - 0.5f
                    && buttonRect.End.X <= gatherRect.End.X + 0.5f
                    && buttonRect.Position.Y >= gatherRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= gatherRect.End.Y + 0.5f;
            }

            gatherRowsInside &= rowButtons == 1;
        }

        bool gatherPanelOk = gatherRowsInside
            && gatherRowsSeen == _hud.GatherRowCount
            && _hud.GatherRowCount == sim.Content.GatheringNodes.Count;
        _hud.CloseGathering();

        _hud.OpenVehicles();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control vehiclePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/VehiclePanel");
        Control vehicleRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/VehiclePanel/VehicleVBox/VehicleScroll/VehicleRows");
        Rect2 vehicleRect = vehiclePanel.GetGlobalRect();
        int vehicleRowsSeen = 0;
        bool vehicleRowsInside = vehiclePanel.Visible
            && vehicleRect.Size.Y > 0f
            && vehicleRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && vehicleRect.Position.X >= -0.5f
            && vehicleRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in vehicleRows.GetChildren())
        {
            vehicleRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button vehicleButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = vehicleButton.GetGlobalRect();
                vehicleRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= vehicleRect.Position.X - 0.5f
                    && buttonRect.End.X <= vehicleRect.End.X + 0.5f
                    && buttonRect.Position.Y >= vehicleRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= vehicleRect.End.Y + 0.5f;
            }

            vehicleRowsInside &= rowButtons == 1;
        }

        bool vehiclePanelOk = vehicleRowsInside
            && vehicleRowsSeen == _hud.VehicleRowCount
            && _hud.VehicleRowCount == sim.Content.Vehicles.Count;
        _hud.CloseVehicles();

        // 成长面板：执照 + 研究树都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，研究区有真实前置链。
        _hud.OpenGrowth();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control growthPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GrowthPanel");
        Control growthLicenseList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        Control growthResearchList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
        Rect2 growthRect = growthPanel.GetGlobalRect();
        int growthButtonsSeen = 0;
        bool growthRowsInside = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f;
        foreach (Control growthList in new[] { growthLicenseList, growthResearchList })
        {
            foreach (Node rowNode in growthList.GetChildren())
            {
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button growthButton)
                    {
                        continue;
                    }

                    growthButtonsSeen++;
                    Rect2 buttonRect = growthButton.GetGlobalRect();
                    // 纵向超出面板的是滚动区里的后续行，只校验横向；
                    // 按钮不能跑到面板上沿之外。
                    growthRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= growthRect.Position.X - 0.5f
                        && buttonRect.End.X <= growthRect.End.X + 0.5f
                        && buttonRect.Position.Y >= growthRect.Position.Y - 0.5f;
                }
            }
        }

        bool growthPanelOk = growthRowsInside
            && _hud.LicenseRowCount == sim.Content.Licenses.Count
            && _hud.ResearchRowCount == sim.Content.Research.Count
            && growthButtonsSeen == _hud.LicenseRowCount + _hud.ResearchRowCount
            && _hud.LicenseRowText("strawberry_license").Contains("草莓", StringComparison.Ordinal)
            && _hud.ResearchRowText("carrot_breed").Contains("前置", StringComparison.Ordinal);
        _hud.CloseGrowth();

        // 城镇面板：场所 + 投资都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，场所条件与投资分红有真实文案。
        _hud.OpenTown();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control townPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TownPanel");
        Control townPlaceList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/PlaceList");
        Control townInvestmentList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/InvestmentList");
        Rect2 townRect = townPanel.GetGlobalRect();
        int townButtonsSeen = 0;
        bool townRowsInside = townPanel.Visible
            && townRect.Size.Y > 0f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f;
        foreach (Control townList in new[] { townPlaceList, townInvestmentList })
        {
            foreach (Node rowNode in townList.GetChildren())
            {
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button townButton)
                    {
                        continue;
                    }

                    townButtonsSeen++;
                    Rect2 buttonRect = townButton.GetGlobalRect();
                    townRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= townRect.Position.X - 0.5f
                        && buttonRect.End.X <= townRect.End.X + 0.5f
                        && buttonRect.Position.Y >= townRect.Position.Y - 0.5f;
                }
            }
        }

        bool townPanelOk = townRowsInside
            && _hud.PlaceRowCount == sim.Content.Places.Count
            && _hud.InvestmentRowCount == sim.Content.Investments.Count
            && townButtonsSeen == _hud.PlaceRowCount + _hud.InvestmentRowCount
            && _hud.PlaceRowText("farmers_market").Contains(
                "建成任意 3 栋建筑",
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "月分红",
                StringComparison.Ordinal);
        _hud.CloseTown();

        // 观光面板：行数必须等于内容表，行内按钮横向与纵向都不出面板，
        // 评分、发现条件与状态文案有真实内容。
        _hud.OpenTours();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control tourPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TourPanel");
        Control tourList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourScroll/TourRows/TourList");
        Rect2 tourRect = tourPanel.GetGlobalRect();
        int tourButtonsSeen = 0;
        bool tourRowsInside = tourPanel.Visible
            && tourRect.Size.Y > 0f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in tourList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button tourButton)
                {
                    continue;
                }

                tourButtonsSeen++;
                Rect2 buttonRect = tourButton.GetGlobalRect();
                tourRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= tourRect.Position.X - 0.5f
                    && buttonRect.End.X <= tourRect.End.X + 0.5f
                    && buttonRect.Position.Y >= tourRect.Position.Y - 0.5f;
            }
        }

        bool tourPanelOk = tourRowsInside
            && _hud.TourRowCount == sim.Content.Tours.Count
            && tourButtonsSeen == _hud.TourRowCount
            && _hud.TourRowText("farm_walk").Contains("建筑 3 栋", StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("仓库有 草莓", StringComparison.Ordinal);
        _hud.CloseTours();

        // 评鉴面板：3 行赛事、每行 2 个按钮，行/按钮都不出面板；
        // 文案里同时有参赛作物与数量、报名费与头名奖金。
        _hud.OpenContests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control contestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/ContestPanel");
        Control contestList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestScroll/ContestRows/ContestList");
        Rect2 contestRect = contestPanel.GetGlobalRect();
        int contestButtonsSeen = 0;
        bool contestRowsInside = contestPanel.Visible
            && contestRect.Size.Y > 0f
            && contestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && contestRect.Position.X >= -0.5f
            && contestRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in contestList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not HBoxContainer actions)
                {
                    continue;
                }

                foreach (Node actionNode in actions.GetChildren())
                {
                    if (actionNode is not Button contestButton)
                    {
                        continue;
                    }

                    contestButtonsSeen++;
                    Rect2 buttonRect = contestButton.GetGlobalRect();
                    contestRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= contestRect.Position.X - 0.5f
                        && buttonRect.End.X <= contestRect.End.X + 0.5f
                        && buttonRect.Position.Y >= contestRect.Position.Y - 0.5f
                        && buttonRect.End.Y <= contestRect.End.Y + 0.5f;
                }
            }
        }

        bool contestPanelOk = contestRowsInside
            && _hud.ContestRowCount == sim.Content.Contests.Count
            && _hud.ContestRowCount == 3
            && contestButtonsSeen == _hud.ContestRowCount * 2
            && _hud.ContestRowText("egg_show").Contains("鸡蛋×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("头名 220 金", StringComparison.Ordinal)
            && _hud.ContestRowText("berry_show").Contains("草莓×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("开放", StringComparison.Ordinal);
        _hud.CloseContests();

        // 剧情弹窗：标题、正文与选项都落在竖屏内；选项按钮不出面板。
        _hud.OpenStories();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control storyOverlay = _hud.GetNode<Control>("StoryOverlay");
        Control storyPanel = _hud.GetNode<Control>("StoryOverlay/StoryPanel");
        Control storyRows = _hud.GetNode<Control>(
            "StoryOverlay/StoryPanel/StoryVBox/StoryScroll/StoryRows");
        Rect2 storyRect = storyPanel.GetGlobalRect();
        int storyButtonsSeen = 0;
        bool storyRowsInside = storyOverlay.Visible
            && storyRect.Size.X > 0f
            && storyRect.Size.Y > 0f
            && storyRect.Position.X >= -0.5f
            && storyRect.Position.Y >= -0.5f
            && storyRect.End.X <= viewport.X + 0.5f
            && storyRect.End.Y <= viewport.Y + 0.5f;
        foreach (Node card in storyRows.GetChildren())
        {
            foreach (Node child in card.GetChildren())
            {
                if (child is not VBoxContainer choices)
                {
                    continue;
                }

                foreach (Node choiceNode in choices.GetChildren())
                {
                    if (choiceNode is not Button storyChoiceButton)
                    {
                        continue;
                    }

                    storyButtonsSeen++;
                    Rect2 buttonRect = storyChoiceButton.GetGlobalRect();
                    storyRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= storyRect.Position.X - 0.5f
                        && buttonRect.End.X <= storyRect.End.X + 0.5f
                        && buttonRect.Position.Y >= storyRect.Position.Y - 0.5f
                        && buttonRect.End.Y <= storyRect.End.Y + 0.5f;
                }
            }
        }

        bool storyPanelOk = storyRowsInside
            && _hud.StoryRowCount >= 1
            && _hud.StoryRowText("festival_invite").Contains(
                "丰收节邀请",
                StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2
            && storyButtonsSeen == 2;
        _hud.CloseStory();

        // 顾客订单条：订单文案与「交付」按钮都必须落在顶栏内，不能把顶栏撑出竖屏。
        bool orderBarOk = false;
        string orderText = _hud.OrderText;
        if (_hud.OrderBarVisible)
        {
            Control orderBar = _hud.GetNode<Control>(
                "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
            Control orderButton = _hud.GetNode<Control>(
                "SafeMargin/VBox/TopBar/TopVBox/OrderBar/OrderButton");
            Rect2 orderRect = orderBar.GetGlobalRect();
            Rect2 orderButtonRect = orderButton.GetGlobalRect();
            orderBarOk = orderRect.Size.X > 0f
                && orderRect.Size.Y > 0f
                && orderRect.Position.Y >= topBar.GlobalPosition.Y - 0.5f
                && orderRect.End.Y <= topBarBottom + 0.5f
                && orderRect.End.X <= viewport.X + 0.5f
                && orderButtonRect.Size.X > 0f
                && orderButtonRect.Size.Y > 0f
                && orderButtonRect.Position.X >= orderRect.Position.X - 0.5f
                && orderButtonRect.End.X <= orderRect.End.X + 0.5f
                && orderButtonRect.Position.Y >= orderRect.Position.Y - 0.5f
                && orderButtonRect.End.Y <= orderRect.End.Y + 0.5f
                && _hud.OrderDeliverEnabled
                && orderText.Contains("单价", StringComparison.Ordinal)
                && orderText.Contains("剩余", StringComparison.Ordinal);
        }

        if (!orderBarOk)
        {
            ok = false;
        }

        if (!gatherPanelOk || !vehiclePanelOk || !growthPanelOk || !townPanelOk
            || !tourPanelOk || !contestPanelOk || !storyPanelOk)
        {
            ok = false;
        }

        // 地块进阶操作：复耕/撂荒/种植计划/指定工人四个控件必须落在信息面板内，不能压底栏。
        bool plotOpsFits = false;
        bool plotOpsControlsInside = false;
        int plotPlanItemsSeen = 0;
        int plotWorkerItemsSeen = 0;
        int expectedPlotPlanItems = 1;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            if (sim.Content.Crops[handle].Plantable)
            {
                expectedPlotPlanItems++;
            }
        }

        Rect2 plotOpsRect = default;
        if (TryFindEmptyPlot(sim, out int fontPlot, out _))
        {
            _world.SelectPlot(fontPlot);
            _hud.ShowPlot(_world.GetPlotInfo(fontPlot));
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            Control infoPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/InfoPanel");
            plotOpsRect = infoPanel.GetGlobalRect();
            bool infoFits = infoPanel.Visible
                && plotOpsRect.Size.Y > 0f
                && plotOpsRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
                && plotOpsRect.Position.X >= -0.5f
                && plotOpsRect.End.X <= viewport.X + 0.5f;
            string[] plotControls =
            {
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotButtonRow/TillButton",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotButtonRow/FallowButton",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotOptionRow/PlanOption",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotOptionRow/WorkerOption",
            };
            bool controlsInside = true;
            foreach (string controlPath in plotControls)
            {
                Control control = _hud.GetNode<Control>(controlPath);
                Rect2 rect = control.GetGlobalRect();
                controlsInside &= rect.Size.X > 0f
                    && rect.Size.Y > 0f
                    && rect.Position.X >= plotOpsRect.Position.X - 0.5f
                    && rect.Position.Y >= plotOpsRect.Position.Y - 0.5f
                    && rect.End.X <= plotOpsRect.End.X + 0.5f
                    && rect.End.Y <= plotOpsRect.End.Y + 0.5f;
            }

            plotPlanItemsSeen = _hud.PlotPlanItemCount;
            plotWorkerItemsSeen = _hud.PlotWorkerItemCount;
            bool itemsOk = plotPlanItemsSeen == expectedPlotPlanItems
                && plotWorkerItemsSeen == sim.Rules.Workers.WorkerCount() + 1;
            plotOpsControlsInside = controlsInside;
            plotOpsFits = infoFits && controlsInside && itemsOk;
        }

        _hud.ClearSelection();

        // --demo=build-place 的同一链路：点建筑 → 世界层按 Validate 逐格算高亮 → 退出。
        EnterBuildPlacementDemo();
        bool buildHighlightOk = _world.PlacementActive
            && _world.PlacementKind == BuildPlacementKind.Building
            && _world.PlacementHighlightCount > 0;
        int buildHighlightCount = _world.PlacementHighlightCount;
        _hud.CancelBuildMode();
        buildHighlightOk &= !_world.PlacementActive;
        if (!buildHighlightOk)
        {
            ok = false;
        }

        _hud.OpenActions();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!itemsFit || !itemButtonsInside || !itemButtonsSeparated
            || !itemTargetInside || !itemTargetSeparated || !tabsInside
            || !buildPanelOk || !landPanelOk || !craftPanelOk || !workerPanelOk
            || !growthPanelOk || !townPanelOk || !plotOpsFits)
        {
            ok = false;
        }

        float zoom = _cameraRig.CurrentZoom;
        float coveredWidth = _world.WorldRect.Size.X * zoom;
        float coveredHeight = _world.WorldRect.Size.Y * zoom;
        // FitCamera 在 HUD 上下各留 8px 呼吸空间，验收用同一口径。
        float availableHeight = viewport.Y - (bandTop + 8f) - (bandBottom + 8f);
        // cover：宽高都必须铺满可视区，任何一边露出空底色都算失败。
        bool cameraOk = zoom > 0f
            && coveredWidth >= viewport.X - 1f
            && coveredHeight >= availableHeight - 1f;
        if (!cameraOk)
        {
            ok = false;
        }

        report.AppendLine(
            "viewport=" + viewport.X.ToString("0") + "x" + viewport.Y.ToString("0")
            + " topBarBottom=" + topBarBottom.ToString("0.0")
            + " actionBarBottom=" + actionBarBottom.ToString("0.0")
            + " bandTop=" + bandTop.ToString("0.0")
            + " bandBottom=" + bandBottom.ToString("0.0"));
        report.AppendLine(
            "cameraZoom=" + zoom.ToString("0.###")
            + " covered=" + coveredWidth.ToString("0.0") + "x" + coveredHeight.ToString("0.0"));
        report.AppendLine(
            "bars_inside=" + barsInside + " band_ok=" + bandOk
            + " bottom_gap=" + bottomGap.ToString("0.0") + "/" + BottomBarMinGap.ToString("0")
            + " bottom_gap_ok=" + bottomGapOk + " camera_ok=" + cameraOk
            + " title_inside=" + titleInside + " layers_ok=" + layersOk
            + " warehouse_fits=" + warehouseFits
            + " warehouse_rect=" + warehouseRect.Position.X.ToString("0.0") + ","
            + warehouseRect.Position.Y.ToString("0.0") + " "
            + warehouseRect.Size.X.ToString("0.0") + "x" + warehouseRect.Size.Y.ToString("0.0")
            + " warehouse_bottom=" + warehouseBottom.ToString("0.0")
            + " panel_body_bottom=" + panelBodyBottom.ToString("0.0")
            + " quantity_controls_inside=" + quantityControlsInside
            + " menu_inside=" + menuInside + " story_button_inside=" + storyButtonInside
            + " system_inside=" + systemInside
            + " system_buttons_inside=" + systemButtonsInside
            + " system_audio_inside=" + systemAudioInside
            + " system_slots_inside=" + systemSlotsInside
            + " " + slotLayoutDetail
            + " resume_prompt_inside=" + resumePromptInside
            + " shop_fits=" + shopFits
            + " shop_rect=" + shopRect.Position.X.ToString("0.0") + "," + shopRect.Position.Y.ToString("0.0")
            + " " + shopRect.Size.X.ToString("0.0") + "x" + shopRect.Size.Y.ToString("0.0")
            + " shop_bottom=" + shopRect.End.Y.ToString("0.0")
            + " action_top=" + actionBar.GlobalPosition.Y.ToString("0.0")
            + " shop_rows=" + _hud.ShopRowCount + "/" + sim.Content.Animals.Count
            + " requests_fits=" + requestsFit
            + " request_rect=" + requestRect.Position.X.ToString("0.0") + "," + requestRect.Position.Y.ToString("0.0")
            + " " + requestRect.Size.X.ToString("0.0") + "x" + requestRect.Size.Y.ToString("0.0")
            + " request_bottom=" + requestRect.End.Y.ToString("0.0")
            + " request_rows=" + _hud.RequestRowCount + "/" + sim.Content.Requests.Count
            + " request_crop_rows=" + requestCropRowsSeen + "/" + expectedRequestCropRows
            + " request_crop_rows_ok=" + requestCropRowsOk
            + " request_crop_detail=" + requestCropDetail
            + " skills_fits=" + skillsFit
            + " skill_rect=" + skillRect.Position.X.ToString("0.0") + "," + skillRect.Position.Y.ToString("0.0")
            + " " + skillRect.Size.X.ToString("0.0") + "x" + skillRect.Size.Y.ToString("0.0")
            + " skill_bottom=" + skillRect.End.Y.ToString("0.0")
            + " skill_rows=" + _hud.SkillShopRowCount + "/" + skillSlotCount
            + " bibles_fits=" + biblesFit
            + " bible_rect=" + bibleRect.Position.X.ToString("0.0") + "," + bibleRect.Position.Y.ToString("0.0")
            + " " + bibleRect.Size.X.ToString("0.0") + "x" + bibleRect.Size.Y.ToString("0.0")
            + " bible_bottom=" + bibleRect.End.Y.ToString("0.0")
            + " bible_rows=" + _hud.BibleRowCount + "/" + sim.Content.Bibles.Count
            + " log_fits=" + logFits
            + " log_rect=" + logRect.Position.X.ToString("0.0") + "," + logRect.Position.Y.ToString("0.0")
            + " " + logRect.Size.X.ToString("0.0") + "x" + logRect.Size.Y.ToString("0.0")
            + " log_bottom=" + logRect.End.Y.ToString("0.0")
            + " log_rows=" + logRowsSeen + "/" + expectedLogRows
            + " log_button_inside=" + logButtonInside
            + " log_filter_tabs=" + _hud.LogFilterTabs + " log_filter_row_ok=" + logFilterRowOk
            + " log_farm_ok=" + logFarmOk
            + " log_badge_inside=" + logBadgeInside
            + " log_badge_rect=" + logBadgeRect.Position.X.ToString("0.0") + ","
            + logBadgeRect.Position.Y.ToString("0.0") + " "
            + logBadgeRect.Size.X.ToString("0.0") + "x"
            + logBadgeRect.Size.Y.ToString("0.0")
            + " items_fits=" + itemsFit
            + " item_rect=" + itemRect.Position.X.ToString("0.0") + "," + itemRect.Position.Y.ToString("0.0")
            + " " + itemRect.Size.X.ToString("0.0") + "x" + itemRect.Size.Y.ToString("0.0")
            + " item_bottom=" + itemRect.End.Y.ToString("0.0")
            + " panel_body_bottom=" + panelBodyBottomForItems.ToString("0.0")
            + " item_rows=" + _hud.ItemRowCount + "/" + sim.Content.Items.Count
            + " item_buttons_inside=" + itemButtonsInside
            + " item_buttons_separated=" + itemButtonsSeparated
            + " item_buttons_seen=" + itemButtonsSeen
            + " item_target_inside=" + itemTargetInside
            + " item_target_separated=" + itemTargetSeparated
            + " item_target=" + _hud.ItemTargetLabel
            + " item_bad=" + itemButtonsDetail
            + " tabs_inside=" + tabsInside
            + " build_fits=" + buildFits
            + " build_rect=" + buildRect.Position.X.ToString("0.0") + ","
            + buildRect.Position.Y.ToString("0.0") + " "
            + buildRect.Size.X.ToString("0.0") + "x" + buildRect.Size.Y.ToString("0.0")
            + " build_bottom=" + buildRect.End.Y.ToString("0.0")
            + " build_rows=" + buildRowsSeen + "/" + sim.Content.Buildings.Count
            + " build_row_buttons=" + buildRowButtonsInside
            + " build_actions=" + buildActionsSeen
            + " build_actions_inside=" + buildActionsInside
            + " build_ok=" + buildPanelOk
            + " land_rows=" + landRowsSeen + "/" + sim.Content.LandParcels.Count
            + " land_buttons_inside=" + landRowsInside
            + " land_ok=" + landPanelOk
            + " craft_factory_rows=" + factoryRowsSeen + "/" + sim.Content.FactoryRecipes.Count
            + " craft_combine_rows=" + combineRowsSeen + "/" + sim.Content.CombinationRecipes.Count
            + " craft_buttons_inside=" + craftRowsInside
            + " craft_ok=" + craftPanelOk
            + " worker_fits=" + workerPanelFits
            + " worker_rect=" + workerRect.Position.X.ToString("0.0") + ","
            + workerRect.Position.Y.ToString("0.0") + " "
            + workerRect.Size.X.ToString("0.0") + "x" + workerRect.Size.Y.ToString("0.0")
            + " worker_bottom=" + workerRect.End.Y.ToString("0.0")
            + " worker_hire_rows=" + workerHireRowsSeen + "/" + sim.Content.Workers.Count
            + " worker_rows=" + workerRowsSeen + "/" + sim.Rules.Workers.WorkerCount()
            + " worker_buttons_inside=" + workerButtonsInside
            + " worker_ok=" + workerPanelOk
            + " growth_fits=" + growthRowsInside
            + " growth_rect=" + growthRect.Position.X.ToString("0.0") + ","
            + growthRect.Position.Y.ToString("0.0") + " "
            + growthRect.Size.X.ToString("0.0") + "x" + growthRect.Size.Y.ToString("0.0")
            + " growth_bottom=" + growthRect.End.Y.ToString("0.0")
            + " growth_buttons=" + growthButtonsSeen
            + " growth_ok=" + growthPanelOk
            + " town_fits=" + townRowsInside
            + " town_buttons=" + townButtonsSeen
            + " town_ok=" + townPanelOk
            + " tour_fits=" + tourRowsInside
            + " tour_rect=" + tourRect.Position.X.ToString("0.0") + ","
            + tourRect.Position.Y.ToString("0.0") + " "
            + tourRect.Size.X.ToString("0.0") + "x" + tourRect.Size.Y.ToString("0.0")
            + " tour_bottom=" + tourRect.End.Y.ToString("0.0")
            + " tour_buttons=" + tourButtonsSeen
            + " tour_ok=" + tourPanelOk
            + " contest_fits=" + contestRowsInside
            + " contest_rect=" + contestRect.Position.X.ToString("0.0") + ","
            + contestRect.Position.Y.ToString("0.0") + " "
            + contestRect.Size.X.ToString("0.0") + "x" + contestRect.Size.Y.ToString("0.0")
            + " contest_bottom=" + contestRect.End.Y.ToString("0.0")
            + " contest_rows=" + _hud.ContestRowCount
            + " contest_buttons=" + contestButtonsSeen
            + " contest_ok=" + contestPanelOk
            + " story_fits=" + storyRowsInside
            + " story_rect=" + storyRect.Position.X.ToString("0.0") + ","
            + storyRect.Position.Y.ToString("0.0") + " "
            + storyRect.Size.X.ToString("0.0") + "x" + storyRect.Size.Y.ToString("0.0")
            + " story_rows=" + _hud.StoryRowCount
            + " story_buttons=" + storyButtonsSeen
            + " story_ok=" + storyPanelOk
            + " order_ok=" + orderBarOk
            + " order_text=[" + orderText + "]"
            + " plot_ops_fits=" + plotOpsFits
            + " plot_ops_rect=" + plotOpsRect.Position.X.ToString("0.0") + ","
            + plotOpsRect.Position.Y.ToString("0.0") + " "
            + plotOpsRect.Size.X.ToString("0.0") + "x" + plotOpsRect.Size.Y.ToString("0.0")
            + " plot_ops_bottom=" + plotOpsRect.End.Y.ToString("0.0")
            + " plot_ops_controls_inside=" + plotOpsControlsInside
            + " plot_plan_items=" + plotPlanItemsSeen + "/" + expectedPlotPlanItems
            + " plot_worker_items=" + plotWorkerItemsSeen
            + " build_highlight=" + buildHighlightCount
            + " build_highlight_ok=" + buildHighlightOk
            + " detail_fits=" + detailFits
            + " warehouse_fits=" + warehouseFits
            + " quantity_controls=" + quantityControlsInside
            + " weather_fits=" + weatherFits
            + " weather_controls=" + weatherControlsInside
            + " rain=" + atmosphereLayer.Layer + " ui=" + uiLayer.Layer);
        report.AppendLine("result=" + (ok ? "PASS" : "FAIL"));

        GD.Print(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    private static string BuildFontCheckSample(ISimulation sim)
    {
        var sample = new StringBuilder();
        sample.Append("金币天气速度继续暂停地块空地可播种撂荒选择作物后点播种阶段已成熟水分预计单位约金浇水收获卖");
        sample.Append("卖出估值选中单价卖光仓库");
        sample.Append("没有这个内容目标不存在参数不对不够还差这不是可耕种的地块这块地在撂荒已经有作物了工人正在这块地上作业");
        sample.Append("这种作物不能播种当前季节不能种这种作物还没解锁这块地上没有作物还没成熟再等等这块地没有撂荒库存不够");
        sample.Append("这个速度档不可用操作失败错误码收获单位灾害清除了株挂机结算检测到系统时间回拨");
        sample.Append("仓库种子操作季节加工生产动物产出鸡蛋牛奶面粉当前选择");
        sample.Append("菜单保存读取关闭系统槽位保存时间暂无存档已读取自动续开始新游戏删除档");
        sample.Append("建筑动物加工开工喂食饥饿存栏饲料产出配方原料成品空闲进度");
        sample.Append("加工配方组合配方炖菜蔬菜锅慢熬小时手续费");
        sample.Append("商店购买已养价入");
        sample.Append("委托接单交付已完成已过期缺货待接单进度剩月农场早餐丰收集市奖励期限");
        sample.Append("技能稀有传说普通已售刷新下次自动天买到获得货架勤快之手好收成绿拇指市场嗅觉省种能手黄金季节");
        sample.Append("成长执照研究树已解锁已完成覆盖作物建筑配方前置未满足已满足购买研究全局售价改良品种提高草莓栽培土壤学胡萝卜育种南瓜育种草莓执照商店执照加工执照");
        sample.Append("城镇场所投资份额分红追加已满额未入股开放已开放条件农夫市集茶馆天文台面包坊债券粮仓基金磨坊股份建成任意栋完成研究");
        sample.Append("详情关闭效果产量加成售价窗口商店权重生长速度浇水收获单位额外开垦块无附加效果");
        sample.Append("图鉴已发现未发现？？？新图鉴");
        sample.Append("日志还没有记录第天卖货收入加工完成喂了一头动买道具现有种下成熟");
        sample.Append("全部农场市场动物商店没有这类记录");
        sample.Append("道具洒水壶肥料加价牌增产喷剂堆肥自动喷灌持有单价已用完已达上限买用");
        sample.Append("建造铺路拆路拆除建筑退出占地放置点左上角草地道路选择建筑或道路");
        sample.Append("土地待售已购清障障碍碎石堆购买北边乱石坡后山空地无障碍已清障先清理山石才能买地这块地已经买过了这块地没有山石这块地已经清障了要先买前面的地块");
        sample.Append("买下");
        sample.Append("这栋建筑还没解锁超出地图范围这块地不能占用已被占用这里没有建筑不是道路不是草地地图上没有道路");
        sample.Append("用在此地块目标未选中地块这块地没有作物道具用完了");
        sample.Append("补满全田水分给作物追加生长进度每单位金额外大幅");
        sample.Append("胡萝卜玉米南瓜番茄雨晴春夏秋冬");
        sample.Append("本周下周预告当季可种天气效果生长水分灾害周逐时日历未配置");
        sample.Append("全部卖出数量数量选择");
        sample.Append("顾客订单早餐店奶站收单价剩余天交付");
        sample.Append("音量主音效音乐百分比");
        sample.Append("交1先接这条委托这条委托不要这种作物这项已经交齐");
        sample.Append("·×「」（）,./:;!?()：，。、；！？");

        for (int i = 0; i < sim.Content.Crops.Count; i++)
        {
            sample.Append(sim.Content.Crops[i].Name);
        }

        for (int i = 0; i < sim.Content.Customers.Count; i++)
        {
            sample.Append(sim.Content.Customers[i].Name);
        }

        for (int i = 0; i < sim.Content.Weathers.Count; i++)
        {
            sample.Append(sim.Content.Weathers[i].Name);
        }

        for (int i = 0; i < sim.Content.Skills.Count; i++)
        {
            sample.Append(sim.Content.Skills[i].Name);
            sample.Append(sim.Content.Skills[i].Description);
        }

        for (int i = 0; i < sim.Content.Licenses.Count; i++)
        {
            sample.Append(sim.Content.Licenses[i].Name);
            sample.Append(sim.Content.Licenses[i].Description);
        }

        for (int i = 0; i < sim.Content.Research.Count; i++)
        {
            sample.Append(sim.Content.Research[i].Name);
            sample.Append(sim.Content.Research[i].Description);
        }

        for (int i = 0; i < sim.Content.Places.Count; i++)
        {
            sample.Append(sim.Content.Places[i].Name);
            sample.Append(sim.Content.Places[i].Description);
            sample.Append(sim.Content.Places[i].TermExplain);
        }

        for (int i = 0; i < sim.Content.Investments.Count; i++)
        {
            sample.Append(sim.Content.Investments[i].Name);
            sample.Append(sim.Content.Investments[i].Description);
        }

        return sample.ToString();
    }

    private void CaptureScreenshotAndQuit()
    {
        string? directory = Path.GetDirectoryName(_shotPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Image? image = GetViewport().GetTexture().GetImage();
        if (image is null || image.GetWidth() == 0 || image.GetHeight() == 0)
        {
            GD.PushError("[Funfun] 截图失败：viewport 没有可用图像");
            GetTree().Quit(1);
            return;
        }

        Error error = image.SavePng(_shotPath);
        if (error != Error.Ok)
        {
            GD.PushError("[Funfun] 截图保存失败 " + _shotPath + "：" + error);
            GetTree().Quit(1);
            return;
        }

        GD.Print("[Funfun] 截图已保存：" + _shotPath + "（"
            + image.GetWidth() + "×" + image.GetHeight() + "）");
        GetTree().Quit(0);
    }

    private static bool HasUserArg(string arg)
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value == arg)
            {
                return true;
            }
        }

        return false;
    }
}
