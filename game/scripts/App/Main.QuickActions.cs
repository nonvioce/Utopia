using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 第 61 批：地块连续操作与顶栏快捷命令。
/// 只负责编排队列、逐条调用 SimHost（Validate + Execute）与刷新 HUD；
/// 不做任何规则计算，不直接写模拟状态。
/// </summary>
public partial class Main
{
    /// <summary>连点续接窗口：单击成功后在该窗口内再按同一按钮，继续消费同状态队列。</summary>
    public const float RapidTapWindowSeconds = 0.6f;

    /// <summary>长按满格触发的轻震动时长（毫秒）。</summary>
    public const int HoldHapticMs = 35;

    /// <summary>批量采集防死循环上限：单点 16 次、整批 64 次，超限即停。</summary>
    public const int GatherAllNodeCap = 16;

    public const int GatherAllTotalCap = 64;

    private string _continuationAction = string.Empty;
    private readonly List<int> _continuationQueue = new();
    private int _continuationOriginPlot;
    private float _continuationRemainingSeconds;
    private int _hapticRequestCount;

    /// <summary>长按触发触觉请求累计次数（smoke 探针；桌面/headless 只计数不调用引擎）。</summary>
    public int HapticRequestCount => _hapticRequestCount;

    private void UpdatePlotActionContinuation(double delta)
    {
        if (_continuationAction.Length == 0)
        {
            return;
        }

        _continuationRemainingSeconds -= (float)delta;
        if (_continuationRemainingSeconds <= 0f)
        {
            ClearPlotActionContinuation();
        }
    }

    /// <summary>取消已武装的连续队列；由超时、失败、切换选中、离开操作 tab 或读档触发。</summary>
    private void ClearPlotActionContinuation()
    {
        bool wasActive = _continuationAction.Length > 0 || _continuationQueue.Count > 0;
        _continuationAction = string.Empty;
        _continuationQueue.Clear();
        _continuationOriginPlot = 0;
        _continuationRemainingSeconds = 0f;
        if (wasActive)
        {
            _hud.ClearPlotActionContinuation();
        }
    }

    private void ArmPlotActionContinuation(string action, List<int> queue, int originPlot)
    {
        _continuationAction = action;
        _continuationQueue.Clear();
        _continuationQueue.AddRange(queue);
        _continuationOriginPlot = originPlot;
        _continuationRemainingSeconds = RapidTapWindowSeconds;
        _hud.SetPlotActionContinuation(action, queue.Count);
    }

    /// <summary>
    /// 底栏「播种/浇水/收获」入口：已武装连续队列时消费下一个同状态地块；
    /// 否则对选中地块执行单块命令，并在成功后把同状态其余地块武装成连点队列。
    /// </summary>
    private void OnPlotActionRequested(string action)
    {
        if (_simHost is null || !_simHost.IsBound)
        {
            return;
        }

        if (_continuationAction == action && _continuationQueue.Count > 0)
        {
            ContinuePlotAction(action);
            return;
        }

        ClearPlotActionContinuation();
        int plot = _world.SelectedPlot;
        if (plot == 0)
        {
            return;
        }

        // 同状态集合必须在执行前取：执行后选中地块的状态会变化。
        List<int> cohort = _world.SameStatePlotIds(action, plot);
        var rest = new List<int>();
        for (int i = 0; i < cohort.Count; i++)
        {
            if (cohort[i] != plot)
            {
                rest.Add(cohort[i]);
            }
        }

        bool executed = ExecutePlotAction(action, plot);
        if (executed && rest.Count > 0)
        {
            ArmPlotActionContinuation(action, rest, plot);
        }

        RefreshPlotActionHud(plot);
    }

    private void ContinuePlotAction(string action)
    {
        if (_continuationQueue.Count == 0)
        {
            ClearPlotActionContinuation();
            return;
        }

        int target = _continuationQueue[0];
        _continuationQueue.RemoveAt(0);
        int origin = _continuationOriginPlot;
        bool ok = ExecutePlotAction(action, target);
        if (!ok)
        {
            // 失败即停：清空剩余队列，不再碰后面的同状态地块。
            ClearPlotActionContinuation();
            RefreshPlotActionHud(_world.SelectedPlot);
            return;
        }

        if (_continuationQueue.Count == 0)
        {
            ClearPlotActionContinuation();
        }
        else
        {
            _continuationRemainingSeconds = RapidTapWindowSeconds;
            _hud.SetPlotActionContinuation(action, _continuationQueue.Count);
        }

        RefreshPlotActionHud(_world.SelectedPlot != 0 ? _world.SelectedPlot : origin);
    }

    /// <summary>
    /// 长按满格触发的轻震动：复用系统面板既有「屏幕震动」开关（不新增 settings 字段，settings 仍 v6）；
    /// 桌面/headless 只计数不调用引擎；不受「减少动效」门控（与进度条一致）；
    /// Android 真机需 export preset 的 VIBRATE 权限（不改 export_presets.cfg，真机实测列未做）。
    /// </summary>
    private void RequestHoldHaptic()
    {
        if (!_audioService.ScreenShakeEnabled)
        {
            return;
        }

        _hapticRequestCount++;
        if (OS.HasFeature("mobile"))
        {
            Godot.Input.VibrateHandheld(HoldHapticMs, -1f);
        }
    }

    /// <summary>
    /// 长按底栏操作键：对同状态地块串行执行，每次仍逐条走 Try*（Validate + Execute），
    /// 任一失败立即停止；若已武装连点队列则直接消费剩余队列，不重复处理已执行地块。
    /// </summary>
    private void OnPlotActionChainRequested(string action)
    {
        if (_simHost is null || !_simHost.IsBound)
        {
            return;
        }

        _audioService.PlayHoldDone();
        RequestHoldHaptic();

        var targets = new List<int>();
        if (_continuationAction == action && _continuationQueue.Count > 0)
        {
            targets.AddRange(_continuationQueue);
        }
        else
        {
            int origin = _world.SelectedPlot;
            if (origin != 0)
            {
                targets.AddRange(_world.SameStatePlotIds(action, origin));
                if (targets.Count == 0)
                {
                    // 选中地块不符合连续状态（例如给已浇水的作物长按浇水）：退化为单块。
                    targets.Add(origin);
                }
                else
                {
                    targets.Remove(origin);
                    targets.Insert(0, origin);
                }
            }
        }

        ClearPlotActionContinuation();
        if (targets.Count == 0)
        {
            return;
        }

        int success = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            if (!ExecutePlotAction(action, targets[i]))
            {
                // 失败即停：SimHost 已通过 CommandRejected 给出具体失败提示。
                break;
            }

            success++;
        }

        RefreshPlotActionHud(_world.SelectedPlot);
        if (success > 1)
        {
            _hud.ShowNotice(ActionVerb(action) + " " + success + " 块", ToastKind.Success);
        }
    }

    private bool ExecutePlotAction(string action, int plot)
    {
        if (plot == 0)
        {
            return false;
        }

        return action switch
        {
            "plant" => _simHost.TryPlant(plot, _hud.CurrentCropId),
            "water" => _simHost.TryWater(plot),
            "harvest" => _simHost.TryHarvest(plot),
            _ => false,
        };
    }

    private void RefreshPlotActionHud(int plot)
    {
        if (plot != 0)
        {
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }

        _hud.RefreshHarvestBadge();
        _hud.RefreshWaterBadge();
    }

    /// <summary>
    /// 顶栏一键浇水：取缺水未成熟地块，逐条走 SimHost.TryWater（Validate + Execute），
    /// 任一失败立即停止；结束时刷新水徽标与选中面板，只补一条汇总飘字。
    /// </summary>
    private void OnWaterAllRequested()
    {
        if (_simHost is null || !_simHost.IsBound)
        {
            return;
        }

        List<int> plots = _world.WaterNeededPlotIds();
        if (plots.Count == 0)
        {
            _hud.RefreshWaterBadge();
            return;
        }

        int watered = 0;
        for (int i = 0; i < plots.Count; i++)
        {
            if (!_simHost.TryWater(plots[i]))
            {
                break;
            }

            watered++;
        }

        if (watered > 0)
        {
            _hud.ShowNotice("浇水 " + watered + " 块地", ToastKind.Success);
        }

        _hud.RefreshWaterBadge();
        _hud.RefreshHarvestBadge();
        if (_world.SelectedPlot != 0)
        {
            _hud.ShowPlot(_world.GetPlotInfo(_world.SelectedPlot));
        }
    }

    /// <summary>
    /// 一键采集：按 Content.GatheringNodes 声明顺序，每个点在 ValidateGather 成功期间反复 TryGather 采干，
    /// 任一失败立即整体停止；不自己算剩余次数/金币，只调 SimHost。
    /// </summary>
    private void OnGatherAllRequested()
    {
        if (_simHost is null || !_simHost.IsBound)
        {
            return;
        }

        int nodeCount = _simHost.Simulation.Content.GatheringNodes.Count;
        int gathered = 0;
        bool stopped = false;
        for (int i = 0; i < nodeCount && !stopped; i++)
        {
            string nodeId = _simHost.Simulation.Content.GatheringNodes[i].Id;
            int perNode = 0;
            while (_simHost.ValidateGather(nodeId).IsSuccess)
            {
                if (perNode >= GatherAllNodeCap || gathered >= GatherAllTotalCap)
                {
                    // 超限即停：防止契约异常时死循环。
                    stopped = true;
                    break;
                }

                if (!_simHost.TryGather(nodeId))
                {
                    // 失败即停：SimHost 已通过 CommandRejected 给出失败提示。
                    stopped = true;
                    break;
                }

                perNode++;
                gathered++;
            }
        }

        _hud.RefreshGathering();
        if (gathered > 1)
        {
            _hud.ShowNotice("采集 " + gathered + " 次", ToastKind.Success);
        }
    }

    private static string ActionVerb(string action) => action switch
    {
        "plant" => "播种",
        "water" => "浇水",
        "harvest" => "收获",
        _ => "操作",
    };
}
