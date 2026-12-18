using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;

namespace Funfun.Game.App;

/// <summary>
/// 第 59 批 smoke：失败码中文文案全覆盖。
/// 枚举全量遍历 + 带缺口数量的文案 + 真实命令链路（车辆 / 剧情 / 评鉴）的 toast 断言。
/// 只走 Validate 失败路径与 HUD 提示，不改动模拟世界状态；结束时清掉 notice。
/// </summary>
public partial class Main
{
    private bool RunErrorTextSmoke(out string detail)
    {
        var sb = new StringBuilder();
        ISimulation sim = _simHost.Simulation;

        int enumCount = 0;
        int translated = 0;
        int missing = 0;
        int guidanceCount = 0;
        var missingNames = new List<string>();
        bool enumOk = true;
        bool guidanceOk = true;
        foreach (CommandError code in Enum.GetValues<CommandError>())
        {
            enumCount++;
            string text = CommandErrorText.Describe(CommandResult.Fail(code));
            if (code == CommandError.None)
            {
                if (text.Length != 0)
                {
                    enumOk = false;
                }

                continue;
            }

            string guidance = CommandErrorText.Guidance(CommandResult.Fail(code, 7));
            bool guidanceOneOk = !string.IsNullOrEmpty(guidance)
                && !guidance.Contains("错误码", StringComparison.Ordinal)
                && !guidance.Contains(code.ToString(), StringComparison.Ordinal);
            if (guidanceOneOk)
            {
                guidanceCount++;
            }
            else
            {
                guidanceOk = false;
            }

            bool oneOk = !string.IsNullOrEmpty(text)
                && !text.Contains("错误码", StringComparison.Ordinal)
                && !text.Contains(code.ToString(), StringComparison.Ordinal);
            if (oneOk)
            {
                translated++;
            }
            else
            {
                missing++;
                missingNames.Add(code.ToString());
                enumOk = false;
            }
        }

        CommandError[] requiredCodes =
        {
            CommandError.InsufficientGold,
            CommandError.NotEnoughStock,
            CommandError.MissingIngredient,
            CommandError.MissingFeed,
            CommandError.ItemCapReached,
            CommandError.NotEnoughProduce,
        };
        bool requiredOk = true;
        var requiredParts = new List<string>();
        foreach (CommandError code in requiredCodes)
        {
            string zeroText = CommandErrorText.Describe(CommandResult.Fail(code, 0));
            string sevenText = CommandErrorText.Describe(CommandResult.Fail(code, 7));
            bool oneOk = !string.IsNullOrEmpty(zeroText)
                && !string.IsNullOrEmpty(sevenText)
                && sevenText.Contains("7", StringComparison.Ordinal)
                && zeroText != sevenText
                && !zeroText.Contains("错误码", StringComparison.Ordinal)
                && !sevenText.Contains("错误码", StringComparison.Ordinal);
            requiredOk &= oneOk;
            requiredParts.Add(code + ":[" + zeroText + "|" + sevenText + "]=" + oneOk);
        }

        // 真实链路：SimHost.Run 的 Validate 失败 → CommandRejected → Main.OnCommandRejected → HUD toast。
        bool chainOk = true;
        string ownedVehicleId = string.Empty;
        foreach (EntityId entity in sim.World.EntitiesWith<Vehicle>())
        {
            int handle = sim.World.Get<Vehicle>(entity).VehicleHandle;
            if (sim.Content.Vehicles.Contains(handle))
            {
                ownedVehicleId = sim.Content.Vehicles[handle].Id;
                break;
            }
        }

        bool alreadyOwnedOk = false;
        bool notAVehicleOk = false;
        bool notEnoughProduceOk = false;
        bool invalidChoiceOk = false;
        bool storyResolvedOk = false;
        string alreadyOwnedNotice = string.Empty;
        string notAVehicleNotice = string.Empty;
        string notEnoughProduceNotice = string.Empty;
        string invalidChoiceNotice = string.Empty;
        string storyResolvedNotice = string.Empty;
        string invalidChoiceStoryId = string.Empty;
        foreach (EntityId entity in sim.World.EntitiesWith<StoryState>())
        {
            StoryState state = sim.World.Get<StoryState>(entity);
            if (!state.Resolved && sim.Content.Stories.Contains(state.StoryHandle))
            {
                invalidChoiceStoryId = sim.Content.Stories[state.StoryHandle].Id;
                break;
            }
        }

        int soilValue = sim.World.TryFirst<Soil>(out EntityId soil) ? soil.Value : 0;
        CommandResult berryCheck = sim.Validate(new SubmitContest("berry_show"));
        string expectedProduce = berryCheck.Error == CommandError.NotEnoughProduce
            ? (berryCheck.Required > 0
                ? "产物不够，还差 " + berryCheck.Required
                : "产物不够")
            : string.Empty;

        try
        {
            _hud.ClearNotices();
            if (ownedVehicleId.Length > 0)
            {
                bool bought = _simHost.TryBuyVehicle(ownedVehicleId);
                alreadyOwnedNotice = _hud.CurrentNotice;
                alreadyOwnedOk = !bought
                    && _hud.CurrentNoticeKind == ToastKind.Failure
                    && alreadyOwnedNotice == "已经拥有这辆车了";
            }

            _hud.ClearNotices();
            bool upgraded = _simHost.TryUpgradeVehicle(soilValue);
            notAVehicleNotice = _hud.CurrentNotice;
            notAVehicleOk = !upgraded
                && _hud.CurrentNoticeKind == ToastKind.Failure
                && notAVehicleNotice == "目标不是车辆";

            _hud.ClearNotices();
            bool submitted = _simHost.TrySubmitContest("berry_show");
            notEnoughProduceNotice = _hud.CurrentNotice;
            notEnoughProduceOk = expectedProduce.Length > 0
                && !submitted
                && _hud.CurrentNoticeKind == ToastKind.Failure
                && notEnoughProduceNotice == expectedProduce;

            _hud.ClearNotices();
            bool choseInvalid = invalidChoiceStoryId.Length > 0
                && _simHost.TryChooseStory(invalidChoiceStoryId, -1);
            invalidChoiceNotice = _hud.CurrentNotice;
            invalidChoiceOk = invalidChoiceStoryId.Length > 0
                && !choseInvalid
                && _hud.CurrentNoticeKind == ToastKind.Failure
                && invalidChoiceNotice == "这个选项不能选";

            _hud.ClearNotices();
            bool choseResolved = _simHost.TryChooseStory("festival_invite", 0);
            storyResolvedNotice = _hud.CurrentNotice;
            storyResolvedOk = !choseResolved
                && _hud.CurrentNoticeKind == ToastKind.Failure
                && storyResolvedNotice == "这段剧情已经结束";

            chainOk = alreadyOwnedOk
                && notAVehicleOk
                && notEnoughProduceOk
                && invalidChoiceOk
                && storyResolvedOk;
        }
        finally
        {
            _hud.ClearNotices();
        }

        bool allOk = enumOk && guidanceOk && requiredOk && chainOk;
        sb.Append("error_text[smoke] enum=").Append(enumCount)
            .Append(" translated=").Append(translated)
            .Append(" missing=").Append(missing)
            .Append(" guidance=").Append(guidanceCount)
            .Append(" guidanceOk=").Append(guidanceOk)
            .Append(" ok=").Append(allOk);
        if (missingNames.Count > 0)
        {
            sb.Append(" missingNames=").Append(string.Join(",", missingNames));
        }

        sb.Append('\n');
        sb.Append("error_textRequired: ").Append(string.Join(" ", requiredParts))
            .Append(" allOk=").Append(requiredOk);
        sb.Append('\n');
        sb.Append("error_textChain: alreadyOwned=").Append(alreadyOwnedOk)
            .Append('[').Append(alreadyOwnedNotice).Append(']')
            .Append(" notAVehicle=").Append(notAVehicleOk)
            .Append('[').Append(notAVehicleNotice).Append(']')
            .Append(" notEnoughProduce=").Append(notEnoughProduceOk)
            .Append('[').Append(notEnoughProduceNotice).Append(']')
            .Append(" invalidChoice=").Append(invalidChoiceOk)
            .Append('[').Append(invalidChoiceNotice).Append(']')
            .Append(" storyResolved=").Append(storyResolvedOk)
            .Append('[').Append(storyResolvedNotice).Append(']')
            .Append(" allOk=").Append(chainOk);
        sb.Append('\n');
        detail = sb.ToString();
        return allOk;
    }
}
