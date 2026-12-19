using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{

    private async Task<bool> ApplyLayoutSizeAsync(int width, int height)
    {
        Vector2I target = new(width, height);
        GetTree().Root.Size = target;
        DisplayServer.WindowSetSize(target);
        for (int i = 0; i < 5; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (GetTree().Root.Size == target)
            {
                await TwoLayoutFramesAsync();
                return true;
            }
        }

        return GetTree().Root.Size == target;
    }

    private async Task TwoLayoutFramesAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static Vector2 ExpectedVisibleSize(int width, int height)
    {
        const float baseWidth = 1080f;
        const float baseHeight = 1920f;
        float aspect = (float)width / height;
        float baseAspect = baseWidth / baseHeight;
        return aspect > baseAspect + 0.0001f
            ? new Vector2(baseHeight * aspect, baseHeight)
            : new Vector2(baseWidth, baseWidth / aspect);
    }

    private static SafeArea.Insets ExpectedInsets(
        Vector2 design,
        Vector2I window,
        Vector2I origin,
        Rect2I safe)
    {
        int left = SafeArea.FallbackLeft;
        int top = SafeArea.FallbackTop;
        int right = SafeArea.FallbackRight;
        int bottom = SafeArea.FallbackBottom;
        if (window.X > 0 && window.Y > 0 && safe.Size.X > 0 && safe.Size.Y > 0)
        {
            int insetLeft = safe.Position.X - origin.X;
            int insetTop = safe.Position.Y - origin.Y;
            int insetRight = origin.X + window.X - safe.End.X;
            int insetBottom = origin.Y + window.Y - safe.End.Y;
            bool inside = insetLeft >= 0 && insetTop >= 0 && insetRight >= 0 && insetBottom >= 0
                && insetLeft + insetRight < window.X
                && insetTop + insetBottom < window.Y;
            if (inside)
            {
                float sx = design.X / window.X;
                float sy = design.Y / window.Y;
                left = Math.Max(SafeArea.FallbackLeft, Mathf.RoundToInt(insetLeft * sx));
                top = Math.Max(SafeArea.FallbackTop, Mathf.RoundToInt(insetTop * sy));
                right = Math.Max(SafeArea.FallbackRight, Mathf.RoundToInt(insetRight * sx));
                bottom = Math.Max(SafeArea.FallbackBottom, Mathf.RoundToInt(insetBottom * sy));
            }
        }

        bottom += SafeArea.ActionBarBottomBreathing;
        int maxX = Math.Max(0, Mathf.RoundToInt(design.X / 3f));
        int maxY = Math.Max(0, Mathf.RoundToInt(design.Y / 3f));
        return new SafeArea.Insets(
            Math.Min(left, maxX),
            Math.Min(top, maxY),
            Math.Min(right, maxX),
            Math.Min(bottom, maxY));
    }

    private static Rect2 InsetsRect(Vector2 viewport, SafeArea.Insets insets) => new(
        insets.Left,
        insets.Top,
        viewport.X - insets.Left - insets.Right,
        viewport.Y - insets.Top - insets.Bottom);

    private static string InsetsText(SafeArea.Insets insets) =>
        insets.Left + "/" + insets.Top + "/" + insets.Right + "/" + insets.Bottom;

    private static bool RectInside(Rect2 inner, Rect2 outer, float tolerance)
    {
        return inner.Size.X > 0f && inner.Size.Y > 0f
            && inner.Position.X >= outer.Position.X - tolerance
            && inner.Position.Y >= outer.Position.Y - tolerance
            && inner.End.X <= outer.End.X + tolerance
            && inner.End.Y <= outer.End.Y + tolerance;
    }

    private static bool CheckSafeNodeBounds(Control safeNode, Vector2 viewport)
    {
        Rect2 r = safeNode.GetGlobalRect();
        return Math.Abs(r.Position.X) <= 0.5f
            && Math.Abs(r.Position.Y) <= 0.5f
            && Math.Abs(r.Size.X - viewport.X) <= 0.5f
            && Math.Abs(r.Size.Y - viewport.Y) <= 0.5f;
    }

    private static List<Control> VisibleButtons(Node root)
    {
        var result = new List<Control>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is BaseButton button
                && button.IsVisibleInTree()
                && button.Size.X > 0f
                && button.Size.Y > 0f)
            {
                result.Add(button);
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return result;
    }

    private static bool ButtonsInsideRect(List<Control> buttons, Rect2 container)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            if (!RectInside(buttons[i].GetGlobalRect(), container, 0.5f))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ButtonsDoNotOverlap(List<Control> buttons)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Rect2 a = buttons[i].GetGlobalRect();
            for (int j = i + 1; j < buttons.Count; j++)
            {
                Rect2 b = buttons[j].GetGlobalRect();
                if (a.Intersects(b))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ButtonsAvoidCutouts(
        List<Control> buttons,
        Vector2 viewport,
        Vector2I window,
        int physicalLeft,
        int physicalTop,
        int physicalRight,
        int physicalBottom)
    {
        float sx = viewport.X / window.X;
        float sy = viewport.Y / window.Y;
        float left = Mathf.Round(physicalLeft * sx);
        float top = Mathf.Round(physicalTop * sy);
        float right = Mathf.Round(physicalRight * sx);
        float bottom = Mathf.Round(physicalBottom * sy);
        var topCut = new Rect2(0f, 0f, viewport.X, top);
        var bottomCut = new Rect2(0f, viewport.Y - bottom, viewport.X, bottom);
        var leftCut = new Rect2(0f, 0f, left, viewport.Y);
        var rightCut = new Rect2(viewport.X - right, 0f, right, viewport.Y);
        for (int i = 0; i < buttons.Count; i++)
        {
            Rect2 r = buttons[i].GetGlobalRect();
            if ((top > 0f && r.Intersects(topCut))
                || (bottom > 0f && r.Intersects(bottomCut))
                || (left > 0f && r.Intersects(leftCut))
                || (right > 0f && r.Intersects(rightCut)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool VisibleLabelsInsideSafeRect(Node root, Rect2 safeRect)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is Label label
                && label.IsVisibleInTree()
                && label.Size.X > 0f
                && label.Size.Y > 0f
                && !HasScrollAncestor(label))
            {
                if (!RectInside(label.GetGlobalRect(), safeRect, 0.5f))
                {
                    return false;
                }
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return true;
    }

    private static bool VisibleLabelsInsideRect(Node root, Rect2 container)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is Label label
                && label.IsVisibleInTree()
                && label.Size.X > 0f
                && label.Size.Y > 0f
                && !HasScrollAncestor(label))
            {
                if (!RectInside(label.GetGlobalRect(), container, 0.5f))
                {
                    return false;
                }
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return true;
    }

    private static bool HasScrollAncestor(Node node)
    {
        Node? parent = node.GetParent();
        while (parent is not null)
        {
            if (parent is ScrollContainer)
            {
                return true;
            }

            parent = parent.GetParent();
        }

        return false;
    }

    private static bool IsDescendantOf(Node node, Node ancestor)
    {
        Node? current = node;
        while (current is not null)
        {
            if (current == ancestor)
            {
                return true;
            }

            current = current.GetParent();
        }

        return false;
    }
}
