using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.UI;

public partial class Hud : Control
{

    /// <summary>
    /// 唯一「返回」层级判定：Android 返回键与桌面 Esc 共用。
    /// 返回 true 表示消费并关掉某一层（或取消选中）；false 表示当前没有层可关。
    /// </summary>
    public bool TryHandleBack()
    {
        // 续档提示是启动时最高层模态：返回与 Esc 都等同「开始新游戏」。
        if (_resumeOverlay.Visible)
        {
            EmitSignal(SignalName.ResumeNewGameRequested);
            return true;
        }

        // 新手引导（含帮助内重看）：先关引导，再关其它浮层。
        if (OnboardingOpen)
        {
            SkipOnboarding();
            return true;
        }

        // 天气/季节详情是顶栏浮层：只关它，不穿透到选中或暂停。
        if (_weatherPanel.IsOpen)
        {
            CloseWeatherDetail();
            return true;
        }

        // 剧情弹窗盖在系统面板之上：先关它。
        if (_storyPanel.IsOpen)
        {
            CloseStory();
            return true;
        }

        // mod 面板是独立模态层：只关它。
        if (ModsOpen)
        {
            CloseMods();
            return true;
        }

        // 帮助浮层是独立模态层：只关它，不穿透到选中或底栏。
        if (HelpOpen)
        {
            CloseHelp();
            return true;
        }

        // 删档确认叠在系统面板之上：先取消确认，系统面板保持打开。
        if (_deleteConfirmOverlay.Visible)
        {
            CancelDeleteConfirm();
            return true;
        }

        // 系统面板是模态层：只关面板，不穿透去取消选中或暂停。
        if (_systemOverlay.Visible)
        {
            CloseSystemPanel();
            return true;
        }

        // 技能详情浮在技能商店之上：先关详情，商店保持打开。
        if (SkillDetailOpen)
        {
            CloseSkillDetail();
            return true;
        }

        if (_skillShopPanel.Visible)
        {
            CloseSkillShop();
            return true;
        }

        // 城镇详情盖在城镇面板之上：先关浮层，城镇保持打开。
        if (TownDetailOpen)
        {
            CloseTownDetail();
            return true;
        }

        // 观光详情盖在观光面板之上：先关浮层，观光保持打开。
        if (TourDetailOpen)
        {
            CloseTourDetail();
            return true;
        }

        // 条目详情盖在图鉴面板之上：先关浮层，图鉴保持打开。
        if (BibleDetailOpen)
        {
            CloseBibleDetail();
            return true;
        }

        if (_biblePanel.Visible)
        {
            CloseBible();
            return true;
        }

        if (_logPanel.Visible)
        {
            CloseLog();
            return true;
        }

        // 委托详情盖在委托面板之上：先关浮层，委托面板保持打开。
        if (RequestDetailOpen)
        {
            CloseRequestDetail();
            return true;
        }

        if (_requestPanel.Visible)
        {
            CloseRequests();
            return true;
        }

        // 工人详情盖在工人面板之上：先关浮层，工人面板保持打开。
        if (WorkerDetailOpen)
        {
            CloseWorkerDetail();
            return true;
        }

        if (_workerPanel.Visible)
        {
            CloseWorkers();
            return true;
        }

        // 采集详情盖在采集面板之上：先关浮层，采集保持打开。
        if (GatherDetailOpen)
        {
            CloseGatherDetail();
            return true;
        }

        if (_gatherPanel.Visible)
        {
            CloseGathering();
            return true;
        }

        // 车辆详情盖在车库面板之上：先关浮层，车库保持打开。
        if (VehicleDetailOpen)
        {
            CloseVehicleDetail();
            return true;
        }

        if (_vehiclePanel.Visible)
        {
            CloseVehicles();
            return true;
        }

        // 成长详情盖在成长面板之上：先关浮层，成长面板保持打开。
        if (GrowthDetailOpen)
        {
            CloseGrowthDetail();
            return true;
        }

        if (_growthPanel.Visible)
        {
            CloseGrowth();
            return true;
        }

        if (_townPanel.Visible)
        {
            CloseTown();
            return true;
        }

        if (_tourPanel.Visible)
        {
            CloseTours();
            return true;
        }

        // 评鉴详情盖在评鉴面板之上：先关浮层，评鉴面板保持打开。
        if (ContestDetailOpen)
        {
            CloseContestDetail();
            return true;
        }

        if (_contestPanel.Visible)
        {
            CloseContests();
            return true;
        }

        // 动物详情盖在动物商店之上：先关浮层，商店保持打开。
        if (AnimalDetailOpen)
        {
            CloseAnimalDetail();
            return true;
        }

        if (_shopPanel.Visible)
        {
            CloseShop();
            return true;
        }

        // 配方详情盖在建造面板之上：先关浮层，建造 tab 保持打开。
        if (RecipeDetailOpen)
        {
            CloseRecipeDetail();
            return true;
        }

        // 建筑详情盖在建造面板之上：先关浮层，建造 tab 保持打开。
        if (BuildDetailOpen)
        {
            CloseBuildDetail();
            return true;
        }

        // 作物详情盖在种子面板之上：先关浮层，种子面板保持打开。
        if (CropDetailOpen)
        {
            CloseCropDetail();
            return true;
        }

        // 道具详情盖在道具面板之上：先关浮层，道具面板保持打开。
        if (ItemDetailOpen)
        {
            CloseItemDetail();
            return true;
        }

        // 建造放置模式：只退出放置，不穿透去取消世界选中。
        if (BuildModeActive)
        {
            CancelBuildMode();
            return true;
        }

        // 所有层都关完后还有世界选中：取消选中。
        if (HasSelection)
        {
            EmitSignal(SignalName.ActionRequested, "deselect");
            return true;
        }

        return false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        // 续档提示是启动时最高层模态：Esc 等同「开始新游戏」，其它键一律吞掉。
        if (_resumeOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                TryHandleBack();
            }

            return;
        }

        // 系统面板/删档确认是模态层：Esc 逐层关闭，其它键一律吞掉。
        if (_deleteConfirmOverlay.Visible || _systemOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                TryHandleBack();
            }

            return;
        }

        // Esc 与 Android 返回键走同一份层级判定，避免两套顺序漂移。
        if (key.Keycode == Key.Escape)
        {
            TryHandleBack();
            return;
        }

        // 第 61 批：H 收获、W 浇水、P 播种、B 建造；浮层打开时不穿透。
        if (TryHandleShortcutKey(key.Keycode))
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Space:
                OnPausePressed();
                break;

            case Key.Key1:
            case Key.Key2:
            case Key.Key3:
                SelectSpeedByKey(key.Keycode);
                break;
        }
    }
}
