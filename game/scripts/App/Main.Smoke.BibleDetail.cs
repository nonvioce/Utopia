using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 42 批 smoke：图鉴条目详情浮层。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunBibleDetailSmoke(int carrotBibleHandle, int eggBibleHandle, out string report)
    {
        // 第 42 批 smoke：图鉴条目详情浮层（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        bool bibleDetailOk = false;
        bool bibleDetailButtonCloseOk = false;
        bool bibleDetailBackdropCloseOk = false;
        bool bibleDetailEscCloseOk = false;
        bool bibleDetailDisabledOk = false;
        bool bibleDetailProductOk = false;
        int bibleDetailUndiscovered = -1;
        int bibleDetailRows = 0;
        string bibleDetailTitle = string.Empty;
        string bibleDetailKind = string.Empty;
        string bibleDetailCount = string.Empty;
        {
            ISimulation detailBibleSim = _simHost.Simulation;
            _hud.OpenBible();
            if (carrotBibleHandle >= 0
                && detailBibleSim.Content.Bibles.Contains(carrotBibleHandle)
                && detailBibleSim.Content.Crops.TryGet("carrot", out CropDef? carrotCrop, out _)
                && carrotCrop is not null
                && TryReadBible(detailBibleSim, carrotBibleHandle, out BibleEntry carrotDetailEntry))
            {
                BibleDef bibleCarrotDefinition = detailBibleSim.Content.Bibles[carrotBibleHandle];
                int ticksPerDay = Math.Max(1, detailBibleSim.Calendar.TicksPerDay);
                int ticksPerHour = Math.Max(1, detailBibleSim.Calendar.TicksPerHour);
                long growDays = carrotCrop.GrowTicks / ticksPerDay;
                long growHours = carrotCrop.GrowTicks % ticksPerDay / ticksPerHour;

                _hud.OpenBibleDetail(carrotBibleHandle);
                bibleDetailRows = _hud.BibleDetailRowCount;
                bibleDetailTitle = _hud.BibleDetailTitle;
                bibleDetailKind = _hud.BibleDetailKind;
                bibleDetailCount = _hud.BibleDetailCount;
                string bibleDetailBody = string.Empty;
                for (int i = 0; i < bibleDetailRows; i++)
                {
                    bibleDetailBody += _hud.BibleDetailRowText(i) + "\n";
                }

                bibleDetailOk = _hud.BibleDetailOpen
                    && bibleDetailTitle == bibleCarrotDefinition.Name
                    && bibleDetailKind == "作物"
                    && bibleDetailCount == "累计发现：" + carrotDetailEntry.Count + " 次"
                    && bibleDetailRows == 8
                    && _hud.BibleDetailRowText(0) == "关联：" + carrotCrop.Name
                    && bibleDetailBody.Contains("可播种：是")
                    && bibleDetailBody.Contains(
                        "生长时长：" + growDays + " 天 " + growHours + " 小时")
                    && bibleDetailBody.Contains("每次产出：" + carrotCrop.YieldUnits + " 单位")
                    && bibleDetailBody.Contains("可收获次数：" + carrotCrop.MaxHarvests)
                    && bibleDetailBody.Contains("每单位售价：" + carrotCrop.SellPrice + " 金")
                    && bibleDetailBody.Contains("种子成本：" + carrotCrop.SeedCost + " 金")
                    && bibleDetailBody.Contains(
                        "适宜水分：" + carrotCrop.WaterRangeMin + "–" + carrotCrop.WaterRangeMax);
            }

            // 三路关闭各断言一次；关闭后图鉴面板必须仍开着。
            _hud.PressBibleDetailClose();
            bibleDetailButtonCloseOk = !_hud.BibleDetailOpen && _hud.BibleOpen;
            _hud.OpenBibleDetail(carrotBibleHandle);
            _hud.PressBibleDetailBackdrop();
            bibleDetailBackdropCloseOk = !_hud.BibleDetailOpen && _hud.BibleOpen;
            // 开场剧情是更高层模态，Esc 会先关它；这里先收起，单测图鉴详情的 Esc 链路。
            _hud.CloseStory();
            _hud.OpenBibleDetail(carrotBibleHandle);
            _hud._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            bibleDetailEscCloseOk = !_hud.BibleDetailOpen
                && _hud.BibleOpen
                && !_hud.StoryPanelOpen;

            // 未发现条目：按钮禁用且 Open 无效果。
            int undiscoveredBibleHandle = -1;
            for (int handle = 0; handle < detailBibleSim.Content.Bibles.Count; handle++)
            {
                if (TryReadBible(detailBibleSim, handle, out BibleEntry entry)
                    && !entry.Discovered)
                {
                    undiscoveredBibleHandle = handle;
                    bibleDetailUndiscovered = handle;
                    break;
                }
            }

            if (undiscoveredBibleHandle >= 0)
            {
                bool detailDisabled = _hud.BibleDetailButtonDisabled(undiscoveredBibleHandle);
                _hud.OpenBibleDetail(undiscoveredBibleHandle);
                bibleDetailDisabledOk = detailDisabled && !_hud.BibleDetailOpen;
            }

            // 非作物条目：只显示类别与「暂无更多资料」，不编数值。
            if (eggBibleHandle >= 0
                && detailBibleSim.Content.Bibles.Contains(eggBibleHandle)
                && TryReadBible(detailBibleSim, eggBibleHandle, out BibleEntry eggDetailEntry)
                && eggDetailEntry.Discovered)
            {
                _hud.OpenBibleDetail(eggBibleHandle);
                bibleDetailProductOk = _hud.BibleDetailOpen
                    && _hud.BibleDetailKind == detailBibleSim.Content.Bibles[eggBibleHandle].Kind
                    && _hud.BibleDetailRowCount == 1
                    && _hud.BibleDetailRowText(0) == "暂无更多资料";
                _hud.PressBibleDetailClose();
            }

            _hud.CloseBible();
        }

        report = "bibleDetail: open=" + bibleDetailOk
            + " buttonClose=" + bibleDetailButtonCloseOk
            + " backdropClose=" + bibleDetailBackdropCloseOk
            + " escClose=" + bibleDetailEscCloseOk
            + " disabled=" + bibleDetailDisabledOk
            + " undiscovered=" + bibleDetailUndiscovered
            + " product=" + bibleDetailProductOk
            + " title=" + bibleDetailTitle + " kind=" + bibleDetailKind
            + " rows=" + bibleDetailRows + " count=" + bibleDetailCount + "\n";
        return bibleDetailOk
            && bibleDetailButtonCloseOk
            && bibleDetailBackdropCloseOk
            && bibleDetailEscCloseOk
            && bibleDetailDisabledOk
            && bibleDetailProductOk;
    }
}
