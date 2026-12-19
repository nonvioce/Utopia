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

    public const string AutoSlot = "slot_auto";

    public const int SlotCount = 3;

    /// <summary>手动存档槽位，顺序与系统面板三行一致。</summary>
    public static readonly IReadOnlyList<string> ManualSlots =
        new[] { "slot1", "slot2", "slot3" };

    /// <summary>全部宿主存档槽位；smoke 备份/恢复与控件遍历共用。</summary>
    public static readonly IReadOnlyList<string> AllSlots =
        new[] { "slot1", "slot2", "slot3", AutoSlot };

    private const int HostSchemaVersion = 1;

    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private ISimulationFactory? _factory;

    public void Bind(ISimulationFactory? factory) => _factory = factory;

    /// <summary>槽位 id 只允许手动三档与自动档，避免把任意字符串拼进文件路径。</summary>
    public static bool IsKnownSlot(string slot) =>
        slot == "slot1" || slot == "slot2" || slot == "slot3" || slot == AutoSlot;

    /// <summary>0 基索引转槽位 id；仅用于三行手动槽位。</summary>
    public static string SlotName(int index)
    {
        if (index < 0 || index >= SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return "slot" + (index + 1);
    }

    /// <summary>系统面板与飘字使用的中文槽位名。</summary>
    public static string SlotLabel(string slot) => slot switch
    {
        "slot1" => "槽位 1",
        "slot2" => "槽位 2",
        "slot3" => "槽位 3",
        AutoSlot => "自动存档",
        _ => "未知槽位",
    };

    public string SlotPath(string slot = DefaultSlot)
    {
        if (!IsKnownSlot(slot))
        {
            throw new ArgumentException("未知存档槽位：" + slot, nameof(slot));
        }

        return ProjectSettings.GlobalizePath("user://saves/" + slot + ".json");
    }

    public bool HasSave(string slot = DefaultSlot) =>
        IsKnownSlot(slot) && File.Exists(SlotPath(slot));

    /// <summary>任一存档槽（手动三档或自动档）存在文件即视为老档，用于跳过首次引导。</summary>
    public bool HasAnySave()
    {
        for (int i = 0; i < AllSlots.Count; i++)
        {
            if (HasSave(AllSlots[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>读取槽位元数据；文件不存在或损坏时返回 null。</summary>
    public SaveFileInfo? ReadInfo(string slot = DefaultSlot)
    {
        if (!IsKnownSlot(slot)
            || !TryReadHostFile(SlotPath(slot), out HostSaveFile? file, out _)
            || file is null)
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

    /// <summary>
    /// 系统面板显示用两行文案（保存时间 / 金币 + 游戏日期）；只读宿主元数据，
    /// 不解析模拟层存档。空档与损坏档都给出可读状态，不抛异常。
    /// </summary>
    public string DescribeSlot(string slot = DefaultSlot)
    {
        if (!IsKnownSlot(slot))
        {
            return "未知槽位\n空档";
        }

        string label = SlotLabel(slot);
        string path = SlotPath(slot);
        if (!File.Exists(path))
        {
            return label + "\n空档";
        }

        if (!TryReadHostFile(path, out HostSaveFile? file, out _) || file is null)
        {
            return label + "\n存档无法读取";
        }

        string savedAt = DateTimeOffset.FromUnixTimeMilliseconds(file.SavedAtUnixMs)
            .ToLocalTime()
            .ToString("MM-dd HH:mm");
        return label + " · 保存时间 " + savedAt
            + "\n金币 " + file.Gold + " · " + file.Date;
    }

    /// <summary>删除槽位文件；文件不存在或 IO 失败都返回 false，不抛异常。</summary>
    public bool Delete(string slot, out string error)
    {
        error = string.Empty;
        if (!IsKnownSlot(slot))
        {
            error = "未知存档槽位。";
            return false;
        }

        string path = SlotPath(slot);
        try
        {
            if (!File.Exists(path))
            {
                error = "存档文件不存在。";
                return false;
            }

            File.Delete(path);
            TryDelete(path + ".tmp");
            return true;
        }
        catch (Exception exception)
        {
            error = "删除存档失败：" + exception.Message;
            return false;
        }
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
        if (!IsKnownSlot(slot))
        {
            error = "未知存档槽位。";
            return false;
        }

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

        if (!IsKnownSlot(slot))
        {
            return Fail(SaveError.Malformed, "未知存档槽位。");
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

}
