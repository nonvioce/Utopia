using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 表现层的 mod 功能入口：只读 <see cref="IContent.Mods"/> 的 features，
/// 按白名单类型加载包内 GDScript 并挂到 <c>Scripts</c> 节点。
/// 单个功能失败只隔离它自己；不做沙箱，不执行 C# / 原生库 / 声明式系统。
/// </summary>
public partial class ModFeatureHost : Node
{
    /// <summary>当前唯一允许的 feature 类型（大小写不敏感）。</summary>
    public const string GdScriptFeatureType = "gdscript";

    /// <summary>脚本实例挂载成功后由脚本自己写回的 meta，供自测/面板识别。</summary>
    public const string ReadyMeta = "mod_feature_ready";

    /// <summary>一次扫描完成；参数为 mod 数、功能数、成功加载数。</summary>
    [Signal]
    public delegate void ScanCompletedEventHandler(int mods, int features, int loaded);

    /// <summary>一条功能处理结果；Status 取 已加载 / 跳过 / 失败 / 隔离。</summary>
    public sealed record ModEntry(
        string ModId,
        string FeatureId,
        string Type,
        string Status,
        string Message);

    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        GdScriptFeatureType,
    };

    private readonly List<ModEntry> _entries = new();
    private readonly List<Node> _scriptNodes = new();
    private Node _scripts = null!;
    private string _signature = string.Empty;
    private string _modsRootFs = string.Empty;
    private string _modsRootGodot = string.Empty;

    /// <summary>最近一次 Bind 的 mod 清单（按契约加载顺序）。</summary>
    public IReadOnlyList<ModInfo> Mods { get; private set; } = Array.Empty<ModInfo>();

    /// <summary>逐功能处理结果，含模拟层隔离日志。</summary>
    public IReadOnlyList<ModEntry> Entries => _entries;

    /// <summary>模拟层返回的 ModLog（清单隔离、合并提示）。</summary>
    public IReadOnlyList<string> ScanLog { get; private set; } = Array.Empty<string>();

    public int ModCount => Mods.Count;

    public int FeatureCount { get; private set; }

    public int LoadedCount { get; private set; }

    public int SkippedCount { get; private set; }

    public int FailedCount { get; private set; }

    /// <summary>已挂到场景树的脚本节点数。</summary>
    public int ScriptNodeCount => _scriptNodes.Count;

    public Node ScriptNodeAt(int index) => _scriptNodes[index];

    /// <summary>当前使用的 Godot 路径形式 modsRoot（如 <c>user://mods</c>）。</summary>
    public string ModsRootGodot => _modsRootGodot;

    public override void _Ready()
    {
        _scripts = GetNode<Node>("Scripts");
    }

    /// <summary>
    /// 读取内容里的 mod 清单并加载白名单脚本。同一内容重复调用是幂等的：
    /// 读档只会重绑模拟实例，不会把脚本再实例化一遍。
    /// </summary>
    public void Bind(
        IContent content,
        string modsRootFs,
        string modsRootGodot,
        IReadOnlyList<string> scanLog)
    {
        if (content is null)
        {
            throw new ArgumentNullException(nameof(content));
        }

        string signature = BuildSignature(content, modsRootFs);
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;
        _modsRootFs = Path.GetFullPath(modsRootFs);
        _modsRootGodot = modsRootGodot ?? string.Empty;
        Mods = content.Mods;
        ScanLog = scanLog ?? Array.Empty<string>();
        FeatureCount = 0;
        LoadedCount = 0;
        SkippedCount = 0;
        FailedCount = 0;
        ClearEntriesAndScripts();

        foreach (string line in ScanLog)
        {
            _entries.Add(new ModEntry(string.Empty, string.Empty, string.Empty, "隔离", line));
            GD.PushWarning("[mod] " + line);
        }

        for (int modIndex = 0; modIndex < Mods.Count; modIndex++)
        {
            ModInfo mod = Mods[modIndex];
            List<ModFeatureInfo> features = SortedFeatures(mod);
            for (int featureIndex = 0; featureIndex < features.Count; featureIndex++)
            {
                FeatureCount++;
                ModFeatureInfo feature = features[featureIndex];
                if (!AllowedTypes.Contains(feature.Type))
                {
                    SkippedCount++;
                    AddEntry(mod, feature, "跳过",
                        "类型不在白名单（允许：" + GdScriptFeatureType + "）");
                    continue;
                }

                if (TryLoad(mod, feature, out Node? node, out string error))
                {
                    LoadedCount++;
                    _scriptNodes.Add(node!);
                    AddEntry(mod, feature, "已加载", "已挂到 Mods/Scripts");
                    GD.Print("[mod] loaded " + mod.Id + ":" + feature.FeatureId
                        + " (" + feature.ScriptPath + ")");
                }
                else
                {
                    FailedCount++;
                    AddEntry(mod, feature, "失败", error);
                    GD.PushWarning("[mod] failed " + mod.Id + ":" + feature.FeatureId
                        + " - " + error);
                }
            }
        }

        GD.Print("[mod] scan mods=" + ModCount + " features=" + FeatureCount
            + " loaded=" + LoadedCount + " skipped=" + SkippedCount
            + " failed=" + FailedCount);
        EmitSignal(SignalName.ScanCompleted, ModCount, FeatureCount, LoadedCount);
    }

    /// <summary>按 order、feature id 排序，保证同一 mod 内的加载顺序稳定。</summary>
    private static List<ModFeatureInfo> SortedFeatures(ModInfo mod)
    {
        var features = new List<ModFeatureInfo>(mod.Features);
        features.Sort((left, right) =>
        {
            int order = left.Order.CompareTo(right.Order);
            return order != 0
                ? order
                : string.CompareOrdinal(left.FeatureId, right.FeatureId);
        });
        return features;
    }

    private static string BuildSignature(IContent content, string modsRootFs)
    {
        var builder = new StringBuilder();
        builder.Append(content.Fingerprint.ToString()).Append('|').Append(modsRootFs);
        for (int i = 0; i < content.Mods.Count; i++)
        {
            ModInfo mod = content.Mods[i];
            builder.Append('|').Append(mod.Id).Append(':').Append(mod.PackageDirectory)
                .Append(':').Append(mod.Features.Count);
            for (int featureIndex = 0; featureIndex < mod.Features.Count; featureIndex++)
            {
                ModFeatureInfo feature = mod.Features[featureIndex];
                builder.Append(',').Append(feature.FeatureId)
                    .Append(',').Append(feature.Type)
                    .Append(',').Append(feature.ScriptPath);
            }
        }

        return builder.ToString();
    }

    private void AddEntry(ModInfo mod, ModFeatureInfo feature, string status, string message)
    {
        _entries.Add(new ModEntry(
            mod.Id,
            feature.FeatureId,
            feature.Type,
            status,
            message));
    }

    private void ClearEntriesAndScripts()
    {
        _entries.Clear();
        foreach (Node node in _scripts.GetChildren())
        {
            _scripts.RemoveChild(node);
            node.QueueFree();
        }

        _scriptNodes.Clear();
    }

    private bool TryLoad(
        ModInfo mod,
        ModFeatureInfo feature,
        out Node? node,
        out string error)
    {
        node = null;
        string? godotPath = ResolveScriptPath(mod, feature, out error);
        if (godotPath is null)
        {
            return false;
        }

        if (!godotPath.EndsWith(".gd", StringComparison.OrdinalIgnoreCase))
        {
            error = "白名单脚本必须是 .gd";
            return false;
        }

        if (!Godot.FileAccess.FileExists(godotPath))
        {
            error = "脚本不存在：" + feature.ScriptPath;
            return false;
        }

        Script? script;
        try
        {
            script = ResourceLoader.Load<Script>(godotPath);
        }
        catch (Exception exception)
        {
            error = "加载脚本失败：" + exception.Message;
            return false;
        }

        if (script is not GDScript gdScript)
        {
            error = "资源不是 GDScript：" + feature.ScriptPath;
            return false;
        }

        if (!gdScript.CanInstantiate())
        {
            error = "脚本不可实例化：" + feature.ScriptPath;
            return false;
        }

        Node? instance;
        try
        {
            Variant created = gdScript.New();
            instance = created.As<Node>();
        }
        catch (Exception exception)
        {
            error = "实例化脚本失败：" + exception.Message;
            return false;
        }

        if (instance is null)
        {
            error = "脚本实例不是 Node：" + feature.ScriptPath;
            return false;
        }

        instance.Name = SafeNodeName(mod.Id + "_" + feature.FeatureId);
        instance.SetMeta("mod_id", mod.Id);
        instance.SetMeta("mod_feature_id", feature.FeatureId);
        instance.SetMeta("mod_feature_type", feature.Type);
        instance.SetMeta("mod_script_path", feature.ScriptPath);
        instance.SetMeta("mod_config_json", feature.ConfigJson);
        try
        {
            _scripts.AddChild(instance);
        }
        catch (Exception exception)
        {
            error = "挂载脚本失败：" + exception.Message;
            instance.QueueFree();
            return false;
        }

        node = instance;
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// 把包内相对脚本路径解析成 Godot 可加载的路径；拒绝空路径、绝对路径与越界路径。
    /// </summary>
    private string? ResolveScriptPath(
        ModInfo mod,
        ModFeatureInfo feature,
        out string error)
    {
        if (string.IsNullOrWhiteSpace(feature.ScriptPath))
        {
            error = "脚本路径为空";
            return null;
        }

        if (Path.IsPathRooted(feature.ScriptPath))
        {
            error = "脚本路径必须是包内相对路径";
            return null;
        }

        string packageRoot = Path.GetFullPath(mod.PackageDirectory);
        string fullPath = Path.GetFullPath(Path.Combine(packageRoot, feature.ScriptPath));
        string packagePrefix = packageRoot.TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(packagePrefix, StringComparison.Ordinal))
        {
            error = "脚本路径越出 mod 包目录";
            return null;
        }

        string rootPrefix = _modsRootFs.TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.Ordinal))
        {
            error = "mod 包目录不在 modsRoot 内";
            return null;
        }

        string relative = Path.GetRelativePath(_modsRootFs, fullPath).Replace('\\', '/');
        error = string.Empty;
        return _modsRootGodot.TrimEnd('/') + "/" + relative;
    }

    private static string SafeNodeName(string raw)
    {
        var builder = new StringBuilder(raw.Length);
        foreach (char value in raw)
        {
            builder.Append(char.IsLetterOrDigit(value) || value == '_' ? value : '_');
        }

        return builder.Length == 0 ? "ModFeature" : builder.ToString();
    }
}
