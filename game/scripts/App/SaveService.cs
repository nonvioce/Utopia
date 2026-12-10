using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

/// <summary>存档槽的展示元数据；不包含模拟层存档内部结构。</summary>
public sealed class SaveFileInfo
{
    public long SavedAtUnixMs { get; set; }

    public long Tick { get; set; }

    public long Gold { get; set; }

    public string Date { get; set; } = string.Empty;
}

/// <summary>
/// 存档文件 IO：模拟层只提供 <see cref="ISimulation.Save"/> 文本，本服务负责落盘、读盘与槽位元数据。
/// 文件先写 .tmp 再 rename，失败不会留下半截正式存档；内部不解析存档文本。
/// </summary>
public partial class SaveService : Node
{
    public const string DefaultSlot = "slot1";

    private const int HostSchemaVersion = 1;

    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private ISimulationFactory? _factory;

    public void Bind(ISimulationFactory? factory) => _factory = factory;

    public string SlotPath(string slot = DefaultSlot) =>
        ProjectSettings.GlobalizePath("user://saves/" + slot + ".json");

    public bool HasSave(string slot = DefaultSlot) => File.Exists(SlotPath(slot));

    /// <summary>读取槽位元数据；文件不存在或损坏时返回 null。</summary>
    public SaveFileInfo? ReadInfo(string slot = DefaultSlot)
    {
        if (!TryReadHostFile(SlotPath(slot), out HostSaveFile? file, out _) || file is null)
        {
            return null;
        }

        return new SaveFileInfo
        {
            SavedAtUnixMs = file.SavedAtUnixMs,
            Tick = file.Tick,
            Gold = file.Gold,
            Date = file.Date,
        };
    }

    /// <summary>系统面板显示用文案；只读宿主元数据，不解析模拟层存档。</summary>
    public string DescribeSlot(string slot = DefaultSlot)
    {
        string label = slot == DefaultSlot ? "槽位 1" : "槽位 " + slot;
        string path = SlotPath(slot);
        if (!File.Exists(path))
        {
            return label + "\n暂无存档";
        }

        if (!TryReadHostFile(path, out HostSaveFile? file, out string error) || file is null)
        {
            return label + "\n存档无法读取：" + error;
        }

        string savedAt = DateTimeOffset.FromUnixTimeMilliseconds(file.SavedAtUnixMs)
            .ToLocalTime()
            .ToString("yyyy-MM-dd HH:mm");
        return label
            + "\n保存时间 " + savedAt
            + "\ntick " + file.Tick + " · 金币 " + file.Gold
            + "\n" + file.Date;
    }

    /// <summary>保存当前实例到槽位；成功后返回槽位元数据。</summary>
    public bool Save(
        ISimulation simulation,
        out SaveFileInfo info,
        out string error,
        string slot = DefaultSlot)
    {
        info = new SaveFileInfo();
        error = string.Empty;

        try
        {
            string saveText = simulation.Save();
            if (string.IsNullOrWhiteSpace(saveText))
            {
                error = "模拟层返回了空存档。";
                return false;
            }

            long savedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var file = new HostSaveFile
            {
                HostVersion = HostSchemaVersion,
                SavedAtUnixMs = savedAt,
                Tick = simulation.Tick,
                Gold = ReadGold(simulation),
                Date = FormatGameDate(simulation.Date),
                Save = saveText,
            };

            string path = SlotPath(slot);
            WriteAtomic(path, JsonSerializer.Serialize(file, _json));

            info = new SaveFileInfo
            {
                SavedAtUnixMs = savedAt,
                Tick = file.Tick,
                Gold = file.Gold,
                Date = file.Date,
            };
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// 读取槽位并交给模拟层工厂解析。文件缺失/损坏与模拟层 <see cref="SaveError"/> 都通过结果返回，不抛异常。
    /// </summary>
    public SimulationLoadResult Load(
        IContent content,
        long realNowUnixMs,
        string slot = DefaultSlot)
    {
        if (content is null)
        {
            throw new ArgumentNullException(nameof(content));
        }

        if (_factory is null)
        {
            return Fail(SaveError.Malformed, "模拟层工厂未就绪。");
        }

        if (!TryReadHostFile(SlotPath(slot), out HostSaveFile? file, out string error) || file is null)
        {
            return Fail(SaveError.Malformed, error);
        }

        if (string.IsNullOrWhiteSpace(file.Save))
        {
            return Fail(SaveError.Malformed, "存档文件缺少模拟层文本。");
        }

        try
        {
            return _factory.Load(content, file.Save, realNowUnixMs);
        }
        catch (Exception exception)
        {
            return Fail(SaveError.Malformed, "读档失败：" + exception.Message);
        }
    }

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
