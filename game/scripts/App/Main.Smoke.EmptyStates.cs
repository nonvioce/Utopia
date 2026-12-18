using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 64 批 smoke：阻塞引导（金币不足 / 满仓 / 无作物）与时间无关的引导文案。
    /// 走真实面板 Validate 链路；测试结束恢复金币，不改变按钮可用性口径。
    /// </summary>
    private bool RunGuidanceSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.ClearNotices();
        bool continuation = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = true;

        // 1) 文案层：四条主阻塞都要有明确中文引导，不暴露枚举名。
        bool textOk = true;
        string textParts = string.Empty;
        CommandError[] codes =
        {
            CommandError.InsufficientGold,
            CommandError.ItemCapReached,
            CommandError.HousingFull,
            CommandError.NoFreeCell,
            CommandError.NoCrop,
            CommandError.NoCropInField,
        };
        foreach (CommandError code in codes)
        {
            CommandResult sample = code == CommandError.InsufficientGold
                ? CommandResult.Fail(code, 12)
                : CommandResult.Fail(code, 5);
            string text = CommandErrorText.Guidance(sample);
            bool oneOk = !string.IsNullOrEmpty(text)
                && !text.Contains("错误码", StringComparison.Ordinal)
                && !text.Contains(code.ToString(), StringComparison.Ordinal);
            textOk &= oneOk;
            textParts += (textParts.Length > 0 ? " | " : string.Empty) + text;
        }

        // 2) 金币不足：归一金币后商店/建造/道具面板显示引导，按钮保持禁用（Validate 口径）。
        long goldBefore = GoldOf(sim);
        if (goldBefore != 0)
        {
            sim.Execute(new GrantGold(-goldBefore));
        }

        _simHost.StepTicks(0);
        _hud.OpenShop();
        bool shopGold = _hud.ShopGuidanceVisible
            && _hud.ShopGuidanceText.Contains("金币不足", StringComparison.Ordinal);
        _hud.CloseShop();
        _hud.OpenBuilds();
        bool buildGold = _hud.BuildGuidanceVisible
            && _hud.BuildGuidanceText.Contains("金币不足", StringComparison.Ordinal);
        _hud.OpenActions();
        _hud.OpenItems();
        bool itemGold = _hud.ItemGuidanceVisible
            && _hud.ItemGuidanceText.Contains("金币不足", StringComparison.Ordinal);
        bool itemButtonsDisabled = itemGold && _hud.ItemRowCount > 0
            && !_hud.ItemUseAtEnabled("watering_can");
        _hud.OpenActions();

        long goldNow = GoldOf(sim);
        if (goldNow != goldBefore)
        {
            sim.Execute(new GrantGold(goldBefore - goldNow));
        }

        _simHost.StepTicks(0);
        bool goldRestored = GoldOf(sim) == goldBefore;

        // 3) 满仓：道具持有上限（price_tag 上限 5）显示「已满仓」引导。
        bool capOk = false;
        string capText = string.Empty;
        bool emptyPlotOk = false;
        string emptyPlotText = string.Empty;
        if (sim.Content.Items.TryGet("price_tag", out ItemDef? priceTag, out int priceTagHandle)
            && priceTag is not null)
        {
            int held = sim.Rules.Inventory.CountItems(priceTagHandle);
            if (priceTag.HaveMax > held)
            {
                sim.Execute(new GrantItem(priceTag.Id, priceTag.HaveMax - held));
            }

            _hud.OpenItems();
            _hud.RefreshItems();
            capOk = _hud.ItemGuidanceVisible
                && _hud.ItemGuidanceText.Contains("已满仓", StringComparison.Ordinal);
            capText = _hud.ItemGuidanceText;
            _hud.OpenActions();
        }

        // 4) 无作物：选中空地后「用在此地块」禁用并提示先播种。
        int emptyPlot = FindEmptyPlotValue(sim);
        if (emptyPlot != 0)
        {
            // 先把满仓清零（用掉一件加价牌）避免「满仓」与「无作物」同为最高优先级时遮蔽。
            if (sim.Content.Items.TryGet("price_tag", out ItemDef? tag, out int tagHandle)
                && tag is not null
                && sim.Rules.Inventory.CountItems(tagHandle) > 0)
            {
                sim.Execute(new UseItem(tag.Id));
            }

            // 保证有库存的道具参与校验，避免只剩「道具用完了」遮挡无作物引导。
            if (sim.Content.Items.TryGetHandle("watering_can", out int wateringHandle)
                && sim.Rules.Inventory.CountItems(wateringHandle) == 0)
            {
                sim.Execute(new GrantItem("watering_can", 1));
            }

            _hud.OpenItems();
            _hud.SetItemTarget(emptyPlot);
            _hud.RefreshItems();
            emptyPlotOk = _hud.ItemGuidanceVisible
                && _hud.ItemGuidanceText.Contains("无作物", StringComparison.Ordinal);
            emptyPlotText = _hud.ItemGuidanceText;
            _hud.SetItemTarget(0);
            _hud.OpenActions();
        }

        bool ok = textOk && shopGold && buildGold && itemGold && itemButtonsDisabled
            && goldRestored && capOk && emptyPlotOk;
        report = "guidance: textOk=" + textOk
            + " shopGold=" + shopGold + " buildGold=" + buildGold
            + " itemGold=" + itemGold + " buttonsDisabled=" + itemButtonsDisabled
            + " goldRestored=" + goldRestored
            + " cap=" + capOk + "[" + capText + "]"
            + " noCrop=" + emptyPlotOk + "[" + emptyPlotText + "]\n"
            + "guidanceText: " + textParts + "\n";
        UiMotion.ReducedMotion = continuation;
        return ok;
    }
}
