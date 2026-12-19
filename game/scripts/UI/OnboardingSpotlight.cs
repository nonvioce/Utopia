using System.Collections.Generic;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 新手引导聚光遮罩：整屏铺既有浮层遮罩色（<see cref="UiStyles.OverlayBackdrop"/>），
/// 在当前步高亮矩形（主/次）四周外扩 8px 处挖空，让被高亮区域保持原亮度。
/// 单节点 <c>_Draw</c> 绘制、零子节点、零贴图/着色器、不查询世界/模拟、不拦截输入；
/// 透明度/脉冲由 <c>Hud.Onboarding</c> 受 <c>UiMotion.ReducedMotion</c> 门控编排。
/// </summary>
public partial class OnboardingSpotlight : Control
{
    /// <summary>挖空区相对高亮矩形的安全边（对齐 8px 间距阶梯）。</summary>
    public const float Clearance = 8f;

    /// <summary>与 DetailOverlay Backdrop 同一色值/同一 token（InkDeep 45%）。</summary>
    public static readonly Color DimColor = UiStyles.OverlayBackdrop;

    private readonly List<Rect2> _remaining = new(8);
    private readonly Rect2[] _visibleCutouts = new Rect2[2];
    private int _cutoutCount;
    private bool _hasPrimary;
    private bool _hasSecondary;
    private Rect2 _primaryCutout;
    private Rect2 _secondaryCutout;
    private Vector2 _lastSize;

    /// <summary>当前参与绘制的主挖空矩形（全局坐标）；无则 default。</summary>
    public Rect2 PrimaryCutoutGlobal =>
        _hasPrimary ? new Rect2(GlobalPosition + _primaryCutout.Position, _primaryCutout.Size) : default;

    /// <summary>当前参与绘制的次挖空矩形（全局坐标）；无则 default。</summary>
    public Rect2 SecondaryCutoutGlobal =>
        _hasSecondary ? new Rect2(GlobalPosition + _secondaryCutout.Position, _secondaryCutout.Size) : default;

    public bool HasPrimaryCutout => _hasPrimary;

    public bool HasSecondaryCutout => _hasSecondary;

    public int CutoutCount => _cutoutCount;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>
    /// 按当前步高亮矩形（全局坐标）更新挖空区；secondary 不可见时传 null。
    /// 只在矩形变化时 QueueRedraw，不每帧重绘。
    /// </summary>
    public void SetHighlightRects(Rect2? primary, Rect2? secondary)
    {
        Rect2 bounds = new(GlobalPosition, Size);
        bool newPrimary = primary.HasValue && primary.Value.Size.X > 0f && primary.Value.Size.Y > 0f;
        Rect2 primaryCutout = newPrimary ? CutoutFor(primary!.Value, bounds) : default;
        bool newSecondary = secondary.HasValue
            && secondary.Value.Size.X > 0f
            && secondary.Value.Size.Y > 0f;
        Rect2 secondaryCutout = newSecondary ? CutoutFor(secondary!.Value, bounds) : default;
        newPrimary = newPrimary && primaryCutout.HasArea();
        newSecondary = newSecondary && secondaryCutout.HasArea();

        Rect2 newPrimaryLocal = newPrimary
            ? new Rect2(primaryCutout.Position - GlobalPosition, primaryCutout.Size)
            : default;
        Rect2 newSecondaryLocal = newSecondary
            ? new Rect2(secondaryCutout.Position - GlobalPosition, secondaryCutout.Size)
            : default;
        bool sizeChanged = _lastSize != Size;
        if (!sizeChanged
            && newPrimary == _hasPrimary
            && newSecondary == _hasSecondary
            && (!newPrimary || newPrimaryLocal == _primaryCutout)
            && (!newSecondary || newSecondaryLocal == _secondaryCutout))
        {
            return;
        }

        _lastSize = Size;
        _hasPrimary = newPrimary;
        _hasSecondary = newSecondary;
        _primaryCutout = newPrimaryLocal;
        _secondaryCutout = newSecondaryLocal;
        _cutoutCount = 0;
        if (newPrimary)
        {
            _visibleCutouts[_cutoutCount++] = newPrimaryLocal;
        }

        if (newSecondary)
        {
            _visibleCutouts[_cutoutCount++] = newSecondaryLocal;
        }

        QueueRedraw();
    }

    public void ClearCutouts()
    {
        if (!_hasPrimary && !_hasSecondary && _cutoutCount == 0)
        {
            return;
        }

        _hasPrimary = false;
        _hasSecondary = false;
        _cutoutCount = 0;
        _primaryCutout = default;
        _secondaryCutout = default;
        QueueRedraw();
    }

    /// <summary>高亮矩形四周外扩 8px 安全边并裁到遮罩自身范围；无效矩形返回 default。</summary>
    public static Rect2 CutoutFor(Rect2 highlightGlobal, Rect2 boundsGlobal)
    {
        if (highlightGlobal.Size.X <= 0f || highlightGlobal.Size.Y <= 0f
            || boundsGlobal.Size.X <= 0f || boundsGlobal.Size.Y <= 0f)
        {
            return default;
        }

        return highlightGlobal.Grow(Clearance).Intersection(boundsGlobal);
    }

    public override void _Draw()
    {
        Rect2 bounds = new(Vector2.Zero, Size);
        if (bounds.Size.X <= 0f || bounds.Size.Y <= 0f)
        {
            return;
        }

        if (_cutoutCount == 0)
        {
            DrawRect(bounds, DimColor);
            return;
        }

        _remaining.Clear();
        _remaining.Add(bounds);
        for (int i = 0; i < _cutoutCount; i++)
        {
            Subtract(_remaining, _visibleCutouts[i]);
        }

        for (int i = 0; i < _remaining.Count; i++)
        {
            DrawRect(_remaining[i], DimColor);
        }
    }

    private static void Subtract(List<Rect2> rects, Rect2 cutout)
    {
        for (int i = rects.Count - 1; i >= 0; i--)
        {
            Rect2 rect = rects[i];
            if (!rect.Intersects(cutout))
            {
                continue;
            }

            Rect2 overlap = rect.Intersection(cutout);
            if (overlap.Size.X <= 0f || overlap.Size.Y <= 0f)
            {
                continue;
            }

            rects.RemoveAt(i);
            if (overlap.Position.Y > rect.Position.Y)
            {
                rects.Add(new Rect2(
                    rect.Position.X,
                    rect.Position.Y,
                    rect.Size.X,
                    overlap.Position.Y - rect.Position.Y));
            }

            if (overlap.End.Y < rect.End.Y)
            {
                rects.Add(new Rect2(
                    rect.Position.X,
                    overlap.End.Y,
                    rect.Size.X,
                    rect.End.Y - overlap.End.Y));
            }

            if (overlap.Position.X > rect.Position.X)
            {
                rects.Add(new Rect2(
                    rect.Position.X,
                    overlap.Position.Y,
                    overlap.Position.X - rect.Position.X,
                    overlap.Size.Y));
            }

            if (overlap.End.X < rect.End.X)
            {
                rects.Add(new Rect2(
                    overlap.End.X,
                    overlap.Position.Y,
                    rect.End.X - overlap.End.X,
                    overlap.Size.Y));
            }
        }
    }
}
