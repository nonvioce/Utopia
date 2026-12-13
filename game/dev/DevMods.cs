using System.Text.Json;
using Funfun.Sim.Content;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的 mod 清单扫描器：只实现 docs/06 §5.10 的最小子集。
/// 正式模拟层尚未交付，本类只负责让表现层拿到 Content.Mods 与隔离日志；
/// 依赖求解、load_after 拓扑、ECS 交叉引用与补丁校验都不在这里。
/// </summary>
internal static class DevModScanner
{
    /// <summary>扫描 modsRoot 的下一级包目录；返回按目录名序数处理的已加载 mod 与日志。</summary>
    public static (IReadOnlyList<ModInfo> Mods, IReadOnlyList<string> Log) Scan(string modsRoot)
    {
        var log = new List<string>();
        var mods = new List<ModInfo>();
        if (string.IsNullOrWhiteSpace(modsRoot) || !Directory.Exists(modsRoot))
        {
            return (mods, log);
        }

        string root = Path.GetFullPath(modsRoot);
        string[] directories = Directory.GetDirectories(root);
        Array.Sort(directories, StringComparer.Ordinal);

        var parsed = new List<(string DirectoryName, ModInfo Mod)>();
        foreach (string directory in directories)
        {
            string directoryName = Path.GetFileName(directory);
            string manifest = Path.Combine(directory, "mod.json");
            if (!File.Exists(manifest))
            {
                log.Add("跳过 " + directoryName + "：没有 mod.json");
                continue;
            }

            try
            {
                parsed.Add((directoryName, Parse(directory, manifest)));
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or JsonException
                or FormatException)
            {
                log.Add("隔离 " + directoryName + "：" + exception.Message);
            }
        }

        // 同名 mod id 的所有包一起隔离，不参与合并。
        var isolatedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in parsed.GroupBy(item => item.Mod.Id, StringComparer.Ordinal))
        {
            if (group.Count() <= 1)
            {
                continue;
            }

            isolatedIds.Add(group.Key);
            foreach (var item in group)
            {
                log.Add("隔离 " + item.DirectoryName + "：mod id 冲突 " + group.Key);
            }
        }

        foreach (var item in parsed)
        {
            if (!isolatedIds.Contains(item.Mod.Id))
            {
                mods.Add(item.Mod);
            }
        }

        return (mods, log);
    }

    private static ModInfo Parse(string directory, string manifest)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifest));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("清单根必须是对象");
        }

        string id = RequiredString(root, "id");
        string name = RequiredString(root, "name");
        string version = RequiredString(root, "version");
        int apiVersion = OptionalInt(root, "api_version", 1);
        if (apiVersion < 1)
        {
            throw new FormatException("api_version 必须 >= 1");
        }

        string defaultScript = OptionalString(root, "script", string.Empty);
        IReadOnlyList<string> depends = StringArray(root, "depends");
        IReadOnlyList<string> loadAfter = StringArray(root, "load_after");
        IReadOnlyList<ModFeatureInfo> features = ParseFeatures(root, id, defaultScript);
        return new ModInfo(
            id,
            Path.GetFullPath(directory),
            name,
            version,
            apiVersion,
            depends,
            loadAfter,
            features);
    }

    private static IReadOnlyList<ModFeatureInfo> ParseFeatures(
        JsonElement root,
        string modId,
        string defaultScript)
    {
        var features = new List<ModFeatureInfo>();
        if (!root.TryGetProperty("features", out JsonElement array))
        {
            return features;
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("features 必须是数组");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("features[] 必须是对象");
            }

            string featureId = RequiredString(item, "id");
            if (!ids.Add(featureId))
            {
                throw new FormatException("feature id 重复：" + featureId);
            }

            string type = RequiredString(item, "type");
            string title = OptionalString(item, "title", string.Empty);
            int order = OptionalInt(item, "order", 0);
            string script = OptionalString(item, "script", string.Empty);
            if (script.Length == 0)
            {
                script = defaultScript;
            }

            string configJson = item.TryGetProperty("config", out JsonElement config)
                ? config.GetRawText()
                : "{}";
            features.Add(new ModFeatureInfo(
                modId,
                featureId,
                type,
                title,
                order,
                script,
                configJson));
        }

        return features;
    }

    private static string RequiredString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("缺少字符串字段 " + property);
        }

        string text = value.GetString() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new FormatException("字段 " + property + " 不能为空");
        }

        return text;
    }

    private static string OptionalString(JsonElement element, string property, string fallback)
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.String)
        {
            return fallback;
        }

        return value.GetString() ?? fallback;
    }

    private static int OptionalInt(JsonElement element, string property, int fallback)
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out int number))
        {
            return fallback;
        }

        return number;
    }

    private static IReadOnlyList<string> StringArray(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var values = new List<string>();
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                values.Add(item.GetString() ?? string.Empty);
            }
        }

        return values;
    }
}
