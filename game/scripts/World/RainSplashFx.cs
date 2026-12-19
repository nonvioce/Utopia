using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 雨天地面溅水涟漪层：只在雨天（<c>WeatherDef.Rain</c> 经 <c>WorldTint.AtmosphereChanged</c> 转发）显示，
/// 晴天完全不画。挂在 Atmosphere(CanvasLayer 5) 下，位于世界之上、UI(layer 10) 之下；
/// Control 的 MouseFilter 为 Ignore，不拦截触控/鼠标。
/// 单节点 _Draw 批绘制，固定容量、零子节点、零每帧世界查询、无逐帧堆分配；
/// 颜色只取既有雨丝/水岸冰蓝色板（alpha ≤ 0.38），不引入新配色。
/// </summary>
public partial class RainSplashFx : Control
{
    /// <summary>固定水花容量上限；配置数不得超过它。</summary>
    public const int MaxSplashes = 32;

    /// <summary>雨天地面水花配置数（固定）。</summary>
    public const int RainCount = 24;

    /// <summary>单个水花的扩散周期（秒）。</summary>
    public const float CycleSeconds = 0.55f;

    /// <summary>截图/演示共用的固定水花时间（秒），落在下滑扩散中段。</summary>
    public const float DemoShotTime = 0.28f;

    /// <summary>全部水花元素统一 alpha 上限（与雨丝 0.38 同口径）。</summary>
    private const float MaxAlpha = 0.38f;

    // 既有雨天色板：WorldAtmosphere 雨丝 RGB (0.76, 0.86, 1.0)、
    // WaterShoreFx 水岸高光 / 波纹短划 RGB (0.78, 0.96, 1.0) / (0.95, 0.99, 1.0)。
    private static readonly Color RainTint = new(0.76f, 0.86f, 1.00f);
    private static readonly Color ShoreTint = new(0.78f, 0.96f, 1.00f);
    private static readonly Color DashTint = new(0.95f, 0.99f, 1.00f);

    private float _time;
    private bool _frozen;
    private bool _rainy;

    /// <summary>固定容量上限；smoke 断言配置数不超过容量。</summary>
    public int SplashCapacity => MaxSplashes;

    /// <summary>当前配置的水花数：雨天为 RainCount，晴天为 0。</summary>
    public int ConfiguredSplashCount => _rainy ? RainCount : 0;

    /// <summary>当前实际可见水花数；晴天或减少动效时为 0。</summary>
    public int ActiveSplashCount =>
        ConfiguredSplashCount > 0 && Visible && !UiMotion.ReducedMotion
            ? ConfiguredSplashCount
            : 0;

    /// <summary>当前是否处于雨天（由信号驱动，不轮询世界）。</summary>
    public bool IsRainingNow => _rainy;

    /// <summary>是否处于减少动效抑制状态。</summary>
    public bool IsMotionSuppressed => UiMotion.ReducedMotion;

    /// <summary>当前水花时间（秒）；smoke 只读断言。</summary>
    public float FxTime => _time;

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

    /// <summary>
    /// 读档/换模拟时重置：清空时间与雨态并收起，随后由调用方 SetAtmosphere 同步当前天气。
    /// </summary>
    public void Reset()
    {
        _time = 0f;
        _frozen = false;
        _rainy = false;
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>雨态入口：Main.Wiring 把 WorldTint.AtmosphereChanged 的雨天位转发到这里。</summary>
    public void SetAtmosphere(bool rainy)
    {
        _rainy = rainy;
        RefreshMotionState();
        QueueRedraw();
    }

    /// <summary>
    /// 兼容 <c>WorldTint.AtmosphereChanged(isNight, isRainy)</c> 双参信号直接订阅；
    /// 本层只关心雨天，不处理昼夜。
    /// </summary>
    public void SetAtmosphere(bool isNight, bool isRainy) => SetAtmosphere(isRainy);

    /// <summary>
    /// 减少动效门控：开启时隐藏水花并停止逐帧推进，不抖动；
    /// 设置开关变化（Main.OnMotionPreferenceChanged）与绑定/换雨态时同步一次。
    /// </summary>
    public void RefreshMotionState()
    {
        bool show = _rainy && !UiMotion.ReducedMotion;
        Visible = show;
        UpdateProcess();
    }

    /// <summary>
    /// 截图/自测定格入口：把水花时间固定到同一状态并停止自动推进。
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
    /// 固定步推进水花时间；正常由 _Process 每帧调用。
    /// 只改时间与重绘，不创建/销毁节点，不查询世界，不分配数组/对象。
    /// </summary>
    public void AdvanceFx(float delta)
    {
        if (delta <= 0f || _frozen || !_rainy || UiMotion.ReducedMotion)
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
        if (_frozen || !_rainy || UiMotion.ReducedMotion)
        {
            return;
        }

        AdvanceFx((float)delta);
    }

    public override void _Draw()
    {
        if (!_rainy || UiMotion.ReducedMotion)
        {
            return;
        }

        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        // 24 个落点铺成 4 列 × 6 行网格，格内按索引哈希抖动；
        // 同一帧同画面，无随机数对象、无数组分配。
        float cellWidth = size.X / 4f;
        float cellHeight = size.Y / 6f;
        for (int i = 0; i < RainCount; i++)
        {
            int column = i % 4;
            int row = i / 4;
            float x = (column + 0.15f + Rand(i, 2) * 0.7f) * cellWidth;
            float y = (row + 0.15f + Rand(i, 3) * 0.7f) * cellHeight;

            float phase = Rand(i, 1) * CycleSeconds;
            float local = Mathf.PosMod(_time + phase, CycleSeconds);
            float progress = local / CycleSeconds;
            float fade = 1f - progress;

            // 外扩的扁椭圆环：半径随周期增长、alpha 线性衰减。
            float rx = 5f + progress * 17f;
            float ry = rx * 0.42f;
            float alpha = MaxAlpha * fade;
            Color tint = (i & 1) == 0 ? ShoreTint : RainTint;
            DrawFlatRing(
                x,
                y,
                rx,
                ry,
                new Color(tint.R, tint.G, tint.B, alpha));

            // 半数水花附 1 条向上溅起的小水点短划，与环同步淡出。
            if ((i & 1) == 0)
            {
                float rise = progress * 7f;
                DrawLine(
                    new Vector2(x - 1f, y - 3f - rise),
                    new Vector2(x + 2f, y - 9f - rise),
                    new Color(DashTint.R, DashTint.G, DashTint.B, alpha * 0.9f),
                    2f);
            }
        }
    }

    /// <summary>用 6 段折线拼出像素风扁椭圆环（无数组分配）。</summary>
    private void DrawFlatRing(float cx, float cy, float rx, float ry, Color color)
    {
        float prevX = cx + rx;
        float prevY = cy;
        for (int step = 1; step <= 6; step++)
        {
            float angle = step * (Mathf.Pi / 3f);
            float nextX = cx + Mathf.Cos(angle) * rx;
            float nextY = cy + Mathf.Sin(angle) * ry;
            DrawLine(new Vector2(prevX, prevY), new Vector2(nextX, nextY), color, 2f);
            prevX = nextX;
            prevY = nextY;
        }
    }

    private void UpdateProcess()
    {
        if (!IsInsideTree())
        {
            return;
        }

        SetProcess(_rainy && !_frozen && !UiMotion.ReducedMotion);
    }

    /// <summary>确定性 0..1 伪随机（按水花索引 + 盐）：无状态、无分配、重开不跳变。</summary>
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
