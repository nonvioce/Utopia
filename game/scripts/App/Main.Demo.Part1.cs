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


    /// <summary>截图演示模式：select。</summary>
    private void RunDemoSelect(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: false, out int cropPlot, out _))
        {
            _world.SelectPlot(cropPlot);
        }

        return;
    }

    /// <summary>截图演示模式：mature。</summary>
    private void RunDemoMature(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：warehouse。</summary>
    private void RunDemoWarehouse(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenWarehouse();
        return;
    }

    /// <summary>截图演示模式：quantity。</summary>
    private void RunDemoQuantity(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：weather。</summary>
    private void RunDemoWeather(ISimulation sim)
    {
        // 天气/季节详情：本周、下周预告与当季可种作物同帧可见；
        // 只读内容/规则，不改天气状态。
        AdvanceToDaytime(sim);
        _hud.OpenWeatherDetail();
        return;
    }

    /// <summary>截图演示模式：spring。</summary>
    private void RunDemoSpring(ISimulation sim)
    {
        // 春：09:00 起推进 30 tick 到 11:00，聚焦水池展示春绿、水岸静态高光/波纹
        // 与少量花瓣/柳絮粒子（时间定格）。
        _simHost.StepTicks(30);
        SettleEnvironmentForShot();
        FocusWaterPondForDemo(sim);
        return;
    }

    /// <summary>截图演示模式：autumn。</summary>
    private void RunDemoAutumn(ISimulation sim)
    {
        // 秋：只推进 tick 到秋季 09:00，默认全景展示秋黄、丰收季干草垛/木桶
        // 与秋叶粒子（时间定格）。
        StepToSeason(sim, 2, 9);
        SettleEnvironmentForShot();
        return;
    }

    /// <summary>截图演示模式：winter。</summary>
    private void RunDemoWinter(ISimulation sim)
    {
        // 冬：只推进 tick 到冬季 09:00，默认全景展示冬淡色调与飘雪粒子（时间定格）。
        StepToSeason(sim, 3, 9);
        SettleEnvironmentForShot();
        return;
    }

    /// <summary>截图演示模式：rain。</summary>
    private void RunDemoRain(ISimulation sim)
    {
        // 雨：推进到 19:00 雨天（未入夜），湿润度已满，聚焦水池。
        StepToHour(sim, 19);
        SettleEnvironmentForShot();
        FocusWaterPondForDemo(sim);
        return;
    }

    /// <summary>截图演示模式：night。</summary>
    private void RunDemoNight(ISimulation sim)
    {
        // 夜：推进到次日 04:00（NightEndHour 前、HourlyWeather 晴天），
        // 默认全景展示夜晚偏蓝 CanvasModulate 且无雨天湿残留。
        StepToHour(sim, 4);
        SettleEnvironmentForShot();
        return;
    }

    /// <summary>截图演示模式：sold。</summary>
    private void RunDemoSold(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：seeds。</summary>
    private void RunDemoSeeds(ISimulation sim)
    {
        AdvanceToDaytime(sim);
        _hud.OpenSeeds();
        return;
    }

    /// <summary>截图演示模式：crop-detail。</summary>
    private void RunDemoCropDetail(ISimulation sim)
    {
        // 作物详情浮层：种子面板上方居中 760×420 浮层，胡萝卜 12 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenSeeds();
        _hud.OpenCropDetail("carrot");
        return;
    }

    /// <summary>截图演示模式：items。</summary>
    private void RunDemoItems(ISimulation sim)
    {
        // 道具面板：6 条内容、持有数与单价都来自内容表与 Rules。
        AdvanceToDaytime(sim);
        _hud.OpenItems();
        return;
    }

    /// <summary>截图演示模式：item-detail。</summary>
    private void RunDemoItemDetail(ISimulation sim)
    {
        // 道具详情：道具面板上方居中 760×420 浮层，展示「肥料」6 行只读字段。
        AdvanceToDaytime(sim);
        _hud.OpenItems();
        _hud.OpenItemDetail("fertilizer");
        return;
    }

    /// <summary>截图演示模式：build。</summary>
    private void RunDemoBuild(ISimulation sim)
    {
        // 建造面板：4 个分类、8 栋建筑、危险操作区与配方同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenBuilds();
        return;
    }

    /// <summary>截图演示模式：build-place。</summary>
    private void RunDemoBuildPlace(ISimulation sim)
    {
        // 建造放置：点建筑进入放置，相机对准虚影，同帧可见绿/红格、占地轮廓与半收起面板。
        AdvanceToDaytime(sim);
        _hud.OpenBuilds();
        EnterBuildPlacementDemo();
        return;
    }

    /// <summary>截图演示模式：build-detail。</summary>
    private void RunDemoBuildDetail(ISimulation sim)
    {
        // 建筑详情浮层：建造面板上方居中打开住宅详情，15 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenBuilds();
        _hud.OpenBuildDetail("house_a");
        return;
    }

    /// <summary>截图演示模式：land。</summary>
    private void RunDemoLand(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：workers。</summary>
    private void RunDemoWorkers(ISimulation sim)
    {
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
    }
}
