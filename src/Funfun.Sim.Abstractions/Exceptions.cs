using Funfun.Sim.Content;

namespace Funfun.Sim;

/// <summary>模拟层所有异常的基类。预期内的失败（命令被拒绝、读档失败）不抛异常，用结果类型表达。</summary>
public class SimException : Exception
{
    /// <summary>构造异常。</summary>
    public SimException(string message) : base(message)
    {
    }

    /// <summary>构造带内部异常的异常。</summary>
    public SimException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>
/// 世界查询被误用：读取了实体没有的组件、实体已销毁、组件类型不是约定的 struct 等。
/// 属于编程错误，不是游戏规则里的失败。
/// </summary>
public sealed class WorldException : SimException
{
    /// <summary>构造异常。</summary>
    public WorldException(string message) : base(message)
    {
    }
}

/// <summary>内容表未通过运行期校验（例如创建新档时发现内容自相矛盾）。</summary>
public sealed class ContentException : SimException
{
    /// <summary>构造异常。</summary>
    public ContentException(IReadOnlyList<ContentIssue> issues)
        : base(Describe(issues))
    {
        Issues = issues;
    }

    /// <summary>导致失败的全部内容问题。</summary>
    public IReadOnlyList<ContentIssue> Issues { get; }

    private static string Describe(IReadOnlyList<ContentIssue> issues)
    {
        if (issues.Count == 0)
        {
            return "内容无效。";
        }

        var parts = new string[issues.Count];
        for (int i = 0; i < issues.Count; i++)
        {
            parts[i] = issues[i].ToString();
        }

        return string.Join("; ", parts);
    }
}

/// <summary>存档编码或解码失败。<see cref="ISimulationFactory.Load"/> 捕获它并转成 <see cref="SimulationLoadResult"/>。</summary>
public sealed class SaveException : SimException
{
    /// <summary>构造异常。</summary>
    public SaveException(SaveError error, string message) : base(message)
    {
        Error = error;
    }

    /// <summary>失败类别。</summary>
    public SaveError Error { get; }
}

/// <summary>读档失败的原因。</summary>
public enum SaveError
{
    /// <summary>没有错误。</summary>
    None = 0,

    /// <summary>存档文本不是合法的存档（JSON 无法解析、缺少必需段、字段类型不对）。</summary>
    Malformed = 1,

    /// <summary>校验和不匹配（存档被截断或改动）。</summary>
    ChecksumMismatch = 2,

    /// <summary>存档的格式版本比当前模拟层新。</summary>
    SchemaTooNew = 3,

    /// <summary>存档引用的内容与当前内容表不兼容（内容格式版本不同，或必需的 id 在表里不存在）。</summary>
    IncompatibleContent = 4,
}
