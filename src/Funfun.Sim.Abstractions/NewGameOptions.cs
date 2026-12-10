namespace Funfun.Sim;

/// <summary>创建新档的参数。</summary>
public sealed class NewGameOptions
{
    /// <summary>构造参数。</summary>
    /// <param name="startRealUnixMs">新档的真实时间锚点（Unix 毫秒，UTC）。</param>
    public NewGameOptions(long startRealUnixMs)
    {
        StartRealUnixMs = startRealUnixMs;
    }

    /// <summary>新档的真实时间锚点（Unix 毫秒，UTC）；之后由 <see cref="ISimulation.Update"/> 推进。</summary>
    public long StartRealUnixMs { get; init; }
}
