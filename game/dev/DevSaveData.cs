using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Funfun.Sim;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev 假模拟器的存档结构。这里只服务联调：字段按 id 保存，不复制正式模拟层的编码格式。
/// 顶层信封包含 schemaVersion / checksum / body；checksum 覆盖 body 的原始 JSON 文本。
/// </summary>
public sealed class DevSaveBody
{
    public long Tick { get; set; }

    public long Seq { get; set; }

    public long Gold { get; set; }

    public int Speed { get; set; } = 1;

    public int NextVisitorIndex { get; set; } = 1;

    public long NextVisitorSpawnTick { get; set; }

    public DevWeatherSave Weather { get; set; }

    public List<DevTileSave> Tiles { get; set; } = new();

    public List<DevBuildingSave> Buildings { get; set; } = new();

    public List<DevPlotSave> Plots { get; set; } = new();

    /// <summary>待售土地的购买/清障状态；旧档缺该字段时按全部未购、未清障处理。</summary>
    public List<DevLandSave> Lands { get; set; } = new();

    public List<DevAnimalSave> Animals { get; set; } = new();

    public List<DevBarnSave> Barn { get; set; } = new();

    /// <summary>道具持有数；只写 Units &gt; 0 的条目。</summary>
    public List<DevItemSave> Items { get; set; } = new();

    public List<DevWorkerSave> Workers { get; set; } = new();

    public List<DevVisitorSave> Visitors { get; set; } = new();

    public List<DevJobSave> Jobs { get; set; } = new();

    /// <summary>采集点剩余次数与再生 tick；旧档缺该字段时按内容表满次数重建。</summary>
    public List<DevGatherNodeSave> Gathering { get; set; } = new();

    /// <summary>已购买车辆；旧档缺该字段时按无车处理。</summary>
    public List<DevVehicleSave> Vehicles { get; set; } = new();

    public List<DevRequestSave> Requests { get; set; } = new();

    public List<DevSkillSave> Skills { get; set; } = new();

    /// <summary>已解锁执照 id；开局默认执照由内容表重新推导，不必重复写。</summary>
    public List<string> Licenses { get; set; } = new();

    /// <summary>已完成研究 id；旧档缺该字段时按全部未完成处理。</summary>
    public List<string> Research { get; set; } = new();

    /// <summary>已开放场所 id；旧档缺该字段时按全部未开放处理。</summary>
    public List<string> Places { get; set; } = new();

    /// <summary>已入股投资；旧档缺该字段时按全部未入股处理。</summary>
    public List<DevInvestmentSave> Investments { get; set; } = new();

    /// <summary>已发现观光点；旧档缺该字段时按全部未发现处理。</summary>
    public List<DevTourSave> Tours { get; set; } = new();

    /// <summary>评鉴状态；旧档缺该字段时按「本月未参与」处理。</summary>
    public List<DevContestSave> Contests { get; set; } = new();

    /// <summary>已上架剧情；旧档缺该字段时按当前月份补上到期剧情。</summary>
    public List<DevStorySave> Stories { get; set; } = new();

    /// <summary>当前顾客订单；旧档缺该字段时恢复为「没有订单」。</summary>
    public DevDeliverySave Delivery { get; set; }

    public DevSkillShopSave SkillShop { get; set; }

    public List<DevSkillOfferSave> SkillOffers { get; set; } = new();

    public List<DevBibleSave> Bibles { get; set; } = new();

    /// <summary>事件日志；按 Seq 升序写出。</summary>
    public List<DevLogSave> Logs { get; set; } = new();

    /// <summary>日志全局序号游标；读档后从这里继续自增。</summary>
    public long NextLogSeq { get; set; }
}

/// <summary>事件日志存档：模板句柄 + 写入日 + 全局序号 + 数值占位。</summary>
public sealed class DevLogSave
{
    public int LogHandle { get; set; }

    public long DayIndex { get; set; }

    public long Seq { get; set; }

    public long Value { get; set; }
}

/// <summary>图鉴存档：只写已发现条目；<see cref="Count"/> &gt; 0 即已发现。</summary>
public sealed class DevBibleSave
{
    public string Id { get; set; } = string.Empty;

    public int Count { get; set; }
}

public sealed class DevSkillSave
{
    public string Id { get; set; } = string.Empty;

    public long AcquiredTick { get; set; }
}

/// <summary>观光点存档：只写已发现的条目，阶段 / 次数 / 最佳评分 / 最近执行月一并恢复。</summary>
public sealed class DevTourSave
{
    public string Id { get; set; } = string.Empty;

    public int Phase { get; set; } = 1;

    public int ExecNum { get; set; }

    public int BestScore { get; set; }

    public int LastExecMonth { get; set; } = -1;
}

/// <summary>评鉴存档：阶段、报名 tick 与本月评分结果一并恢复。</summary>
public sealed class DevContestSave
{
    public string Id { get; set; } = string.Empty;

    public int Phase { get; set; } = 1;

    public int LastMonthIndex { get; set; }

    public long EnteredTick { get; set; }

    public int Score { get; set; }

    public int Quality { get; set; }

    public long PrizeGold { get; set; }

    public int Rank { get; set; }

    public int RivalCount { get; set; }

    public bool Won { get; set; }
}

/// <summary>剧情存档：节点下标与最近一次选择一并恢复；只有已上架的剧情才写入。</summary>
public sealed class DevStorySave
{
    public string Id { get; set; } = string.Empty;

    public bool Resolved { get; set; }

    public int NodeIndex { get; set; }

    public int ChoiceIndex { get; set; } = -1;
}

/// <summary>顾客订单存档：按内容 id 保存，阶段与已付金币原样恢复。</summary>
public sealed class DevDeliverySave
{
    public string CustomerId { get; set; } = string.Empty;

    public long DayIndex { get; set; } = -1;

    public int Phase { get; set; }

    public int Required { get; set; }

    public long PaidGold { get; set; }
}

/// <summary>投资存档：只写已入股的条目，份额与结清月份按运行时恢复。</summary>
public sealed class DevInvestmentSave
{
    public string Id { get; set; } = string.Empty;

    public int Shares { get; set; }

    public int LastPaidMonth { get; set; } = -1;
}

public sealed class DevSkillShopSave
{
    public long NextRefreshTick { get; set; }

    public long RefreshCount { get; set; }
}

public sealed class DevSkillOfferSave
{
    public int Slot { get; set; }

    public string SkillId { get; set; } = string.Empty;

    public long Price { get; set; }

    public bool Sold { get; set; }
}

public sealed class DevRequestSave
{
    public string Id { get; set; } = string.Empty;

    public int Phase { get; set; }

    public long AcceptedTick { get; set; }

    public long DeadlineTick { get; set; }

    public List<DevRequestRequirementSave> Requirements { get; set; } = new();
}

public sealed class DevRequestRequirementSave
{
    public string CropId { get; set; } = string.Empty;

    public int Delivered { get; set; }
}

public sealed class DevWeatherSave
{
    public long LastWeekIndex { get; set; }

    public string WeatherId { get; set; } = string.Empty;

    public string DisasterWeatherId { get; set; }

    public long LastDisasterWeek { get; set; }

    public int LastDisasterKills { get; set; }
}

public sealed class DevTileSave
{
    public int X { get; set; }

    public int Y { get; set; }

    public int Kind { get; set; }

    public bool Blocked { get; set; }
}

public sealed class DevBuildingSave
{
    public string BuildingId { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }
}

public sealed class DevLandSave
{
    public string Id { get; set; } = string.Empty;

    public bool Purchased { get; set; }

    public bool ObstacleCleared { get; set; }
}

public sealed class DevPlotSave
{
    public int X { get; set; }

    public int Y { get; set; }

    public bool Fallowed { get; set; }

    public int FertilityBp { get; set; }

    public int LargeBlockPercent { get; set; }

    public long TilledTick { get; set; }

    /// <summary>种植计划作物 id；未启用计划时为空。</summary>
    public string PlanCropId { get; set; } = string.Empty;

    /// <summary>种植计划是否启用。</summary>
    public bool PlanEnabled { get; set; }

    /// <summary>指定工人在存档 Workers 列表里的下标；-1 表示不限定。</summary>
    public int PreferredWorkerIndex { get; set; } = -1;

    public DevCropSave Crop { get; set; }
}

public sealed class DevCropSave
{
    public string CropId { get; set; } = string.Empty;

    public long PlantedTick { get; set; }

    public int Stage { get; set; }

    public long StageProgress { get; set; }

    public bool Mature { get; set; }

    public int Harvests { get; set; }

    public int Water { get; set; }

    public int DryTicks { get; set; }

    public int FloodTicks { get; set; }

    public long WateredFromTick { get; set; }

    public long WateredUntilTick { get; set; }

    public int BonusPrice { get; set; }

    public int BonusPriceAge { get; set; }

    public int BonusQuantity { get; set; }

    public int BonusQuantityAge { get; set; }
}

public sealed class DevAnimalSave
{
    public string AnimalId { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public int FeedCycles { get; set; }

    public long MatureTick { get; set; }

    public long NextProduceTick { get; set; }
}

public sealed class DevItemSave
{
    public string Id { get; set; } = string.Empty;

    public int Units { get; set; }
}

public sealed class DevBarnSave
{
    public string CropId { get; set; } = string.Empty;

    public int Units { get; set; }

    public int Quality { get; set; }

    public int PriceBonus { get; set; }
}

public sealed class DevWorkerSave
{
    public int WorkerHandle { get; set; }

    public int Power { get; set; }

    public int Brain { get; set; }

    public int Satisfaction { get; set; }

    public int Stamina { get; set; }

    public int StaminaMax { get; set; }

    public int Activity { get; set; }

    public int? PlotX { get; set; }

    public int? PlotY { get; set; }

    public int Task { get; set; }

    public long WorkDone { get; set; }

    public long WorkRequired { get; set; }

    public int StaminaCounter { get; set; }

    public int GridX { get; set; }

    public int GridY { get; set; }

    public long LastLunchDay { get; set; }

    public int LunchHandle { get; set; }

    public int EquipmentHandle { get; set; }

    public int WorkBonusBp { get; set; }

    public int PathIndex { get; set; }

    public int TicksInPhase { get; set; }

    public string Phase { get; set; } = "move";

    public long NextMoveTick { get; set; }

    public int LunchDay { get; set; }

    public int LastCellX { get; set; }

    public int LastCellY { get; set; }

    public List<DevCellSave> Path { get; set; } = new();
}

public sealed class DevVisitorSave
{
    public int VisitorIndex { get; set; }

    public long ArrivedTick { get; set; }

    public long LeaveTick { get; set; }

    public long SpentGold { get; set; }

    public string GoodsCropId { get; set; }

    public int GoodsUnits { get; set; }

    public int GridX { get; set; }

    public int GridY { get; set; }

    public int QueueIndex { get; set; }

    public int Satisfaction { get; set; }

    public int PathIndex { get; set; }

    public long NextMoveTick { get; set; }

    public List<DevCellSave> Path { get; set; } = new();
}

public sealed class DevJobSave
{
    public string RecipeId { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public long StartTick { get; set; }

    public long EndTick { get; set; }

    public bool Done { get; set; }

    public int Quality { get; set; }
}

/// <summary>采集点存档：按内容 id 保存剩余次数与再生 tick。</summary>
public sealed class DevGatherNodeSave
{
    public string NodeId { get; set; } = string.Empty;

    public int Remaining { get; set; }

    public long RegrowTick { get; set; }
}

/// <summary>车辆存档：按内容 id 保存等级、位置与载货状态。</summary>
public sealed class DevVehicleSave
{
    public string VehicleId { get; set; } = string.Empty;

    public int Level { get; set; } = 1;

    public int Phase { get; set; }

    public int GridX { get; set; } = -1;

    public int GridY { get; set; } = -1;

    public int HomeX { get; set; } = -1;

    public int HomeY { get; set; } = -1;

    public int TargetX { get; set; } = -1;

    public int TargetY { get; set; } = -1;

    public string CargoCropId { get; set; } = string.Empty;

    public int CargoUnits { get; set; }

    public int CargoQuality { get; set; }

    public int CargoPriceBonus { get; set; }

    public int MoveCreditBp { get; set; }
}

public sealed class DevCellSave
{
    public DevCellSave()
    {
    }

    public DevCellSave(int x, int y)
    {
        X = x;
        Y = y;
    }

    public int X { get; set; }

    public int Y { get; set; }
}

/// <summary>dev 存档编解码：写带版本头与 SHA-256 校验和的 JSON，读时先校验再反序列化。</summary>
public static class DevSaveCodec
{
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static string Write(DevSaveBody body)
    {
        byte[] bodyBytes = JsonSerializer.SerializeToUtf8Bytes(body, Options);
        string checksum = Checksum(bodyBytes);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", SchemaVersion);
            writer.WriteString("checksum", checksum);
            writer.WritePropertyName("body");
            using (JsonDocument document = JsonDocument.Parse(bodyBytes))
            {
                document.RootElement.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static DevSaveReadResult Read(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out JsonElement versionElement)
                || versionElement.ValueKind != JsonValueKind.Number
                || !versionElement.TryGetInt32(out int version))
            {
                return DevSaveReadResult.Fail(SaveError.Malformed, "存档缺少合法的 schemaVersion。");
            }

            if (version > SchemaVersion)
            {
                return DevSaveReadResult.Fail(
                    SaveError.SchemaTooNew,
                    "存档版本 " + version + " 高于当前支持的 " + SchemaVersion + "。");
            }

            if (version != SchemaVersion)
            {
                return DevSaveReadResult.Fail(SaveError.Malformed, "不支持的存档版本 " + version + "。");
            }

            if (!root.TryGetProperty("checksum", out JsonElement checksumElement)
                || checksumElement.ValueKind != JsonValueKind.String)
            {
                return DevSaveReadResult.Fail(SaveError.Malformed, "存档缺少校验和。");
            }

            if (!root.TryGetProperty("body", out JsonElement bodyElement)
                || bodyElement.ValueKind != JsonValueKind.Object)
            {
                return DevSaveReadResult.Fail(SaveError.Malformed, "存档缺少 body。");
            }

            string rawBody = bodyElement.GetRawText();
            string actual = Checksum(Encoding.UTF8.GetBytes(rawBody));
            string expected = checksumElement.GetString() ?? string.Empty;
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                return DevSaveReadResult.Fail(SaveError.ChecksumMismatch, "存档校验和不匹配。");
            }

            DevSaveBody body = JsonSerializer.Deserialize<DevSaveBody>(rawBody, Options);
            if (body is null)
            {
                return DevSaveReadResult.Fail(SaveError.Malformed, "存档 body 无法解析。");
            }

            return DevSaveReadResult.Ok(body);
        }
        catch (JsonException exception)
        {
            return DevSaveReadResult.Fail(SaveError.Malformed, "存档 JSON 无法解析：" + exception.Message);
        }
        catch (NotSupportedException exception)
        {
            return DevSaveReadResult.Fail(SaveError.Malformed, "存档字段类型不受支持：" + exception.Message);
        }
    }

    private static string Checksum(byte[] bytes)
    {
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

/// <summary>dev 存档解析结果；失败时不抛异常。</summary>
public sealed class DevSaveReadResult
{
    private DevSaveReadResult(DevSaveBody body, SaveError error, string message)
    {
        Body = body;
        Error = error;
        Message = message;
    }

    public DevSaveBody Body { get; }

    public SaveError Error { get; }

    public string Message { get; }

    public bool IsSuccess => Body is not null && Error == SaveError.None;

    public static DevSaveReadResult Ok(DevSaveBody body) => new(body, SaveError.None, string.Empty);

    public static DevSaveReadResult Fail(SaveError error, string message) => new(null, error, message);
}
