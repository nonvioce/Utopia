using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD：顶部金币/日期/天气/季节，底部操作/仓库/种子三块可切换面板。
/// 只显示与转发意图；数值取 Rules，可用性取 Validate。
/// </summary>
public partial class Hud : Control
{

    /// <summary>底栏切换后重排金色指示条；布局未完成时 deferred 会再对齐一次。</summary>
    private void ScheduleTabIndicator(bool animate)
    {
        Callable.From(() => UpdateTabIndicator(animate)).CallDeferred();
    }

    /// <summary>Container 布局/安全区变化后把指示条重新贴回当前 tab。</summary>
    private void SyncTabIndicator()
    {
        if (_tabIndicator is null || _tabTween is not null)
        {
            return;
        }

        Button? tab = TabForMode(_mode);
        if (tab is null || tab.Size.X <= 0f)
        {
            return;
        }

        float targetX = Mathf.Round(tab.Position.X);
        float targetWidth = Mathf.Round(tab.Size.X);
        if (Mathf.IsEqualApprox(_tabIndicator.Position.X, targetX)
            && Mathf.IsEqualApprox(_tabIndicator.Size.X, targetWidth))
        {
            return;
        }

        _tabIndicator.Size = new Vector2(targetWidth, 4f);
        _tabIndicator.Position = new Vector2(targetX, 0f);
    }

    /// <summary>指示条宽度贴当前 tab，X 用 0.1s cubic ease-out 滑动并逐帧取整。</summary>
    private void UpdateTabIndicator(bool animate)
    {
        Button? tab = TabForMode(_mode);
        if (tab is null)
        {
            return;
        }

        float width = Mathf.Round(tab.Size.X);
        if (width <= 0f)
        {
            return;
        }

        _tabIndicator.Size = new Vector2(width, 4f);
        float targetX = Mathf.Round(tab.Position.X);
        if (!animate || UiMotion.ReducedMotion)
        {
            _tabTween?.Kill();
            _tabTween = null;
            _tabIndicator.Position = new Vector2(targetX, 0f);
            return;
        }

        if (Mathf.IsEqualApprox(_tabIndicator.Position.X, targetX))
        {
            return;
        }

        _tabTween?.Kill();
        float from = _tabIndicator.Position.X;
        _tabTween = CreateTween();
        _tabTween.TweenMethod(
                Callable.From<float>(x => _tabIndicator.Position = new Vector2(Mathf.Round(x), 0f)),
                from,
                targetX,
                0.1f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tabTween.TweenCallback(Callable.From(() =>
        {
            _tabIndicator.Position = new Vector2(targetX, 0f);
            _tabTween = null;
        }));
    }

    private Button? TabForMode(BottomMode mode) => mode switch
    {
        BottomMode.Action => _actionTab,
        BottomMode.Warehouse => _warehouseTab,
        BottomMode.Seed => _seedTab,
        BottomMode.Items => _itemTab,
        BottomMode.Build => _buildTab,
        _ => null,
    };
}
