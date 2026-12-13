using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 全局按钮回弹：按下缩小 1.5%，松开 0.08s 回弹。只改视觉 scale，
/// 不动布局、不改按钮状态；新加入场景的按钮也会自动挂上。
/// </summary>
public static class UiFeedback
{
    private const string HookMeta = "funfun_ui_feedback";

    public static void Attach(Node root)
    {
        Hook(root);
        root.GetTree().NodeAdded += Hook;
    }

    private static void Hook(Node node)
    {
        if (node is not BaseButton button || button.HasMeta(HookMeta))
        {
            return;
        }

        button.SetMeta(HookMeta, true);
        button.ButtonDown += () => Press(button);
        button.ButtonUp += () => Release(button);
    }

    private static void Press(BaseButton button)
    {
        button.PivotOffset = button.Size * 0.5f;
        button.CreateTween().TweenProperty(button, "scale", new Vector2(0.985f, 0.985f), 0.05f);
    }

    private static void Release(BaseButton button)
    {
        button.CreateTween()
            .TweenProperty(button, "scale", Vector2.One, 0.08f)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
    }
}
