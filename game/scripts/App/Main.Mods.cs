using System;
using System.Collections.Generic;
using Godot;

namespace Funfun.Game.App;

/// <summary>Main 的 mod 装配部分：选择 modsRoot、把内容清单交给 ModFeatureHost。</summary>
public partial class Main
{
    private const string ModsSmokeRoot = "user://mods_smoke";
    private const string ModsDemoRoot = "user://mods_demo";
    private const string ModsUserRoot = "user://mods";

    private ModFeatureHost _mods = null!;
    private string _modsRootFs = string.Empty;
    private string _modsRootGodot = string.Empty;
    private IReadOnlyList<string> _modLog = Array.Empty<string>();

    /// <summary>
    /// 正常启动扫描 user://mods；--smoke / --demo=mods 使用隔离目录并写入演示包；
    /// --stress 不传 modsRoot，保持压测基线。必须在创建模拟器前调用。
    /// </summary>
    private void SetupModsRoot()
    {
        if (_stressMode)
        {
            return;
        }

        if (HasUserArg("--smoke"))
        {
            _modsRootGodot = ModsSmokeRoot;
            ModDemoSeeder.Ensure(_modsRootGodot, "smoke");
        }
        else if (HasDemoArg("mods"))
        {
            _modsRootGodot = ModsDemoRoot;
            ModDemoSeeder.Ensure(_modsRootGodot, "demo");
        }
        else
        {
            _modsRootGodot = ModsUserRoot;
        }

        _modsRootFs = ProjectSettings.GlobalizePath(_modsRootGodot);
    }

    /// <summary>内容就绪后加载白名单脚本，并把结果交给 HUD 面板；无 mod 时仍是空操作。</summary>
    private void BindModFeatures()
    {
        if (_content is not null && _modsRootFs.Length > 0)
        {
            _mods.Bind(_content, _modsRootFs, _modsRootGodot, _modLog);
        }

        _hud.BindMods(_mods);
    }

    private static bool HasDemoArg(string demo)
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value == "--demo=" + demo)
            {
                return true;
            }
        }

        return false;
    }
}
