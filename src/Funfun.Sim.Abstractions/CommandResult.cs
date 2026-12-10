using Funfun.Sim.Ecs;

namespace Funfun.Sim;

/// <summary>
/// 命令结果。预期内的失败用 <see cref="Error"/> 表达，不抛异常；模拟层不产出面向玩家的文案。
/// </summary>
public readonly struct CommandResult
{
    private CommandResult(
        bool isSuccess,
        CommandError error,
        long goldDelta,
        EntityId entity,
        int amount,
        long required,
        int subject)
    {
        IsSuccess = isSuccess;
        Error = error;
        GoldDelta = goldDelta;
        Entity = entity;
        Amount = amount;
        Required = required;
        Subject = subject;
    }

    /// <summary>命令是否生效。</summary>
    public bool IsSuccess { get; }

    /// <summary>失败原因；成功时为 <see cref="CommandError.None"/>。</summary>
    public CommandError Error { get; }

    /// <summary>本次命令造成的金币净变化（收入为正，支出为负）。</summary>
    public long GoldDelta { get; }

    /// <summary>命令创建或指向的实体；没有时为 <see cref="EntityId.None"/>。</summary>
    public EntityId Entity { get; }

    /// <summary>命令产出的数量（单位数、头数、影响的地块数等；含义随命令而定）。</summary>
    public int Amount { get; }

    /// <summary>失败时缺少的数量（金币缺口或库存缺口）；不适用时为 0。</summary>
    public long Required { get; }

    /// <summary>失败时相关的内容句柄（缺少的原料、饲料、作物等）；不适用时为 -1。</summary>
    public int Subject { get; }

    /// <summary>成功结果。</summary>
    public static CommandResult Ok(long goldDelta = 0, EntityId entity = default, int amount = 0) =>
        new(true, CommandError.None, goldDelta, entity, amount, 0, -1);

    /// <summary>失败结果。</summary>
    public static CommandResult Fail(
        CommandError error,
        long required = 0,
        int subject = -1,
        EntityId entity = default) =>
        new(false, error, 0, entity, 0, required, subject);
}
