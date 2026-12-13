using Godot;

namespace Funfun.Game.UI;

/// <summary>OptionButton 版本的触控热区，语义与 <see cref="TouchTarget"/> 相同。</summary>
public partial class TouchOptionTarget : OptionButton
{
    public override bool _HasPoint(Vector2 point)
    {
        return TouchHitArea.Contains(point, Size, TouchTarget.MinHitSize);
    }
}
