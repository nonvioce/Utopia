using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 种子面板信息补齐 smoke：副行显示种子价与当季/未解锁、未解锁不可选、
    /// Tooltip 带售价与执照提示、买下执照后重建变可点。使用独立新档并在结束时重绑原实例。
    /// </summary>
    private bool RunSeedsSmoke(out string detail)
    {
        var log = new StringBuilder();
        if (_factory is null || _content is null)
        {
            detail = "seeds[smoke] cells=0 locked=0 ok=False\n";
            return false;
        }

        ISimulation live = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        bool ok = true;
        int cells = 0;
        int lockedCount = 0;
        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
            _hud.OpenSeeds();

            IContentTable<CropDef> crops = sim.Content.Crops;
            int plantable = 0;
            for (int i = 0; i < crops.Count; i++)
            {
                if (crops[i].Plantable)
                {
                    plantable++;
                }
            }

            cells = _hud.SeedCellCount;
            bool gridOk = cells == plantable && _hud.SeedGridColumns == 4;
            ok &= gridOk;
            lockedCount = 0;
            for (int i = 0; i < crops.Count; i++)
            {
                CropDef definition = crops[i];
                if (definition.Plantable && _hud.SeedCellDisabled(definition.Id))
                {
                    lockedCount++;
                }
            }

            log.Append("grid cells=").Append(cells).Append('/').Append(plantable)
                .Append(" cols=").Append(_hud.SeedGridColumns)
                .Append(" locked=").Append(lockedCount)
                .Append(" ok=").Append(gridOk).Append("; ");

            // 标题与操作栏按钮文案。
            int seasonIndex = sim.Date.SeasonIndex;
            IReadOnlyList<SeasonDef> seasons = sim.Content.Calendar.Seasons;
            string seasonName = seasonIndex >= 0 && seasonIndex < seasons.Count
                ? seasons[seasonIndex].Name
                : "季节 --";
            if (!seasonName.EndsWith("季", StringComparison.Ordinal))
            {
                seasonName += "季";
            }

            string expectedTitle = "选择种子 · " + seasonName + "（按株扣费）";
            bool titleOk = _hud.SeedTitleText == expectedTitle;
            ok &= titleOk;

            bool carrotOk = CheckSeedCell(
                sim,
                "carrot",
                requireLocked: false,
                out string carrotSub,
                out string carrotTip,
                log);
            bool tomatoOk = CheckSeedCell(
                sim,
                "tomato",
                requireLocked: false,
                out string tomatoSub,
                out string tomatoTip,
                log);
            bool pumpkinOk = CheckSeedCell(
                sim,
                "pumpkin",
                requireLocked: false,
                out string pumpkinSub,
                out string pumpkinTip,
                log);
            ok &= carrotOk && tomatoOk && pumpkinOk;

            string currentButtonOkText = string.Empty;
            if (crops.TryGet("carrot", out CropDef? carrotDef, out _) && carrotDef is not null)
            {
                string expectedButton = "种子 " + carrotDef.Name + " · "
                    + carrotDef.SeedCost.ToString() + " 金";
                bool buttonOk = _hud.CurrentSeedButtonText == expectedButton;
                ok &= buttonOk;
                currentButtonOkText = "[" + _hud.CurrentSeedButtonText + "] ok=" + buttonOk;
            }

            bool strawberryLockedOk = false;
            bool strawberryClickBlocked = false;
            bool strawberryAfterOk = false;
            string strawberrySubBefore = string.Empty;
            string strawberryTipBefore = string.Empty;
            string strawberrySubAfter = string.Empty;
            string strawberryTipAfter = string.Empty;
            string licenseHint = string.Empty;
            if (crops.TryGet("strawberry", out CropDef? strawberry, out int strawberryHandle)
                && strawberry is not null)
            {
                bool unlocked = sim.Rules.Unlocks.IsCropAllowed(strawberryHandle);
                bool inSeason = sim.Rules.Crops.IsPlantable(strawberryHandle, seasonIndex);
                string expectedSub = SeedCellText.Sub(unlocked, inSeason, strawberry.SeedCost);
                strawberrySubBefore = _hud.SeedCellSubText("strawberry");
                strawberryTipBefore = _hud.SeedCellTooltip("strawberry");
                LicenseDef? license = FindCropLicense(sim.Content.Licenses, strawberry.Id);
                string expectedHint = license is not null
                    ? license.Name + "（" + license.Cost.ToString() + " 金）"
                    : string.Empty;
                licenseHint = expectedHint;
                bool hintOk = license is not null
                    ? strawberryTipBefore.Contains(license.Name, StringComparison.Ordinal)
                        && strawberryTipBefore.Contains(license.Cost.ToString() + " 金", StringComparison.Ordinal)
                    : strawberryTipBefore.Contains("需要解锁", StringComparison.Ordinal);
                Button? lockedButton = _hud.SeedCellButton("strawberry");
                strawberryLockedOk = !unlocked
                    && _hud.SeedCellDisabled("strawberry")
                    && lockedButton is not null
                    && strawberrySubBefore == expectedSub
                    && strawberrySubBefore.Contains("未解锁", StringComparison.Ordinal)
                    && hintOk;

                string cropBefore = _hud.CurrentCropId;
                lockedButton?.EmitSignal(BaseButton.SignalName.Pressed);
                strawberryClickBlocked = _hud.CurrentCropId == cropBefore
                    && _hud.CurrentCropId != strawberry.Id;
                ok &= strawberryLockedOk && strawberryClickBlocked;

                // 买下草莓执照后重建：格子变可点、副行显示价格与当季、Tooltip 去掉解锁提示。
                CommandResult purchase = sim.Execute(new PurchaseLicense("strawberry_license"));
                sim.DrainEvents();
                _hud.RefreshSeedGrid();
                _hud.OpenSeeds();
                bool unlockedAfter = sim.Rules.Unlocks.IsCropAllowed(strawberryHandle);
                bool inSeasonAfter = sim.Rules.Crops.IsPlantable(strawberryHandle, seasonIndex);
                strawberrySubAfter = _hud.SeedCellSubText("strawberry");
                strawberryTipAfter = _hud.SeedCellTooltip("strawberry");
                string expectedAfter = SeedCellText.Sub(unlockedAfter, inSeasonAfter, strawberry.SeedCost);
                bool afterCellOk = purchase.IsSuccess
                    && unlockedAfter
                    && !_hud.SeedCellDisabled("strawberry")
                    && strawberrySubAfter == expectedAfter
                    && strawberrySubAfter.Contains("金 · 当季", StringComparison.Ordinal)
                    && !strawberryTipAfter.Contains("需要解锁", StringComparison.Ordinal);

                Button? unlockedButton = _hud.SeedCellButton("strawberry");
                unlockedButton?.EmitSignal(BaseButton.SignalName.Pressed);
                bool selectableAfter = _hud.CurrentCropId == strawberry.Id;
                strawberryAfterOk = afterCellOk && selectableAfter;
                ok &= strawberryAfterOk;

                log.Append("strawberry before[sub=").Append(strawberrySubBefore)
                    .Append(" tip=").Append(strawberryTipBefore.Replace("\n", "\\n"))
                    .Append("] locked=").Append(strawberryLockedOk)
                    .Append(" clickBlocked=").Append(strawberryClickBlocked)
                    .Append(" after[sub=").Append(strawberrySubAfter)
                    .Append(" tip=").Append(strawberryTipAfter.Replace("\n", "\\n"))
                    .Append("] afterOk=").Append(strawberryAfterOk).Append("; ");
            }
            else
            {
                ok = false;
                log.Append("strawberry missing; ");
            }

            // 纯函数三分支：非当季分支只能靠这里覆盖（dev 作物全季可种）。
            bool pureOk = SeedCellText.Sub(false, true, 999) == "未解锁"
                && SeedCellText.Sub(true, false, 22) == "22 金 · 非当季"
                && SeedCellText.Sub(true, true, 22) == "22 金 · 当季";
            string expectedTip = "草莓 · 种子 22 金 · 售价 95 金 · 生长 600 tick"
                + "\n需要解锁：草莓执照（160 金）";
            bool tooltipPureOk = SeedCellText.Tooltip("草莓", 22, 95, 600, "草莓执照（160 金）") == expectedTip;
            ok &= pureOk && tooltipPureOk;

            log.Append("carrot[sub=").Append(carrotSub)
                .Append(" tip=").Append(carrotTip.Replace("\n", "\\n")).Append("] ok=").Append(carrotOk)
                .Append("; tomato[sub=").Append(tomatoSub)
                .Append(" tip=").Append(tomatoTip.Replace("\n", "\\n")).Append("] ok=").Append(tomatoOk)
                .Append("; pumpkin[sub=").Append(pumpkinSub)
                .Append(" tip=").Append(pumpkinTip.Replace("\n", "\\n")).Append("] ok=").Append(pumpkinOk)
                .Append("; title=[").Append(_hud.SeedTitleText).Append("] titleOk=").Append(titleOk)
                .Append("; seedButton=").Append(currentButtonOkText)
                .Append("; licenseHint=[").Append(licenseHint).Append("]")
                .Append("; pure=[locked=").Append(SeedCellText.Sub(false, true, 999))
                .Append("|off=").Append(SeedCellText.Sub(true, false, 22))
                .Append("|on=").Append(SeedCellText.Sub(true, true, 22))
                .Append("] pureOk=").Append(pureOk)
                .Append(" tooltipPureOk=").Append(tooltipPureOk);
        }
        catch (Exception exception)
        {
            ok = false;
            log.Append("exception=").Append(exception.Message).Append("; ");
        }
        finally
        {
            _simHost.Bind(live);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        detail = "seeds[smoke] cells=" + cells + " locked=" + lockedCount + " ok=" + ok + "\n"
            + "seedsDetail: " + log.ToString().TrimEnd(' ') + "\n";
        return ok;
    }

    private bool CheckSeedCell(
        ISimulation sim,
        string cropId,
        bool requireLocked,
        out string subText,
        out string tooltipText,
        StringBuilder log)
    {
        subText = string.Empty;
        tooltipText = string.Empty;
        IContentTable<CropDef> crops = sim.Content.Crops;
        if (!crops.TryGet(cropId, out CropDef? definition, out int handle) || definition is null)
        {
            log.Append(cropId).Append(" missing; ");
            return false;
        }

        int seasonIndex = sim.Date.SeasonIndex;
        bool unlocked = sim.Rules.Unlocks.IsCropAllowed(handle);
        bool inSeason = sim.Rules.Crops.IsPlantable(handle, seasonIndex);
        string expectedSub = SeedCellText.Sub(unlocked, inSeason, definition.SeedCost);
        subText = _hud.SeedCellSubText(cropId);
        tooltipText = _hud.SeedCellTooltip(cropId);
        bool subOk = subText == expectedSub;
        bool tooltipOk = tooltipText.Contains(definition.Name, StringComparison.Ordinal)
            && tooltipText.Contains("种子 " + definition.SeedCost.ToString() + " 金", StringComparison.Ordinal)
            && tooltipText.Contains("售价 " + definition.SellPrice.ToString() + " 金", StringComparison.Ordinal);
        bool lockedOk = requireLocked
            ? _hud.SeedCellDisabled(cropId) && subText.Contains("未解锁", StringComparison.Ordinal)
            : unlocked && inSeason && !_hud.SeedCellDisabled(cropId)
                && subText == definition.SeedCost.ToString() + " 金 · 当季";
        return subOk && tooltipOk && lockedOk;
    }

    private static LicenseDef? FindCropLicense(IContentTable<LicenseDef> licenses, string cropId)
    {
        for (int i = 0; i < licenses.Count; i++)
        {
            LicenseDef license = licenses[i];
            if (license.Kind != LicenseKind.Crop)
            {
                continue;
            }

            foreach (string target in license.Targets)
            {
                if (string.Equals(target, cropId, StringComparison.Ordinal))
                {
                    return license;
                }
            }
        }

        return null;
    }
}
