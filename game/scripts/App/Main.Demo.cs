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
    /// <item><c>--view=1080x1920</c>：强制窗口物理尺寸（CI 三档分辨率截图）。</item>
    /// <item><c>--demo=select|mature|warehouse|quantity|weather|spring|autumn|rain|night|sold|seeds|crop-detail|items|item-detail|item-used|item-plot|build|build-place|build-detail|land|workers|worker-detail|plot-plan|gather|gather-detail|vehicle|vehicle-detail|license|research|growth-detail|place|invest|town-detail|tours|tour-detail|contest|contest-detail|story|order|craft|recipe-detail|building|animal|shop|animal-detail|bought|requests|request-delivered|request-detail|skills|skill-bought|skill-detail|bibles|bible-discovered|bible-detail|log|log-filter|log-unread|nightrain|pause|system|settings-audio|slots|mods|help|onboarding|empty-warehouse|empty-shop|empty-workers|empty-log|toast-fail</c>：截图前驱动对应表现层状态；<c>empty-*</c> 需配合 <c>--empty-content</c>。</item>
    /// <item><c>--fontcheck</c>：检查默认中文字体覆盖 HUD 文案，并断言竖屏布局。</item>
    /// <item><c>--uiaudit</c>：遍历 UI 树，断言整数缩放/整数尺寸/最近邻纹理/触控热区。</item>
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
            else if (value.StartsWith(ViewArgumentPrefix, StringComparison.Ordinal))
            {
                TryParseViewSize(value.Substring(ViewArgumentPrefix.Length), out _viewSize);
            }
            else if (value == FontCheckArgument)
            {
                _fontCheckRequested = true;
            }
            else if (value == UiAuditArgument)
            {
                _uiAuditRequested = true;
            }
            else if (value == EmptyCheckArgument)
            {
                _emptyCheckRequested = true;
            }
        }

        if (_viewSize.X > 0 && _viewSize.Y > 0)
        {
            GetTree().Root.Size = _viewSize;
            DisplayServer.WindowSetSize(_viewSize);
        }
    }

    private static bool TryParseViewSize(string text, out Vector2I size)
    {
        size = Vector2I.Zero;
        int separator = text.IndexOf('x', StringComparison.Ordinal);
        if (separator <= 0 || separator >= text.Length - 1)
        {
            separator = text.IndexOf('X', StringComparison.Ordinal);
        }

        if (separator <= 0 || separator >= text.Length - 1)
        {
            GD.PushWarning("[Funfun] --view= 需要形如 1170x2532 的尺寸，已忽略：" + text);
            return false;
        }

        if (!int.TryParse(text.AsSpan(0, separator), out int width)
            || !int.TryParse(text.AsSpan(separator + 1), out int height)
            || width <= 0
            || height <= 0)
        {
            GD.PushWarning("[Funfun] --view= 尺寸非法，已忽略：" + text);
            return false;
        }

        size = new Vector2I(width, height);
        return true;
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

            case "spring":
                // 春：09:00 起推进 30 tick 到 11:00，聚焦水池展示春绿与水岸静态高光/波纹。
                _simHost.StepTicks(30);
                SettleEnvironmentForShot();
                FocusWaterPondForDemo(sim);
                return;

            case "autumn":
                // 秋：只推进 tick 到秋季 09:00，默认全景展示秋黄与丰收季干草垛/木桶。
                StepToSeason(sim, 2, 9);
                SettleEnvironmentForShot();
                return;

            case "rain":
                // 雨：推进到 19:00 雨天（未入夜），湿润度已满，聚焦水池。
                StepToHour(sim, 19);
                SettleEnvironmentForShot();
                FocusWaterPondForDemo(sim);
                return;

            case "night":
                // 夜：推进到次日 04:00（NightEndHour 前、HourlyWeather 晴天），
                // 默认全景展示夜晚偏蓝 CanvasModulate 且无雨天湿残留。
                StepToHour(sim, 4);
                SettleEnvironmentForShot();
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

            case "crop-detail":
                // 作物详情浮层：种子面板上方居中 760×420 浮层，胡萝卜 12 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenSeeds();
                _hud.OpenCropDetail("carrot");
                return;

            case "items":
                // 道具面板：6 条内容、持有数与单价都来自内容表与 Rules。
                AdvanceToDaytime(sim);
                _hud.OpenItems();
                return;

            case "item-detail":
                // 道具详情：道具面板上方居中 760×420 浮层，展示「肥料」6 行只读字段。
                AdvanceToDaytime(sim);
                _hud.OpenItems();
                _hud.OpenItemDetail("fertilizer");
                return;

            case "build":
                // 建造面板：4 个分类、8 栋建筑、危险操作区与配方同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                return;

            case "build-place":
                // 建造放置：点建筑进入放置，相机对准虚影，同帧可见绿/红格、占地轮廓与半收起面板。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                EnterBuildPlacementDemo();
                return;

            case "build-detail":
                // 建筑详情浮层：建造面板上方居中打开住宅详情，15 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenBuilds();
                _hud.OpenBuildDetail("house_a");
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

                    // 第一块地播种后计划图标会隐藏；再在附近空地补一个不派工的计划，
                    // 保证截图里至少有一枚常驻计划图标。只加 demo 摆位，不改 --demo 名字。
                    if (TryFindOtherEmptyPlotNear(sim, planPlot, planPosition, out int sparePlot))
                    {
                        string spareCrop = FindPlanCrop(sim, sparePlot);
                        if (spareCrop.Length > 0
                            && _simHost.TrySetPlotPlan(sparePlot, spareCrop, true))
                        {
                            _world.RefreshPlot(sparePlot);
                        }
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

            case "pause":
                // 暂停态：全屏 30% 暗层、顶部「已暂停」缎带、速度按钮置灰同帧可见。
                AdvanceToDaytime(sim);
                _simHost.SetPaused(true);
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
                // 截图同帧可见主/音效/音乐滑条、百分比、静音开关与当前 BGM 名。
                AdvanceToDaytime(sim);
                _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
                RefreshSlotPanel();
                _hud.SetAudioVolume(AudioService.MasterBus, 0.7f);
                _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
                _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
                _hud.SetMute(false);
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

            case "gather-detail":
                // 采集点详情浮层：打开采集面板与红叶林详情，8 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenGathering();
                _hud.OpenGatherDetail("maple_grove");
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

            case "vehicle-detail":
                // 车辆详情浮层：买下手推车后打开详情，只读字段与滚动区同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenVehicles();
                if (_hud.VehicleBuyEnabled("handcart"))
                {
                    _hud.PressBuyVehicle("handcart");
                }

                _hud.OpenVehicleDetail("handcart");
                return;

            case "worker-detail":
                // 工人详情浮层：雇下农夫后打开模板详情，标题/类型与 16 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenWorkers();
                if (TryFindHireableWorker(sim, out string detailWorkerId))
                {
                    _hud.PressWorkerHire(detailWorkerId);
                }

                _hud.OpenWorkerDetail("farmer");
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

            case "growth-detail":
                // 成长详情：成长面板上方居中 760×420 浮层，展示「胡萝卜育种」6 行只读字段。
                AdvanceToDaytime(sim);
                _hud.OpenGrowth();
                _hud.OpenGrowthDetailResearch("carrot_breed");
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

            case "town-detail":
                // 城镇-详情：打开农夫市集详情浮层，标题/说明与各字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenTown();
                _hud.OpenTownDetailPlace("farmers_market");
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

            case "tour-detail":
                // 观光-详情：打开星光露营详情浮层，标题与各字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenTours();
                _hud.OpenTourDetail("starlight");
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
                _hud.RefreshOpportunities();
                return;

            case "contest-detail":
                // 评鉴详情：打开鲜蛋品鉴详情浮层，标题/类型与 12 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenContests();
                _hud.OpenContestDetail("egg_show");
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
                _hud.RefreshOpportunities();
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

            case "recipe-detail":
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

            case "empty-warehouse":
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                return;

            case "empty-shop":
                AdvanceToDaytime(sim);
                _hud.OpenShop();
                return;

            case "empty-workers":
                AdvanceToDaytime(sim);
                _hud.OpenWorkers();
                return;

            case "empty-log":
                AdvanceToDaytime(sim);
                _hud.OpenLog();
                return;

            case "toast-fail":
                // 失败 toast 证据：清空金币后走真实买入命令，触发红色失败提示 + 告警图标。
                AdvanceToDaytime(sim);
                sim.Execute(new Funfun.Sim.Commands.GrantGold(-GoldOf(sim)));
                _simHost.StepTicks(0);
                _simHost.TryBuyVehicle("handcart");
                return;

            case "shop":
                // 商店面板：金币充足，价目、产量与已养数都来自内容表与 Rules。
                AdvanceToDaytime(sim);
                _hud.OpenShop();
                return;

            case "animal-detail":
                // 动物详情浮层：动物商店面板上方居中打开奶牛详情，7 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenShop();
                _hud.OpenAnimalDetail("cow");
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

            case "request-detail":
                // 委托详情浮层：委托面板上方居中打开农场早餐详情，11 行只读字段同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenRequests();
                _hud.OpenRequestDetail("carrot_order");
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
                // 第一次收获：挑一株成熟且能登记图鉴的作物（dev 图鉴只登记 Kind=="crop" 的条目，
                // 初始两块成熟地里有一块是 product 蛋，按顺序拿可能只登记到一条）。
                _shotFramesLeft = -1;
                AdvanceToDaytime(sim);
                string firstBibleCropId = string.Empty;
                bool firstHarvested = TryFindMatureBibleCropPlot(sim, string.Empty, out int firstBiblePlot, out firstBibleCropId)
                    && _simHost.TryHarvest(firstBiblePlot);

                _hud.OpenBible();

                // 第二次发现：dev 新档没有第二种成熟作物，快进又会让工人/动物顺带登记，
                // 面板会跳过 2/7。这里用契约命令登记另一条作物图鉴，同样走 BibleDiscovered。
                // 先清掉「收获」飘字，让「新图鉴：X」立即成为画面主提示。
                _hud.ClearNotices();
                if (TryRegisterAnotherCropBible(sim, firstBibleCropId, out string registeredCropId))
                {
                    if (!firstHarvested)
                    {
                        // 第一株没登记成功时再补一条，保证画面至少有 2/7。
                        TryRegisterAnotherCropBible(sim, registeredCropId, out _);
                    }

                    _simHost.StepTicks(0);
                }

                // 等飘字淡入结束（0.16 秒）再截。固定等待真实时间 + 少量帧，
                // 避免 llvmpipe 低帧率下 30 帧把 2.2 秒的飘字等没。
                await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
                _shotFramesLeft = 4;
                return;

            case "bible-detail":
                // 收一株成熟作物登记图鉴，再打开该条详情：标题/类别/作物行与累计次数同帧可见。
                AdvanceToDaytime(sim);
                int bibleDetailHandle = -1;
                if (TryFindCropPlot(sim, matureOnly: true, out int bibleDetailPlot, out _))
                {
                    string bibleDetailCropId = string.Empty;
                    if (sim.World.TryGet(new EntityId(bibleDetailPlot), out Crop bibleDetailCrop)
                        && sim.Content.Crops.Contains(bibleDetailCrop.CropHandle))
                    {
                        bibleDetailCropId = sim.Content.Crops[bibleDetailCrop.CropHandle].Id;
                    }

                    _simHost.TryHarvest(bibleDetailPlot);
                    sim.Content.Bibles.TryGet(bibleDetailCropId, out _, out bibleDetailHandle);
                }

                if (bibleDetailHandle < 0)
                {
                    bibleDetailHandle = FindDiscoveredBibleHandle(sim);
                }

                if (bibleDetailHandle < 0)
                {
                    // 极端兜底：没有成熟地块时用契约命令登记第一条作物图鉴，保证浮层有内容。
                    for (int i = 0; i < sim.Content.Bibles.Count; i++)
                    {
                        if (sim.Content.Bibles[i].Kind == "crop")
                        {
                            sim.Execute(new DiscoverBibleEntry(sim.Content.Bibles[i].Id));
                            bibleDetailHandle = i;
                            break;
                        }
                    }
                }

                _hud.OpenBible();
                if (bibleDetailHandle >= 0)
                {
                    _hud.OpenBibleDetail(bibleDetailHandle);
                }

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

            case "mods":
                // mod 面板：启动前已由 SetupModsRoot 在 user://mods_demo 写入演示包，
                // 这里只打开面板，展示已加载/跳过/失败/隔离四种状态。
                AdvanceToDaytime(sim);
                _hud.OpenMods();
                return;

            case "help":
                // 帮助浮层：四段操作说明与滚动区同帧可见。
                AdvanceToDaytime(sim);
                _hud.OpenHelp();
                return;

            case "onboarding":
                // 新手引导：第 1 步（点地块）高亮区域、一行说明与下一步/跳过同帧可见。
                // 只开表现层引导，不写 settings.json、不改模拟状态。
                AdvanceToDaytime(sim);
                _hud.OpenOnboarding();
                return;

            case "quick-water":
                // 快捷操作证据：推进 430 tick 后收/喂/浇三徽标同帧，选中一块缺水未成熟地块。
                _simHost.StepTicks(430);
                AdvanceToDaytime(sim);
                _hud.RefreshHarvestBadge();
                _hud.RefreshFeedBadge();
                _hud.RefreshWaterBadge();
                foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
                {
                    if (!sim.World.TryGet(entity, out Crop dryCrop)
                        || dryCrop.Mature
                        || dryCrop.WateredUntilTick > sim.Tick)
                    {
                        continue;
                    }

                    GridPosition grid = sim.World.Get<GridPosition>(entity);
                    _world.SelectPlot(entity.Value);
                    _cameraRig.FocusOn(
                        new Vector2(
                            (grid.X + 0.5f) * WorldRoot.CellSize,
                            (grid.Y + 0.5f) * WorldRoot.CellSize),
                        3.2f);
                    RevealSelection(instant: true);
                    break;
                }

                return;

            case "anim-crop":
                // 动画证据：推进到成熟，定格在作物阶段弹跳峰值 + 成熟淡金闪烁帧。
                _simHost.StepTicks(600);
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out _, out Vector2 animCropPosition))
                {
                    _cameraRig.FocusOn(animCropPosition, 3.6f);
                }

                _world.AdvanceAnimations(0.06f);
                _world.AnimationsFrozen = true;
                _shotFramesLeft = 3;
                return;

            case "anim-harvest":
                // 动画证据：真实收获一株成熟作物，定格在粒子飞散 + 数量飘字同帧。
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int animHarvestPlot, out Vector2 animHarvestPosition))
                {
                    _cameraRig.FocusOn(animHarvestPosition, 3.6f);
                    _simHost.TryHarvest(animHarvestPlot);
                    _world.AdvanceAnimations(0.18f);
                }

                _world.AnimationsFrozen = true;
                _shotFramesLeft = 3;
                return;

            case "anim-build":
                // 动画证据：真实放置一栋建筑，定格在落地烟尘帧（震动由 smoke 断言）。
                AdvanceToDaytime(sim);
                if (TryFindBuildCell(sim, out string animBuildId, out int animBuildX, out int animBuildY)
                    && sim.Content.Buildings.TryGet(animBuildId, out BuildingDef? animBuildDef, out _)
                    && animBuildDef is not null)
                {
                    var animBuildCenter = new Vector2(
                        (animBuildX + animBuildDef.WidthCells * 0.5f) * WorldRoot.CellSize,
                        (animBuildY + animBuildDef.HeightCells * 0.5f) * WorldRoot.CellSize);
                    _cameraRig.FocusOn(animBuildCenter, 2.6f);
                    _simHost.TryPlaceBuilding(animBuildId, animBuildX, animBuildY);
                    _world.AdvanceAnimations(0.08f);
                }

                _world.AnimationsFrozen = true;
                _shotFramesLeft = 3;
                return;

            case "anim-animal":
                // 动画证据：推进到鸡第一次产出，定格在头顶产品图标气泡帧。
                AdvanceToDaytime(sim);
                _simHost.StepTicks(430);
                AdvanceToDaytime(sim);
                if (TryFindAnimal(sim, "chicken", out _, out Vector2 animChickenPosition))
                {
                    _cameraRig.FocusOn(animChickenPosition, 3.2f);
                }

                _world.AdvanceAnimations(0.1f);
                _world.AnimationsFrozen = true;
                _shotFramesLeft = 3;
                return;

            case "stress":
                // 压测画面：推进固定 tick 让工人/动物动起来，并打开调试 HUD。
                _simHost.StepTicks(120);
                _debugHud.SetEnabled(true);
                return;

            default:
                GD.PushWarning("[Funfun] 未知 --demo 模式：" + _demoMode
                    + "（支持 select / mature / warehouse / quantity / weather / spring / autumn / rain / night / sold / seeds / crop-detail / items / item-detail / item-used / item-plot / build / build-place / build-detail / land / workers / worker-detail / plot-plan / gather / gather-detail / vehicle / vehicle-detail / license / research / growth-detail / place / invest / town-detail / tours / tour-detail / contest / contest-detail / story / order / craft / recipe-detail / building / animal / shop / animal-detail / bought / requests / request-delivered / request-detail / skills / skill-bought / skill-detail / bibles / bible-discovered / bible-detail / log / log-filter / log-unread / nightrain / pause / system / settings-audio / slots / mods / help / onboarding / empty-warehouse / empty-shop / empty-workers / empty-log / toast-fail / stress）");
                return;
        }
    }

    /// <summary>
    /// 白天四张图确保停在 09:00–18:00。dev 新档本身是 09:00，这里只兜底
    /// 其它演示模式推进过时间后的截图；只推进时钟，不改任何状态字段。
    /// </summary>
}
