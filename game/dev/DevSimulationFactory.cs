using Funfun.Sim;
using Funfun.Sim.Content;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 入口：在内存里构造内容并创建假模拟实例。</summary>
public sealed class DevSimulationFactory : ISimulationFactory
{
    private readonly bool _stress;
    private readonly bool _emptyLists;
    private IContent _content;

    /// <param name="stress">true = 30×30 压测内容；默认普通 dev 内容。</param>
    /// <param name="emptyLists">true = 空态检查/截图专用空列表内容。</param>
    public DevSimulationFactory(bool stress = false, bool emptyLists = false)
    {
        _stress = stress;
        _emptyLists = emptyLists;
    }

    public SimApiVersion ApiVersion => SimApiVersion.Current;

    public ContentLoadResult LoadContent(ContentLoadOptions options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        // dev 扫描器只覆盖 docs/06 §5.10 的最小子集：非法清单与 id 冲突整包隔离。
        (IReadOnlyList<ModInfo> mods, IReadOnlyList<string> modLog) =
            DevModScanner.Scan(options.ModsRoot);
        _content = new DevContent(_stress, mods, _emptyLists);
        return new ContentLoadResult(_content, Array.Empty<ContentIssue>(), modLog);
    }

    public ISimulation CreateNew(IContent content, NewGameOptions options)
    {
        if (content is null)
        {
            throw new ArgumentNullException(nameof(content));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        DevContent dev = content as DevContent ?? new DevContent(_stress, Array.Empty<ModInfo>(), _emptyLists);
        return new DevSimulation(dev, options.StartRealUnixMs);
    }

    public SimulationLoadResult Load(IContent content, string save, long realNowUnixMs)
    {
        if (content is null)
        {
            throw new ArgumentNullException(nameof(content));
        }

        if (save is null)
        {
            throw new ArgumentNullException(nameof(save));
        }

        DevSaveReadResult parsed = DevSaveCodec.Read(save);
        if (!parsed.IsSuccess)
        {
            return Fail(parsed.Error, parsed.Message);
        }

        try
        {
            DevContent dev = content as DevContent ?? new DevContent(_stress, Array.Empty<ModInfo>(), _emptyLists);
            var simulation = new DevSimulation(dev, realNowUnixMs);
            SaveError error = simulation.ApplySave(parsed.Body!, realNowUnixMs, out string message);
            if (error != SaveError.None)
            {
                return Fail(error, message);
            }

            return new SimulationLoadResult(
                simulation,
                SaveError.None,
                string.Empty,
                Array.Empty<string>(),
                new TickAdvanceResult(0, 0, false, false, 0, 0));
        }
        catch (Exception exception)
        {
            return Fail(SaveError.Malformed, "dev 假模拟器读档失败：" + exception.Message);
        }
    }

    private static SimulationLoadResult Fail(SaveError error, string message)
    {
        return new SimulationLoadResult(
            null,
            error,
            message,
            Array.Empty<string>(),
            default);
    }
}
