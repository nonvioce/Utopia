using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 调试统计 HUD：FPS、场景节点数、视图世界查询/刷新与实体规模。
/// 默认关闭；F3 或 <c>--stress</c> 打开。只读统计，不碰模拟状态。
/// </summary>
public partial class DebugHud : Label
{
    private const float RefreshSeconds = 0.25f;

    private SimHost? _host;
    private WorldRoot? _world;
    private float _elapsed;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 200;
        Visible = false;
        SetProcess(false);
        AddThemeFontSizeOverride("font_size", 22);
        AddThemeColorOverride("font_color", Colors.White);
        AddThemeColorOverride("font_outline_color", Colors.Black);
        AddThemeConstantOverride("outline_size", 6);
    }

    public void Bind(SimHost host, WorldRoot world)
    {
        _host = host;
        _world = world;
    }

    /// <summary>开关调试 HUD；关闭时停止逐帧刷新。</summary>
    public void SetEnabled(bool enabled)
    {
        Visible = enabled;
        SetProcess(enabled);
        if (enabled)
        {
            RefreshText();
        }
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        if (_elapsed < RefreshSeconds)
        {
            return;
        }

        _elapsed = 0f;
        RefreshText();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        if (key.Keycode == Key.F3)
        {
            SetEnabled(!Visible);
            GetViewport().SetInputAsHandled();
        }
    }

    private void RefreshText()
    {
        if (_host is null || _world is null)
        {
            return;
        }

        long tick = _host.Simulation.Tick;
        long frame = _world.QueryStats.Frame;
        long peak = _world.QueryStats.Peak;
        Text = "FPS " + Engine.GetFramesPerSecond()
            + "  节点 " + GetTree().GetNodeCount()
            + "  视图节点 " + _world.ViewNodeCount
            + "  世界查询/刷新 " + frame + " (峰值 " + peak + ")"
            + "\ntick " + tick
            + "  地块 " + _world.PlotCount
            + "  作物 " + _world.ActiveCropCount
            + "  建筑 " + _world.BuildingCount
            + "  动物 " + _world.AnimalCount
            + "  工人 " + _world.WorkerCount;
    }
}
