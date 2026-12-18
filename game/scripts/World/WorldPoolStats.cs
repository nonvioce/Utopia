namespace Funfun.Game.World;

/// <summary>
/// 一个视图层对象池的只读快照：在用 / 空闲 / 总数 / 空闲池上限。
/// 只用于调试 HUD 与性能长跑断言，不参与任何游戏规则或状态写入。
/// </summary>
public readonly struct PoolSnapshot
{
    public PoolSnapshot(string name, int active, int idle, int cap)
    {
        Name = name;
        Active = active;
        Idle = idle;
        Cap = cap;
    }

    public string Name { get; }

    public int Active { get; }

    public int Idle { get; }

    /// <summary>由池创建且仍在树里的节点总数（在用 + 池中空闲）。</summary>
    public int Total => Active + Idle;

    /// <summary>空闲槽上限；超过后归还的节点直接释放，不再进池。</summary>
    public int Cap { get; }

    public bool WithinCap => Cap > 0 && Idle >= 0 && Idle <= Cap;
}
