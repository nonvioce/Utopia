using Funfun.Sim;
using Funfun.Sim.Content;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 入口：在内存里构造内容并创建假模拟实例。</summary>
public sealed class DevSimulationFactory : ISimulationFactory
{
    private IContent _content;

    public SimApiVersion ApiVersion => SimApiVersion.Current;

    public ContentLoadResult LoadContent(ContentLoadOptions options)
    {
        _content = new DevContent();
        return new ContentLoadResult(_content, Array.Empty<ContentIssue>(), Array.Empty<string>());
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

        DevContent dev = content as DevContent ?? new DevContent();
        return new DevSimulation(dev, options.StartRealUnixMs);
    }

    public SimulationLoadResult Load(IContent content, string save, long realNowUnixMs)
    {
        return new SimulationLoadResult(
            null,
            SaveError.Malformed,
            "dev 假模拟器不支持读档。",
            Array.Empty<string>(),
            default);
    }
}
