using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 52 条命令的最后一段回归：在独立新档上直接走契约 Execute/Validate。
    /// 主 smoke 已覆盖绝大多数玩法命令；这里补齐只被 UI/表现层间接用到，
    /// 或只在系统/调试入口出现、没有独立断言路径的命令。
    /// </summary>
    private bool RunCommandCoverageSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "factoryUnavailable=True";
            return false;
        }

        ISimulation coverage = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        // 覆盖链路会买建筑/车/执照；先补金币，避免断言依赖 dev 初始 500 金。
        coverage.Execute(new GrantGold(5000));

        EntityId cropPlot = EntityId.None;
        foreach (EntityId entity in coverage.World.EntitiesWith<Soil>())
        {
            if (coverage.World.Has<Crop>(entity))
            {
                cropPlot = entity;
                break;
            }
        }

        CommandResult water = cropPlot != EntityId.None
            ? coverage.Execute(new WaterPlot(cropPlot))
            : CommandResult.Fail(CommandError.NotAPlot);
        bool waterOk = water.IsSuccess;

        int buildingsBefore = coverage.World.Count<Building>();
        CommandResult placeFree = coverage.Execute(new PlaceBuildingAtNextFree("barn"));
        bool placeFreeOk = placeFree.IsSuccess
            && coverage.World.Count<Building>() == buildingsBefore + 1;

        CommandResult roadAny = coverage.Execute(new PlaceRoadAny());
        CommandResult roadRemoveAny = coverage.Execute(new RemoveRoadAny());
        bool roadAnyOk = roadAny.IsSuccess && roadRemoveAny.IsSuccess;

        CommandResult feed = coverage.Execute(new FeedAnimals("chicken"));
        bool feedOk = feed.IsSuccess && feed.Amount > 0;

        CommandResult buyVehicle = coverage.Execute(new BuyVehicle("handcart"));
        CommandResult upgrade = buyVehicle.IsSuccess
            ? coverage.Execute(new UpgradeVehicle(buyVehicle.Entity))
            : CommandResult.Fail(buyVehicle.Error);
        bool upgradeOk = buyVehicle.IsSuccess
            && upgrade.IsSuccess
            && coverage.World.TryGet(buyVehicle.Entity, out Vehicle vehicle)
            && vehicle.Level == 2;

        CommandResult license = coverage.Execute(new PurchaseLicense("strawberry_license"));
        bool licenseOk = license.IsSuccess
            && coverage.Rules.Unlocks.IsLicenseUnlocked(
                coverage.Content.Licenses.TryGetHandle("strawberry_license", out int licenseHandle)
                    ? licenseHandle
                    : -1);

        CommandResult grantSkill = coverage.Execute(new GrantSkill("crop_tender"));
        CommandResult grantAgain = coverage.Validate(new GrantSkill("crop_tender"));
        bool skillOk = grantSkill.IsSuccess
            && grantAgain.Error == CommandError.SkillAlreadyGranted;

        CommandResult discoverTours = coverage.Execute(new DiscoverTours());
        bool toursOk = discoverTours.IsSuccess
            && coverage.Rules.Tours.FoundCount() > 0;

        CommandResult speed = coverage.Execute(new SetSpeed(2));
        CommandResult badSpeed = coverage.Validate(new SetSpeed(7));
        bool speedOk = speed.IsSuccess
            && coverage.Speed == 2
            && badSpeed.Error == CommandError.InvalidSpeed;

        // dev 的 DelayedEvents 为空：这条系统命令的回归口径是内容路由失败码。
        CommandResult delayed = coverage.Validate(new ScheduleDelayedEvent("no_such_delayed_event"));
        bool delayedOk = delayed.Error == CommandError.UnknownContent;

        int logsBefore = SortedLogs(coverage).Count;
        CommandResult appendLog = coverage.Execute(new AppendEventLog("log_planted", 7));
        IReadOnlyList<EventLogEntry> logsAfter = SortedLogs(coverage);
        bool appendLogOk = appendLog.IsSuccess
            && logsAfter.Count == logsBefore + 1
            && logsAfter[logsAfter.Count - 1].Value == 7;

        bool ok = waterOk
            && placeFreeOk
            && roadAnyOk
            && feedOk
            && upgradeOk
            && licenseOk
            && skillOk
            && toursOk
            && speedOk
            && delayedOk
            && appendLogOk;
        detail = "water=" + waterOk
            + " freeBuild=" + placeFreeOk
            + " roadAny=" + roadAnyOk
            + " feed=" + feedOk
            + " upgrade=" + upgradeOk
            + " license=" + licenseOk
            + " grantSkill=" + skillOk
            + " discoverTours=" + toursOk
            + " speed=" + speedOk
            + " delayed=" + delayedOk
            + " appendLog=" + appendLogOk
            + " allOk=" + ok;
        return ok;
    }
}
