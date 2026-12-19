using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

/// <summary>存档服务：底层文件读写、原子落盘与槽位元数据读取。</summary>
public partial class SaveService : Node
{

    private static long ReadGold(ISimulation simulation)
    {
        return simulation.World.TryFirst<Wallet>(out EntityId wallet)
            ? simulation.World.Get<Wallet>(wallet).Gold
            : 0;
    }

    private static string FormatGameDate(Funfun.Sim.Time.GameDate date) =>
        $"Y{date.Year + 1} M{date.Month + 1} W{date.WeekOfMonth + 1} {date.Hour:00}:{date.Minute:00}";

    private static SimulationLoadResult Fail(SaveError error, string message)
    {
        return new SimulationLoadResult(
            null,
            error,
            message,
            Array.Empty<string>(),
            default);
    }

    private static void WriteAtomic(string path, string content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = path + ".tmp";
        try
        {
            using (var stream = new FileStream(
                temporary,
                FileMode.Create,
                System.IO.FileAccess.Write,
                System.IO.FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 清理临时文件失败不覆盖原始异常；正式存档从未被写入。
        }
    }

    private bool TryReadHostFile(string path, out HostSaveFile? file, out string error)
    {
        file = null;
        error = string.Empty;
        if (!File.Exists(path))
        {
            error = "存档文件不存在。";
            return false;
        }

        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            HostSaveFile? parsed = JsonSerializer.Deserialize<HostSaveFile>(text, _json);
            if (parsed is null || parsed.HostVersion <= 0)
            {
                error = "存档文件无法解析。";
                return false;
            }

            if (parsed.HostVersion > HostSchemaVersion)
            {
                error = "存档文件版本过新。";
                return false;
            }

            file = parsed;
            return true;
        }
        catch (Exception exception)
        {
            error = "读取存档文件失败：" + exception.Message;
            return false;
        }
    }

    private sealed class HostSaveFile
    {
        public int HostVersion { get; set; }

        public long SavedAtUnixMs { get; set; }

        public long Tick { get; set; }

        public long Gold { get; set; }

        public string Date { get; set; } = string.Empty;

        public string Save { get; set; } = string.Empty;
    }
}
