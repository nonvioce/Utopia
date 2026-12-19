using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 季节粒子层：只读 <c>sim.Date.SeasonIndex</c> 驱动的纯代码像素风粒子。
/// 挂在 Atmosphere(CanvasLayer 5) 下，位于世界之上、UI(layer 10) 之下；
/// Control 的 MouseFilter 为 Ignore，不拦截触控/鼠标。
/// 单节点 _Draw 批绘制，固定容量、零子节点、零每帧世界查询；
/// 颜色复用既有季节/昼夜/雨天色板，不引入新配色。
/// </summary>
public partial class SeasonParticles : Control
{
    /// <summary>固定粒子容量上限；四季配置数不得超过它。</summary>
    public const int MaxParticles = 64;

    /// <summary>春：少量花瓣/柳絮。</summary>
    public const int SpringCount = 20;

    /// <summary>夏：本批口径不放粒子（0），避免遮住夏季浓绿画面。</summary>
    public const int SummerCount = 0;

    /// <summary>秋：落叶。</summary>
    public const int AutumnCount = 28;

    /// <summary>冬：飘雪。</summary>
    public const int WinterCount = 56;

    /// <summary>截图/演示共用的固定粒子时间（秒），保证同帧确定性。</summary>
    public const float DemoShotTime = 2.4f;

    // 基础色全部取自既有色板：设计 42 的 gold/wood/panel_light/text_light，
    // 以及 WorldAtmosphere 雨丝 / WaterShoreFx 水岸高光的冰蓝色。
    private static readonly Color GoldColor = new(0.996f, 0.682f, 0.204f, 0.86f);
    private static readonly Color WoodColor = new(0.722f, 0.435f, 0.314f, 0.86f);
    private static readonly Color PanelLightColor = new(0.965f, 0.792f, 0.624f, 0.78f);
    private static readonly Color TextLightColor = new(1.000f, 0.957f, 0.722f, 0.74f);
    private static readonly Color SnowBright = new(0.950f, 0.990f, 1.000f, 0.86f);
    private static readonly Color SnowCool = new(0.780f, 0.960f, 1.000f, 0.62f);
    private static readonly Color SnowPale = new(0.760f, 0.860f, 1.000f, 0.56f);

    private int _seasonIndex;
    private int _seasonCount;
    private float _time;
    private bool _frozen;
    private bool _night;
    private bool _rainy;

    /// <summary>当前季节索引（0 春 .. 3 冬）。</summary>
    public int SeasonIndex => _seasonIndex;

    /// <summary>当前季节配置的粒子数（含被 ReducedMotion 隐藏前）。</summary>
    public int ConfiguredParticleCount => _seasonCount;

    /// <summary>当前实际可见粒子数；减少动效时隐藏为 0。</summary>
    public int ActiveParticleCount =>
        _seasonCount > 0 && Visible && !UiMotion.ReducedMotion ? _seasonCount : 0;

    /// <summary>固定容量上限；smoke 断言配置数不超过容量。</summary>
    public int ParticleCapacity => MaxParticles;

    /// <summary>粒子是否处于减少动效抑制状态。</summary>
    public bool IsMotionSuppressed => UiMotion.ReducedMotion;

    /// <summary>当前粒子时间（秒）；smoke 只读断言。</summary>
    public float ParticleTime => _time;

    /// <summary>是否已被定格（截图模式）。</summary>
    public bool IsFrozen => _frozen;

    /// <summary>子树节点数：仅自身一个节点，零子节点。</summary>
    public int NodeCount => GetChildCount() + 1;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        SetProcess(false);
    }

    /// <summary>绑定模拟实例：只读一次 <c>Date.SeasonIndex</c>，不查询世界、不写状态。</summary>
    public void Bind(ISimulation sim)
    {
        _time = 0f;
        _frozen = false;
        _seasonIndex = Normalize(sim.Date.SeasonIndex);
        _seasonCount = CountForSeason(_seasonIndex);
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>季节切换入口：Main.Wiring 把 WorldTint.SeasonChanged 转发到这里。</summary>
    public void SetSeason(int seasonIndex)
    {
        int normalized = Normalize(seasonIndex);
        _seasonIndex = normalized;
        _seasonCount = CountForSeason(normalized);
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>昼夜/雨天修饰：Main.Wiring 把 WorldTint.AtmosphereChanged 转发到这里。</summary>
    public void SetAtmosphere(bool isNight, bool isRainy)
    {
        _night = isNight;
        _rainy = isRainy;
        QueueRedraw();
    }

    /// <summary>
    /// 减少动效门控：开启时隐藏粒子并停止逐帧推进，不抖动；
    /// 设置开关变化（Main.OnMotionPreferenceChanged）与绑定/换季时同步一次。
    /// </summary>
    public void RefreshMotionState()
    {
        bool show = _seasonCount > 0 && !UiMotion.ReducedMotion;
        Visible = show;
        if (IsInsideTree())
        {
            SetProcess(show && !_frozen);
        }
    }

    /// <summary>
    /// 截图/自测定格入口：把粒子时间固定到同一状态并停止自动推进。
    /// demo 的 SettleEnvironmentForShot 与截图入口都调用它。
    /// </summary>
    public void FreezeForShot(float time = DemoShotTime)
    {
        _frozen = true;
        _time = Mathf.Max(0f, time);
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>解除定格（正常运行时恢复逐帧推进）；smoke 可用于还原。</summary>
    public void Unfreeze()
    {
        _frozen = false;
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>
    /// 固定步推进粒子时间；正常由 _Process 每帧调用。
    /// 只改时间与重绘，不创建/销毁节点，不查询世界，不分配节点。
    /// </summary>
    public void AdvanceFx(float delta)
    {
        if (delta <= 0f || UiMotion.ReducedMotion || _seasonCount <= 0)
        {
            return;
        }

        _time += delta;
        if (_time > 3600f)
        {
            _time = Mathf.PosMod(_time, 3600f);
        }

        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_frozen || UiMotion.ReducedMotion || _seasonCount <= 0)
        {
            return;
        }

        AdvanceFx((float)delta);
    }

    public override void _Draw()
    {
        if (_seasonCount <= 0 || UiMotion.ReducedMotion)
        {
            return;
        }

        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        switch (_seasonIndex)
        {
            case 0:
                DrawSpring(size);
                break;
            case 2:
                DrawAutumn(size);
                break;
            case 3:
                DrawWinter(size);
                break;
        }
    }

    private void DrawWinter(Vector2 size)
    {
        for (int i = 0; i < _seasonCount; i++)
        {
            float speed = 42f + Rand(i, 11) * 46f;
            float phase = Rand(i, 13) * Mathf.Pi * 2f;
            float sway = Mathf.Sin(_time * (1.1f + Rand(i, 14) * 1.3f) + phase)
                * (8f + Rand(i, 15) * 14f);
            float x = Mathf.PosMod(Rand(i, 12) * size.X + sway, size.X);
            float y = Mathf.PosMod(Rand(i, 16) * size.Y + _time * speed, size.Y);
            Color color = Shade(i % 4 == 0 ? SnowCool : (i % 7 == 0 ? SnowPale : SnowBright));
            switch (i % 3)
            {
                case 0:
                    DrawRect(new Rect2(x, y, 4f, 4f), color);
                    break;
                case 1:
                    DrawRect(new Rect2(x, y, 3f, 3f), color);
                    break;
                default:
                    DrawLine(new Vector2(x, y), new Vector2(x - 2f, y + 7f), color, 2f);
                    break;
            }
        }
    }

    private void DrawAutumn(Vector2 size)
    {
        for (int i = 0; i < _seasonCount; i++)
        {
            float speed = 36f + Rand(i, 21) * 40f;
            float drift = 14f + Rand(i, 22) * 28f;
            float phase = Rand(i, 23) * Mathf.Pi * 2f;
            float sway = Mathf.Sin(_time * (0.9f + Rand(i, 24)) + phase) * 20f;
            float x = Mathf.PosMod(
                Rand(i, 25) * size.X + _time * drift + sway,
                size.X);
            float y = Mathf.PosMod(Rand(i, 26) * size.Y + _time * speed, size.Y);
            Color color = Shade(i % 3 == 0
                ? GoldColor
                : (i % 3 == 1 ? WoodColor : PanelLightColor));
            if (i % 4 == 3)
            {
                Vector2 from = new(x, y);
                Vector2 to = new(x + 8f, y + 4f);
                DrawLine(from, to, color, 3f);
                continue;
            }

            DrawRect(new Rect2(x, y, 8f, 4f), color);
            bool flip = Mathf.Sin(_time * 2.2f + phase) >= 0f;
            DrawRect(new Rect2(flip ? x + 6f : x - 2f, y + 1f, 3f, 3f), color);
        }
    }

    private void DrawSpring(Vector2 size)
    {
        for (int i = 0; i < _seasonCount; i++)
        {
            float speed = 14f + Rand(i, 31) * 14f;
            float drift = 18f + Rand(i, 32) * 18f;
            float phase = Rand(i, 33) * Mathf.Pi * 2f;
            float x = Mathf.PosMod(
                Rand(i, 34) * size.X + _time * drift
                + Mathf.Sin(_time * (0.8f + Rand(i, 35)) + phase) * 14f,
                size.X);
            float y = Mathf.PosMod(
                Rand(i, 36) * size.Y + _time * speed
                + Mathf.Sin(_time * (1.2f + Rand(i, 37)) + phase) * 5f,
                size.Y);
            Color color = Shade(i % 2 == 0 ? PanelLightColor : TextLightColor);
            if (i % 4 == 3)
            {
                // 柳絮短划：像素风 2px 短线。
                DrawLine(new Vector2(x, y), new Vector2(x + 2f, y + 6f), color, 2f);
            }
            else
            {
                DrawRect(new Rect2(x, y, 5f, 3f), color);
            }
        }
    }

    private Color Shade(Color color)
    {
        Color season = WorldTint.SeasonTint(_seasonIndex);
        float r = color.R * season.R;
        float g = color.G * season.G;
        float b = color.B * season.B;
        if (_rainy)
        {
            Color overcast = WorldTint.OvercastTint;
            r *= overcast.R;
            g *= overcast.G;
            b *= overcast.B;
        }

        if (_night)
        {
            Color night = WorldTint.NightTint;
            r *= night.R;
            g *= night.G;
            b *= night.B;
        }

        return new Color(r, g, b, color.A);
    }

    private static int Normalize(int seasonIndex) => ((seasonIndex % 4) + 4) % 4;

    /// <summary>四季粒子数口径：春花瓣/柳絮、夏不放、秋落叶、冬飘雪。</summary>
    public static int CountForSeason(int seasonIndex)
    {
        return Normalize(seasonIndex) switch
        {
            0 => SpringCount,
            1 => SummerCount,
            2 => AutumnCount,
            _ => WinterCount,
        };
    }

    /// <summary>确定性 0..1 伪随机（按粒子索引 + 盐）：无状态、无分配、重开不跳变。</summary>
    private static float Rand(int index, int salt)
    {
        unchecked
        {
            uint hash = (uint)(index + 1) * 2654435761u;
            hash ^= (uint)salt * 2246822519u;
            hash ^= hash >> 15;
            hash *= 3266489917u;
            hash ^= hash >> 16;
            return (hash & 0x00ffffffu) / 16777215f;
        }
    }
}
