using Funfun.Sim.Content;

namespace Funfun.Sim;

/// <summary>
/// 模拟层入口：加载内容、创建新档、读档。实现由 <c>Funfun.Sim</c> 程序集提供。
/// </summary>
/// <remarks>
/// 契约工程只声明接口；上层这样接入：
/// <code>
/// ISimulationFactory factory = new Funfun.Sim.SimulationFactory();
/// ContentLoadResult content = factory.LoadContent(new ContentLoadOptions(dataRoot, modsRoot));
/// ISimulation sim = factory.CreateNew(content.Content!, new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
/// </code>
/// </remarks>
public interface ISimulationFactory
{
    /// <summary>契约版本。</summary>
    SimApiVersion ApiVersion { get; }

    /// <summary>
    /// 从目录加载基础内容与 mod，校验并合并。基础内容无效时 <see cref="ContentLoadResult.IsSuccess"/> 为 false。
    /// </summary>
    /// <exception cref="ArgumentNullException">options 为 null。</exception>
    ContentLoadResult LoadContent(ContentLoadOptions options);

    /// <summary>按内容表创建新档。初始地块、钱包、初始道具、图鉴与各类状态实体全部由模拟层创建。</summary>
    /// <exception cref="ArgumentNullException">content 或 options 为 null。</exception>
    /// <exception cref="ContentException">内容表未通过运行期校验。</exception>
    ISimulation CreateNew(IContent content, NewGameOptions options);

    /// <summary>从存档文本读档；失败时返回 <see cref="SimulationLoadResult.IsSuccess"/> 为 false，不抛异常。</summary>
    /// <param name="content">读档使用的全部内容表。</param>
    /// <param name="save"><see cref="ISimulation.Save"/> 产生的文本。</param>
    /// <param name="realNowUnixMs">宿主当前真实时间（Unix 毫秒）。读档后立即按「存档时刻 → 现在」做一次追赶结算，结果见 <see cref="SimulationLoadResult.CatchUp"/>。</param>
    /// <exception cref="ArgumentNullException">content 或 save 为 null。</exception>
    SimulationLoadResult Load(IContent content, string save, long realNowUnixMs);
}
