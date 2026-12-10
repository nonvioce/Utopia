namespace Funfun.Sim.Content;

/// <summary>
/// 一条内容问题。基础内容的问题会让加载失败；mod 的问题只记入日志。
/// </summary>
/// <param name="Source">问题来源：文件路径、mod id 或表名。</param>
/// <param name="Code">稳定的机器可读代码（<c>missing_file</c>、<c>invalid_json</c>、<c>invalid_value</c>、<c>duplicate_id</c>、<c>unresolved_reference</c> 等）。</param>
/// <param name="Message">面向开发者的诊断文本，不面向玩家。</param>
public sealed record ContentIssue(string Source, string Code, string Message);

/// <summary>
/// 内容指纹：全部内容表 id 与内容格式版本的整体哈希，用于判断存档与内容是否配套。
/// </summary>
public readonly struct ContentFingerprint : IEquatable<ContentFingerprint>
{
    /// <summary>构造指纹。</summary>
    public ContentFingerprint(ulong hash, int tableCount, int rowCount)
    {
        Hash = hash;
        TableCount = tableCount;
        RowCount = rowCount;
    }

    /// <summary>全部表 id 依序拼接后的 FNV-1a 64 哈希。</summary>
    public ulong Hash { get; }

    /// <summary>参与指纹的表数量。</summary>
    public int TableCount { get; }

    /// <summary>参与指纹的行总数。</summary>
    public int RowCount { get; }

    /// <inheritdoc />
    public bool Equals(ContentFingerprint other) => Hash == other.Hash;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ContentFingerprint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Hash.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => Hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>相等比较。</summary>
    public static bool operator ==(ContentFingerprint left, ContentFingerprint right) => left.Equals(right);

    /// <summary>不等比较。</summary>
    public static bool operator !=(ContentFingerprint left, ContentFingerprint right) => !left.Equals(right);
}

/// <summary>
/// 一张内容表。句柄 = 表内按 id 序数排序后的下标；同一份内容在任何机器上句柄都相同。
/// </summary>
/// <typeparam name="T">行定义类型。</typeparam>
public interface IContentTable<T>
{
    /// <summary>行数。</summary>
    int Count { get; }

    /// <summary>按句柄取行；越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    T this[int handle] { get; }

    /// <summary>句柄是否在表内。</summary>
    bool Contains(int handle);

    /// <summary>按 id 查句柄；找不到时 handle 为 -1。id 比较区分大小写。</summary>
    bool TryGetHandle(string id, out int handle);

    /// <summary>按 id 查行与句柄；找不到时 definition 为 null、handle 为 -1。</summary>
    bool TryGet(string id, out T? definition, out int handle);
}

/// <summary>加载内容的参数。</summary>
public sealed class ContentLoadOptions
{
    /// <summary>构造参数。</summary>
    public ContentLoadOptions(string dataRoot, string? modsRoot = null)
    {
        DataRoot = dataRoot;
        ModsRoot = modsRoot;
    }

    /// <summary>基础内容根目录（含 <c>constants.json</c>、<c>crops.json</c> 等）。</summary>
    public string DataRoot { get; }

    /// <summary>mod 根目录；为 null 或目录不存在时不加载任何 mod。</summary>
    public string? ModsRoot { get; }
}

/// <summary>内容加载结果。</summary>
public sealed class ContentLoadResult
{
    /// <summary>构造结果。</summary>
    public ContentLoadResult(
        IContent? content,
        IReadOnlyList<ContentIssue> issues,
        IReadOnlyList<string> modLog)
    {
        Content = content;
        Issues = issues;
        ModLog = modLog;
    }

    /// <summary>加载成功时的内容；失败时为 null。</summary>
    public IContent? Content { get; }

    /// <summary>是否加载成功。</summary>
    public bool IsSuccess => Content is not null;

    /// <summary>导致加载失败的问题列表（成功时为空）。</summary>
    public IReadOnlyList<ContentIssue> Issues { get; }

    /// <summary>mod 扫描、隔离与合并的日志（按发生顺序）。</summary>
    public IReadOnlyList<string> ModLog { get; }
}
