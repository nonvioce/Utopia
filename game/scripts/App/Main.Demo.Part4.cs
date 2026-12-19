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

    /// <summary>截图演示模式：request-detail。</summary>
    private void RunDemoRequestDetail(ISimulation sim)
    {
        // 委托详情浮层：委托面板上方居中打开农场早餐详情，11 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenRequests();
        _hud.OpenRequestDetail("carrot_order");
        return;
    }

    /// <summary>截图演示模式：request-partial。</summary>
    private async Task RunDemoRequestPartialAsync(ISimulation sim)
    {
        // 接单后只交 3 根胡萝卜：截图同时能看到 3/6、交 1 按钮、进度与交付飘字。
        AdvanceToDaytime(sim);
        _hud.OpenRequests();
        _simHost.TryAcceptRequest("carrot_order");
        _shotFramesLeft = -1;
        await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
        _simHost.TryDeliverRequest("carrot_order", "carrot", 3);
        _shotFramesLeft = 30;
        return;
    }

    /// <summary>截图演示模式：skills。</summary>
    private void RunDemoSkills(ISimulation sim)
    {
        // 技能商店：三个槽位有货，技能名/稀有度/说明/售价与刷新费都来自内容与 Rules。
        AdvanceToDaytime(sim);
        _hud.OpenSkillShop();
        return;
    }

    /// <summary>截图演示模式：skill-bought。</summary>
    private void RunDemoSkillBought(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：skill-detail。</summary>
    private void RunDemoSkillDetail(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：animal。</summary>
    private void RunDemoAnimal(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：bibles。</summary>
    private void RunDemoBibles(ISimulation sim)
    {
        // 收获一株成熟作物（真实 HarvestPlot）后打开图鉴：至少 1 条已发现，其余「？？？」。
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: true, out int biblePlot, out _))
        {
            _simHost.TryHarvest(biblePlot);
        }

        _hud.OpenBible();
        return;
    }

    /// <summary>截图演示模式：bible-discovered。</summary>
    private async Task RunDemoBibleDiscoveredAsync(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：bible-detail。</summary>
    private void RunDemoBibleDetail(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：log。</summary>
    private void RunDemoLog(ISimulation sim)
    {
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
    }

    /// <summary>截图演示模式：log-filter。</summary>
    private void RunDemoLogFilter(ISimulation sim)
    {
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
    }
}
