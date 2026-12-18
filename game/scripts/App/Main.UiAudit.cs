using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Sim;
using Funfun.Game.Assets;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// --uiaudit：像素级 UI 自检。遍历 HUD 树，断言整数缩放/尺寸/位置、
/// 最近邻纹理、整数主题边距、无模糊阴影，以及 88×88 触控热区。
/// 任一失败以非 0 退出码结束，供 CI 当门禁。
/// </summary>
public partial class Main
{
    private static readonly string[] ButtonStyleKeys =
    {
        "normal", "hover", "pressed", "disabled", "focus",
    };

    private readonly List<string> _uiAuditFailures = new();

    private async void RunUiAuditAndQuit(ISimulation sim)
    {
        var report = new StringBuilder();
        report.AppendLine("== uiaudit ==");
        // 像素门禁只看终态：关闭动效，避免量到滑入中间的半像素位置。
        UiMotion.ReducedMotion = true;
        GetTree().Root.Size = new Vector2I(1080, 1920);
        await SettleAsync();

        bool ok = true;
        _hud.OpenActions();
        await SettleAsync();
        ok &= AuditUiState("main", report);
        ok &= await AuditOverlayMotionAsync(report);

        var panels = new (string Name, Action Open, Action Close)[]
        {
            ("warehouse", _hud.OpenWarehouse, _hud.OpenActions),
            ("seeds", _hud.OpenSeeds, _hud.OpenActions),
            ("items", _hud.OpenItems, _hud.OpenActions),
            ("builds", _hud.OpenBuilds, _hud.OpenActions),
            ("system", () => _hud.OpenSystemPanel("uiaudit"), _hud.CloseSystemPanel),
            ("weather", _hud.OpenWeatherDetail, _hud.CloseWeatherDetail),
            ("shop", _hud.OpenShop, _hud.CloseShop),
            ("requests", _hud.OpenRequests, _hud.CloseRequests),
            ("skills", _hud.OpenSkillShop, _hud.CloseSkillShop),
            ("bibles", _hud.OpenBible, _hud.CloseBible),
            ("log", _hud.OpenLog, _hud.CloseLog),
            ("workers", _hud.OpenWorkers, _hud.CloseWorkers),
            ("gather", _hud.OpenGathering, _hud.CloseGathering),
            ("vehicles", _hud.OpenVehicles, _hud.CloseVehicles),
            ("growth", _hud.OpenGrowth, _hud.CloseGrowth),
            ("town", _hud.OpenTown, _hud.CloseTown),
            ("tours", _hud.OpenTours, _hud.CloseTours),
            ("contests", _hud.OpenContests, _hud.CloseContests),
            ("story", _hud.OpenStories, _hud.CloseStory),
            ("mods", _hud.OpenMods, _hud.CloseMods),
            ("resume", () => _hud.ShowResumePrompt("uiaudit"), _hud.CloseResumePrompt),
            ("onboarding", _hud.OpenOnboarding, _hud.CancelOnboarding),
        };

        foreach ((string name, Action open, Action close) in panels)
        {
            open();
            await SettleAsync();
            await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
            ok &= AuditUiState(name, report);
            close();
            await ToSignal(GetTree().CreateTimer(0.15), SceneTreeTimer.SignalName.Timeout);
        }

        // 触控热区复用 fontcheck 的 _HasPoint 探针，覆盖 TouchTarget 的扩展命中区。
        _uiAuditFailures.Clear();
        ok &= CheckTouchTargets(_hud, report);
        AuditThemeConsistency(ResourceCatalog.Instance.UiTheme, report);
        ok &= AuditTheme(report);
        AppendConsistencySummary(report);

        report.AppendLine("result=" + (ok ? "PASS" : "FAIL"));
        GD.Print(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    private async Task SettleAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private bool AuditUiState(string label, StringBuilder report)
    {
        _uiAuditFailures.Clear();
        var counters = new AuditCounters();
        AuditNode(_hud, counters);

        bool ok = _uiAuditFailures.Count == 0;
        if (counters.Shadows == 0 || counters.Strokes == 0)
        {
            _uiAuditFailures.Add("decorations missing: shadows=" + counters.Shadows + " strokes=" + counters.Strokes);
            ok = false;
        }

        report.AppendLine(
            "[" + label + "] controls=" + counters.Controls
            + " buttons=" + counters.Buttons
            + " textures=" + counters.Textures
            + " styleboxes=" + counters.StyleBoxes
            + " shadows=" + counters.Shadows
            + " strokes=" + counters.Strokes
            + " fail=" + _uiAuditFailures.Count
            + " ok=" + ok);
        for (int i = 0; i < _uiAuditFailures.Count && i < 8; i++)
        {
            report.AppendLine("  FAIL " + _uiAuditFailures[i]);
        }

        return ok;
    }

    private void AuditNode(Node node, AuditCounters counters)
    {
        if (node is CanvasItem canvas && !HasNearestFilter(canvas))
        {
            Fail(node, "texture_filter=" + canvas.TextureFilter);
        }

        if (node is Control control)
        {
            counters.Controls++;
            RequireInteger(node, "scale.x", control.Scale.X);
            RequireInteger(node, "scale.y", control.Scale.Y);

            if (control.IsVisibleInTree())
            {
                RequireInteger(node, "position.x", control.Position.X);
                RequireInteger(node, "position.y", control.Position.Y);
                RequireInteger(node, "size.x", control.Size.X);
                RequireInteger(node, "size.y", control.Size.Y);
                RequireInteger(node, "global_position.x", control.GlobalPosition.X);
                RequireInteger(node, "global_position.y", control.GlobalPosition.Y);
            }

            AuditStyleBoxes(control, counters);
        }

        if (node is BaseButton)
        {
            counters.Buttons++;
        }

        if (node is HardShadow)
        {
            counters.Shadows++;
            AuditDecoration((UiDecoration)node, "shadow");
        }

        if (node is InnerStroke)
        {
            counters.Strokes++;
            AuditDecoration((UiDecoration)node, "stroke");
        }

        if (node is TextureRect || node is Button { Icon: not null })
        {
            counters.Textures++;
        }

        AuditConsistencyNode(node, counters);

        foreach (Node child in node.GetChildren())
        {
            AuditNode(child, counters);
        }
    }

    private static bool HasNearestFilter(CanvasItem item)
    {
        Node? node = item;
        while (node is CanvasItem canvas)
        {
            if (canvas.TextureFilter != CanvasItem.TextureFilterEnum.ParentNode)
            {
                return canvas.TextureFilter == CanvasItem.TextureFilterEnum.Nearest;
            }

            node = canvas.GetParent();
        }

        // 没有任何显式覆盖时，项目默认必须是 Nearest（project.godot = 0）。
        return ProjectSettings
            .GetSetting("rendering/textures/canvas_textures/default_texture_filter")
            .AsInt32() == 0;
    }

    /// <summary>装饰节点必须脱离子布局、画在目标后面，并严格跟随目标矩形。</summary>
    private void AuditDecoration(UiDecoration decoration, string label)
    {
        if (!decoration.TopLevel || !decoration.ShowBehindParent)
        {
            Fail(decoration, label + " top_level=" + decoration.TopLevel
                + " behind_parent=" + decoration.ShowBehindParent);
            return;
        }

        if (decoration.Target is not Control target)
        {
            Fail(decoration, label + " target missing");
            return;
        }

        // 隐藏面板不参与像素栅格检查：它的影子不渲染，等面板打开后再跟踪。
        if (!decoration.IsVisibleInTree() || !target.IsVisibleInTree())
        {
            return;
        }

        Vector2 padding = decoration is HardShadow
            ? new Vector2(UiStyles.HardShadowOffset, UiStyles.HardShadowOffset)
            : Vector2.Zero;
        Vector2 expectedSize = target.Size + padding;
        if (Math.Abs(decoration.Size.X - expectedSize.X) > 0.001f
            || Math.Abs(decoration.Size.Y - expectedSize.Y) > 0.001f)
        {
            Fail(decoration, label + " size=" + decoration.Size + " want=" + expectedSize);
        }

        if (Math.Abs(decoration.GlobalPosition.X - target.GlobalPosition.X) > 0.001f
            || Math.Abs(decoration.GlobalPosition.Y - target.GlobalPosition.Y) > 0.001f)
        {
            Fail(decoration, label + " follows target position");
        }
    }

    private void AuditStyleBoxes(Control control, AuditCounters counters)
    {
        if (control is PanelContainer or Panel)
        {
            AuditStyleBox(control, "panel", counters);
        }

        if (control is BaseButton)
        {
            foreach (string key in ButtonStyleKeys)
            {
                AuditStyleBox(control, key, counters);
            }
        }

        if (control is ProgressBar)
        {
            AuditStyleBox(control, "background", counters);
            AuditStyleBox(control, "fill", counters);
        }

        if (control is HSlider)
        {
            AuditStyleBox(control, "slider", counters);
            AuditStyleBox(control, "grabber_area", counters);
            AuditStyleBox(control, "grabber_area_highlight", counters);
        }

        if (control is LineEdit)
        {
            AuditStyleBox(control, "normal", counters);
            AuditStyleBox(control, "focus", counters);
        }

        if (control is Label)
        {
            // RibbonTitle / ToastLabel 等把九宫格挂在 Label.styles/normal 上。
            AuditStyleBox(control, "normal", counters);
        }
    }

    private void AuditStyleBox(Control control, string key, AuditCounters counters)
    {
        StyleBox? box = control.GetThemeStylebox(key);
        if (box is null)
        {
            return;
        }

        if (!counters.StyleBoxIds.Add(box.GetInstanceId()))
        {
            return;
        }

        counters.StyleBoxes++;
        string where = _hud.GetPathTo(control) + ":" + key;
        AuditStyleBoxConsistency(where, box);
        RequireInteger(where, "content_margin.left", box.ContentMarginLeft);
        RequireInteger(where, "content_margin.top", box.ContentMarginTop);
        RequireInteger(where, "content_margin.right", box.ContentMarginRight);
        RequireInteger(where, "content_margin.bottom", box.ContentMarginBottom);

        switch (box)
        {
            case StyleBoxTexture texture:
                RequireInteger(where, "texture_margin.left", texture.TextureMarginLeft);
                RequireInteger(where, "texture_margin.top", texture.TextureMarginTop);
                RequireInteger(where, "texture_margin.right", texture.TextureMarginRight);
                RequireInteger(where, "texture_margin.bottom", texture.TextureMarginBottom);
                break;

            case StyleBoxFlat flat:
                RequireInteger(where, "border.left", flat.BorderWidthLeft);
                RequireInteger(where, "border.top", flat.BorderWidthTop);
                RequireInteger(where, "border.right", flat.BorderWidthRight);
                RequireInteger(where, "border.bottom", flat.BorderWidthBottom);
                RequireInteger(where, "corner.top_left", flat.CornerRadiusTopLeft);
                RequireInteger(where, "corner.top_right", flat.CornerRadiusTopRight);
                RequireInteger(where, "corner.bottom_right", flat.CornerRadiusBottomRight);
                RequireInteger(where, "corner.bottom_left", flat.CornerRadiusBottomLeft);
                RequireInteger(where, "shadow_offset.x", flat.ShadowOffset.X);
                RequireInteger(where, "shadow_offset.y", flat.ShadowOffset.Y);
                if (flat.ShadowSize > 0)
                {
                    _uiAuditFailures.Add(where + " blur shadow_size=" + flat.ShadowSize);
                }

                // 有圆角/描边时关闭抗锯齿，否则角区会出现半透明像素。
                if (flat.AntiAliasing
                    && (flat.CornerRadiusTopLeft > 0
                        || flat.CornerRadiusTopRight > 0
                        || flat.CornerRadiusBottomRight > 0
                        || flat.CornerRadiusBottomLeft > 0
                        || flat.BorderWidthLeft > 0
                        || flat.BorderWidthTop > 0
                        || flat.BorderWidthRight > 0
                        || flat.BorderWidthBottom > 0))
                {
                    _uiAuditFailures.Add(where + " anti_aliasing=true");
                }

                break;

            case StyleBoxLine line:
                RequireInteger(where, "thickness", line.Thickness);
                break;
        }
    }

    private bool AuditTheme(StringBuilder report)
    {
        bool ok = _uiAuditFailures.Count == 0;
        int defaultFilter = ProjectSettings
            .GetSetting("rendering/textures/canvas_textures/default_texture_filter")
            .AsInt32();
        if (defaultFilter != 0)
        {
            _uiAuditFailures.Add("project default_texture_filter=" + defaultFilter + " (want 0/Nearest)");
            ok = false;
        }

        report.AppendLine(
            "theme: default_texture_filter=" + defaultFilter
            + " fail=" + _uiAuditFailures.Count
            + " ok=" + ok);
        for (int i = 0; i < _uiAuditFailures.Count && i < 8; i++)
        {
            report.AppendLine("  FAIL " + _uiAuditFailures[i]);
        }

        return ok;
    }

    private void RequireInteger(Node node, string field, float value)
    {
        RequireInteger(_hud.GetPathTo(node), field, value);
    }

    private void RequireInteger(string where, string field, float value)
    {
        if (Math.Abs(value - Mathf.Round(value)) > 0.001f)
        {
            _uiAuditFailures.Add(where + " " + field + "=" + value.ToString("0.###"));
        }
    }

    private void RequireInteger(string where, string field, int value)
    {
        // int 天然是整数；保留重载让 border/corner 检查口径一致。
    }

    private void Fail(Node node, string message)
    {
        _uiAuditFailures.Add(_hud.GetPathTo(node) + " " + message);
    }

    private sealed class AuditCounters
    {
        public int Controls;
        public int Buttons;
        public int Textures;
        public int StyleBoxes;
        public int Shadows;
        public int Strokes;
        public readonly HashSet<ulong> StyleBoxIds = new();
    }
}
