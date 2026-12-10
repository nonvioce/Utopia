namespace Funfun.Sim;

/// <summary>
/// 玩家或上层发起的一次意图。命令是不可变数据，只带参数；判定与效果全部在模拟层。
/// </summary>
/// <remarks>
/// <para>每条命令是一个 <c>sealed record</c>，定义在 <c>Funfun.Sim.Commands</c> 命名空间。
/// 模拟层按运行时类型分派，不要求命令实现任何成员。</para>
/// <para>命令里的内容引用一律用字符串 id（<c>cropId</c>、<c>buildingId</c> 等），
/// 实体引用用 <see cref="Ecs.EntityId"/>；模拟层在执行时解析并校验。</para>
/// </remarks>
public interface ICommand
{
}
