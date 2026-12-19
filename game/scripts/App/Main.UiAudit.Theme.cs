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
