using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 按钮按压反馈已收口到主题 pressed 九宫格；UI 不做非整数缩放。
/// 保留空入口，避免历史调用点再次把 0.985 缩放带回来。
/// </summary>
public static class UiFeedback
{
    public static void Attach(Node root)
    {
        // 无操作：视觉反馈由 Button/styles/pressed 提供，像素网格不因动画抖动。
    }
}
