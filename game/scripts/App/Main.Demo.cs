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
    /// <item><c>--demo=select|mature|warehouse|quantity|weather|spring|autumn|winter|rain|night|sold|seeds|crop-detail|items|item-detail|item-used|item-plot|build|build-place|build-detail|land|workers|worker-detail|plot-plan|gather|gather-detail|vehicle|vehicle-detail|license|research|growth-detail|place|invest|town-detail|tours|tour-detail|contest|contest-detail|story|order|craft|recipe-detail|building|animal|shop|animal-detail|bought|requests|request-delivered|request-detail|skills|skill-bought|skill-detail|bibles|bible-discovered|bible-detail|log|log-filter|log-unread|nightrain|pause|system|settings-audio|slots|mods|help|onboarding|empty-warehouse|empty-shop|empty-workers|empty-log|toast-fail</c>：截图前驱动对应表现层状态；<c>empty-*</c> 需配合 <c>--empty-content</c>。</item>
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

            case "select": RunDemoSelect(sim); return;
            case "mature": RunDemoMature(sim); return;
            case "warehouse": RunDemoWarehouse(sim); return;
            case "quantity": RunDemoQuantity(sim); return;
            case "weather": RunDemoWeather(sim); return;
            case "spring": RunDemoSpring(sim); return;
            case "autumn": RunDemoAutumn(sim); return;
            case "winter": RunDemoWinter(sim); return;
            case "rain": RunDemoRain(sim); return;
            case "night": RunDemoNight(sim); return;
            case "sold": RunDemoSold(sim); return;
            case "seeds": RunDemoSeeds(sim); return;
            case "crop-detail": RunDemoCropDetail(sim); return;
            case "items": RunDemoItems(sim); return;
            case "item-detail": RunDemoItemDetail(sim); return;
            case "build": RunDemoBuild(sim); return;
            case "build-place": RunDemoBuildPlace(sim); return;
            case "build-detail": RunDemoBuildDetail(sim); return;
            case "land": RunDemoLand(sim); return;
            case "workers": RunDemoWorkers(sim); return;
            case "plot-plan": RunDemoPlotPlan(sim); return;
            case "item-used": await RunDemoItemUsedAsync(sim); return;
            case "item-plot": await RunDemoItemPlotAsync(sim); return;
            case "pause": RunDemoPause(sim); return;
            case "system": RunDemoSystem(sim); return;
            case "settings-audio": RunDemoSettingsAudio(sim); return;
            case "slots": RunDemoSlots(sim); return;
            case "gather": RunDemoGather(sim); return;
            case "gather-detail": RunDemoGatherDetail(sim); return;
            case "vehicle": RunDemoVehicle(sim); return;
            case "vehicle-detail": RunDemoVehicleDetail(sim); return;
            case "worker-detail": RunDemoWorkerDetail(sim); return;
            case "license": RunDemoLicense(sim); return;
            case "research": await RunDemoResearchAsync(sim); return;
            case "growth-detail": RunDemoGrowthDetail(sim); return;
            case "place": RunDemoPlace(sim); return;
            case "invest": await RunDemoInvestAsync(sim); return;
            case "town-detail": RunDemoTownDetail(sim); return;
            case "tours": RunDemoTours(sim); return;
            case "tour-detail": RunDemoTourDetail(sim); return;
            case "contest": RunDemoContest(sim); return;
            case "contest-detail": RunDemoContestDetail(sim); return;
            case "story": RunDemoStory(sim); return;
            case "order": RunDemoOrder(sim); return;
            case "craft": RunDemoCraft(sim); return;
            case "recipe-detail": RunDemoRecipeDetail(sim); return;
            case "building": RunDemoBuilding(sim); return;
            case "empty-warehouse": RunDemoEmptyWarehouse(sim); return;
            case "empty-shop": RunDemoEmptyShop(sim); return;
            case "empty-workers": RunDemoEmptyWorkers(sim); return;
            case "empty-log": RunDemoEmptyLog(sim); return;
            case "toast-fail": RunDemoToastFail(sim); return;
            case "shop": RunDemoShop(sim); return;
            case "animal-detail": RunDemoAnimalDetail(sim); return;
            case "bought": RunDemoBought(sim); return;
            case "requests": RunDemoRequests(sim); return;
            case "request-delivered": await RunDemoRequestDeliveredAsync(sim); return;
            case "request-detail": RunDemoRequestDetail(sim); return;
            case "request-partial": await RunDemoRequestPartialAsync(sim); return;
            case "skills": RunDemoSkills(sim); return;
            case "skill-bought": RunDemoSkillBought(sim); return;
            case "skill-detail": RunDemoSkillDetail(sim); return;
            case "animal": RunDemoAnimal(sim); return;
            case "bibles": RunDemoBibles(sim); return;
            case "bible-discovered": await RunDemoBibleDiscoveredAsync(sim); return;
            case "bible-detail": RunDemoBibleDetail(sim); return;
            case "log": RunDemoLog(sim); return;
            case "log-filter": RunDemoLogFilter(sim); return;
            case "log-unread": RunDemoLogUnread(sim); return;
            case "nightrain": RunDemoNightrain(sim); return;
            case "mods": RunDemoMods(sim); return;
            case "help": RunDemoHelp(sim); return;
            case "onboarding": RunDemoOnboarding(sim); return;
            case "quick-water": RunDemoQuickWater(sim); return;
            case "anim-crop": RunDemoAnimCrop(sim); return;
            case "anim-harvest": RunDemoAnimHarvest(sim); return;
            case "anim-build": RunDemoAnimBuild(sim); return;
            case "anim-animal": RunDemoAnimAnimal(sim); return;
            case "stress": RunDemoStress(sim); return;
            default:
                GD.PushWarning("[Funfun] 未知 --demo 模式：" + _demoMode
                    + "（支持 select / mature / warehouse / quantity / weather / spring / autumn / winter / rain / night / sold / seeds / crop-detail / items / item-detail / item-used / item-plot / build / build-place / build-detail / land / workers / worker-detail / plot-plan / gather / gather-detail / vehicle / vehicle-detail / license / research / growth-detail / place / invest / town-detail / tours / tour-detail / contest / contest-detail / story / order / craft / recipe-detail / building / animal / shop / animal-detail / bought / requests / request-delivered / request-detail / skills / skill-bought / skill-detail / bibles / bible-discovered / bible-detail / log / log-filter / log-unread / nightrain / pause / system / settings-audio / slots / mods / help / onboarding / empty-warehouse / empty-shop / empty-workers / empty-log / toast-fail / stress）");
                return;
        }
    }

    /// <summary>
    /// 白天四张图确保停在 09:00–18:00。dev 新档本身是 09:00，这里只兜底
    /// 其它演示模式推进过时间后的截图；只推进时钟，不改任何状态字段。
    /// </summary>
}
