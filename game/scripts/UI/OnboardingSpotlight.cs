using System.Collections.Generic;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 新手引导聚光遮罩：整屏铺既有浮层遮罩色（<see cref="UiStyles.OverlayBackdrop"/>），
/// 在当前步高亮矩形（主/次）四周外扩 8px 处挖空，让被高亮区域保持原亮度。
/// 单节点 <c>_Draw</c> 绘制、零子节点、零贴图/着色器、不查询世界/模拟、不拦截输入；
/// 透明度/脉冲/切步形变由 <c>Hud.Onboarding</c> 受 <c>UiMotion.ReducedMotion</c> 门控编排。
/// </summary>
public partial class OnboardingSpotlight : Control
{
    /// <summary>挖空区相对高亮矩形的安全边（对齐 8px 间距阶梯）。</summary>
    public const float Clearance = 8f;

    /// <summary>首次打开（无上一步）主挖空围绕自身中心缩到的起始比例。</summary>
    private const float EnterPrimaryScale = 0.85f;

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

    private bool _morphing;
    private float _morphProgress;
    private bool _hasTargetPrimary;
    private bool _hasTargetSecondary;
    private Rect2 _targetPrimary;
    private Rect2 _targetSecondary;
    private bool _morphPrimaryActive;
    private bool _morphSecondaryActive;
    private Rect2 _morphFromPrimary;
    private Rect2 _morphToPrimary;
    private Rect2 _morphFromSecondary;
    private Rect2 _morphToSecondary;

    /// <summary>当前参与绘制的主挖空矩形（全局坐标）；无则 default。</summary>
    public Rect2 PrimaryCutoutGlobal =>
        _hasPrimary ? new Rect2(GlobalPosition + _primaryCutout.Position, _primaryCutout.Size) : default;

    /// <summary>当前参与绘制的次挖空矩形（全局坐标）；无则 default。</summary>
    public Rect2 SecondaryCutoutGlobal =>
        _hasSecondary ? new Rect2(GlobalPosition + _secondaryCutout.Position, _secondaryCutout.Size) : default;

    /// <summary>形变终点主挖空矩形（全局坐标）；无目标则 default。</summary>
    public Rect2 MorphTargetPrimaryGlobal =>
        _hasTargetPrimary ? new Rect2(GlobalPosition + _targetPrimary.Position, _targetPrimary.Size) : default;

    /// <summary>形变终点次挖空矩形（全局坐标）；无目标则 default。</summary>
    public Rect2 MorphTargetSecondaryGlobal =>
        _hasTargetSecondary
            ? new Rect2(GlobalPosition + _targetSecondary.Position, _targetSecondary.Size)
            : default;

    public bool HasPrimaryCutout => _hasPrimary;

    public bool HasSecondaryCutout => _hasSecondary;

    public int CutoutCount => _cutoutCount;

    /// <summary>是否处在形变过程中（进度 0..1 未落终态）。</summary>
    public bool IsMorphing => _morphing;

    /// <summary>当前形变进度（0..1）；未形变时保持落位值，ClearCutouts 归 0。</summary>
    public float MorphProgress => _morphProgress;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>
    /// 按当前步高亮矩形（全局坐标）即时更新挖空区；secondary 不可见时传 null。
    /// 只在矩形变化时 QueueRedraw，不每帧重绘；会清掉进行中的形变状态。
    /// </summary>
    public void SetHighlightRects(Rect2? primary, Rect2? secondary)
    {
        Rect2 bounds = new(GlobalPosition, Size);
        bool newPrimary = ResolveCutoutLocal(primary, bounds, out Rect2 primaryLocal);
        bool newSecondary = ResolveCutoutLocal(secondary, bounds, out Rect2 secondaryLocal);
        _morphing = false;
        _morphProgress = 1f;
        _morphPrimaryActive = false;
        _morphSecondaryActive = false;
        _hasTargetPrimary = newPrimary;
        _hasTargetSecondary = newSecondary;
        _targetPrimary = primaryLocal;
        _targetSecondary = secondaryLocal;

        bool sizeChanged = _lastSize != Size;
        if (!sizeChanged
            && newPrimary == _hasPrimary
            && newSecondary == _hasSecondary
            && (!newPrimary || primaryLocal == _primaryCutout)
            && (!newSecondary || secondaryLocal == _secondaryCutout))
        {
            return;
        }

        _lastSize = Size;
        ApplyCurrentState(newPrimary, primaryLocal, newSecondary, secondaryLocal);
    }

    /// <summary>
    /// 开始一次挖空形变：起点取当前已绘制挖空（主/次），终点为目标矩形。
    /// 首次打开（无主挖空）时主挖空从目标围绕中心缩到 85% 进入；
    /// 次挖空出现时从目标中心 0 面积扩散，消失时从当前次挖空收拢到中心 0 面积。
    /// 只记录状态并落进度 0，由 <see cref="SetMorphProgress"/> 推进。
    /// </summary>
    public void BeginMorph(Rect2? primary, Rect2? secondary)
    {
        Rect2 bounds = new(GlobalPosition, Size);
        bool targetPrimary = ResolveCutoutLocal(primary, bounds, out Rect2 primaryTarget);
        bool targetSecondary = ResolveCutoutLocal(secondary, bounds, out Rect2 secondaryTarget);

        _hasTargetPrimary = targetPrimary;
        _hasTargetSecondary = targetSecondary;
        _targetPrimary = primaryTarget;
        _targetSecondary = secondaryTarget;
        _lastSize = Size;

        if (targetPrimary)
        {
            _morphPrimaryActive = true;
            _morphToPrimary = primaryTarget;
            _morphFromPrimary = _hasPrimary
                ? _primaryCutout
                : ScaleAroundCenter(primaryTarget, EnterPrimaryScale);
        }
        else if (_hasPrimary)
        {
            _morphPrimaryActive = true;
            _morphFromPrimary = _primaryCutout;
            _morphToPrimary = ScaleAroundCenter(_primaryCutout, 0f);
        }
        else
        {
            _morphPrimaryActive = false;
            _morphFromPrimary = default;
            _morphToPrimary = default;
        }

        if (targetSecondary)
        {
            _morphSecondaryActive = true;
            _morphToSecondary = secondaryTarget;
            _morphFromSecondary = _hasSecondary
                ? _secondaryCutout
                : ScaleAroundCenter(secondaryTarget, 0f);
        }
        else if (_hasSecondary)
        {
            _morphSecondaryActive = true;
            _morphFromSecondary = _secondaryCutout;
            _morphToSecondary = ScaleAroundCenter(_secondaryCutout, 0f);
        }
        else
        {
            _morphSecondaryActive = false;
            _morphFromSecondary = default;
            _morphToSecondary = default;
        }

        _morphing = true;
        _morphProgress = -1f;
        SetMorphProgress(0f);
    }

    /// <summary>
    /// 推进形变进度 0..1：只在此值变化时重算并 QueueRedraw。
    /// 进度到 1 时直接落到目标矩形（与 <see cref="SetHighlightRects"/> 结果逐像素一致）并结束形变。
    /// </summary>
    public void SetMorphProgress(float progress)
    {
        if (!_morphing)
        {
            return;
        }

        float t = Mathf.Clamp(progress, 0f, 1f);
        if (t == _morphProgress)
        {
            return;
        }

        _morphProgress = t;
        if (t >= 1f)
        {
            _morphing = false;
            ApplyCurrentState(
                _hasTargetPrimary,
                _targetPrimary,
                _hasTargetSecondary,
                _targetSecondary);
            return;
        }

        Rect2 primary = _morphPrimaryActive
            ? LerpRect(_morphFromPrimary, _morphToPrimary, t)
            : default;
        Rect2 secondary = _morphSecondaryActive
            ? LerpRect(_morphFromSecondary, _morphToSecondary, t)
            : default;
        ApplyCurrentState(
            _morphPrimaryActive && primary.HasArea(),
            primary,
            _morphSecondaryActive && secondary.HasArea(),
            secondary);
    }

    public void ClearCutouts()
    {
        bool hasMorphState = _morphing
            || _morphProgress != 0f
            || _hasTargetPrimary
            || _hasTargetSecondary
            || _morphPrimaryActive
            || _morphSecondaryActive;
        if (!_hasPrimary && !_hasSecondary && _cutoutCount == 0 && !hasMorphState)
        {
            return;
        }

        _hasPrimary = false;
        _hasSecondary = false;
        _cutoutCount = 0;
        _primaryCutout = default;
        _secondaryCutout = default;
        _morphing = false;
        _morphProgress = 0f;
        _hasTargetPrimary = false;
        _hasTargetSecondary = false;
        _targetPrimary = default;
        _targetSecondary = default;
        _morphPrimaryActive = false;
        _morphSecondaryActive = false;
        _morphFromPrimary = default;
        _morphToPrimary = default;
        _morphFromSecondary = default;
        _morphToSecondary = default;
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

    private void ApplyCurrentState(
        bool hasPrimary,
        Rect2 primaryLocal,
        bool hasSecondary,
        Rect2 secondaryLocal)
    {
        _hasPrimary = hasPrimary;
        _hasSecondary = hasSecondary;
        _primaryCutout = hasPrimary ? primaryLocal : default;
        _secondaryCutout = hasSecondary ? secondaryLocal : default;
        _cutoutCount = 0;
        if (_hasPrimary)
        {
            _visibleCutouts[_cutoutCount++] = _primaryCutout;
        }

        if (_hasSecondary)
        {
            _visibleCutouts[_cutoutCount++] = _secondaryCutout;
        }

        QueueRedraw();
    }

    private static bool ResolveCutoutLocal(Rect2? highlightGlobal, Rect2 boundsGlobal, out Rect2 cutoutLocal)
    {
        cutoutLocal = default;
        if (!highlightGlobal.HasValue
            || highlightGlobal.Value.Size.X <= 0f
            || highlightGlobal.Value.Size.Y <= 0f)
        {
            return false;
        }

        Rect2 cutout = CutoutFor(highlightGlobal.Value, boundsGlobal);
        if (!cutout.HasArea())
        {
            return false;
        }

        cutoutLocal = new Rect2(cutout.Position - boundsGlobal.Position, cutout.Size);
        return true;
    }

    private static Rect2 LerpRect(Rect2 from, Rect2 to, float t) =>
        new(from.Position.Lerp(to.Position, t), from.Size.Lerp(to.Size, t));

    private static Rect2 ScaleAroundCenter(Rect2 rect, float scale)
    {
        Vector2 size = rect.Size * scale;
        return new Rect2(rect.Position + (rect.Size - size) * 0.5f, size);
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
