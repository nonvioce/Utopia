using System;
using System.IO;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 演示 / 自测用的 mod 包生成器：在专用 modsRoot 下写 3 个包——
/// 1) 正常 gdscript；2) 非白名单类型 + 缺脚本；3) 非法清单（应被模拟层隔离）。
/// 只由 <c>--demo=mods</c> / <c>--smoke</c> 调用，不碰正常的 <c>user://mods</c>。
/// </summary>
internal static class ModDemoSeeder
{
    public static void Ensure(string godotRoot, string prefix)
    {
        string root = ProjectSettings.GlobalizePath(godotRoot);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);
        WriteGood(root, prefix + "_good");
        WriteTypes(root, prefix + "_types");
        WriteBadManifest(root, prefix + "_bad");
    }

    private static void WriteGood(string root, string id)
    {
        WritePackage(
            root,
            id,
            """
            {
              "id": "__ID__",
              "name": "Smoke Good Mod",
              "version": "1.0.0",
              "api_version": 1,
              "features": [
                {
                  "id": "hello",
                  "type": "gdscript",
                  "title": "Hello Feature",
                  "order": 10,
                  "script": "main.gd",
                  "config": { "hello": "world" }
                }
              ]
            }
            """.Replace("__ID__", id),
            """
            extends Node

            func _ready() -> void:
                var config := str(get_meta("mod_config_json", "{}"))
                var parsed = JSON.parse_string(config)
                set_meta("mod_feature_ready", true)
                set_meta("mod_feature_config_ok",
                    parsed is Dictionary and parsed.get("hello", "") == "world")
                print("[mod] feature ready: ", get_meta("mod_feature_id", ""), " cfg=", config)
            """);
    }

    private static void WriteTypes(string root, string id)
    {
        WritePackage(
            root,
            id,
            """
            {
              "id": "__ID__",
              "name": "Smoke Types Mod",
              "version": "1.0.0",
              "api_version": 1,
              "features": [
                {
                  "id": "native",
                  "type": "native",
                  "title": "Not Whitelisted",
                  "order": 20,
                  "script": "noop.gd"
                },
                {
                  "id": "missing",
                  "type": "gdscript",
                  "title": "Missing Script",
                  "order": 30,
                  "script": "missing.gd"
                }
              ]
            }
            """.Replace("__ID__", id),
            """
            extends Node
            """);
    }

    private static void WriteBadManifest(string root, string id)
    {
        string directory = Path.Combine(root, id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "mod.json"),
            "{ \"id\": \"" + id + "\", \"name\": \"Broken Manifest\",");
    }

    private static void WritePackage(
        string root,
        string id,
        string manifest,
        string script)
    {
        string directory = Path.Combine(root, id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "mod.json"), manifest);
        File.WriteAllText(Path.Combine(directory, "main.gd"), script);
        // types 包的两个 feature 共用这个文件；native 被跳过，missing 指向不存在的文件。
        File.WriteAllText(Path.Combine(directory, "noop.gd"), "extends Node\n");
    }
}
