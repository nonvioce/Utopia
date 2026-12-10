namespace Funfun.Sim;

/// <summary>
/// 覆盖全部组件的规范快照：用于确定性校验、回放比对与存档指纹。
/// </summary>
/// <remarks>
/// 同一份内容、同一串命令与同一串 tick 必然得到相同的 <see cref="Hash"/> 与 <see cref="Canonical"/>。
/// </remarks>
public readonly struct Snapshot
{
    /// <summary>构造快照。</summary>
    public Snapshot(long tick, ulong hash, int entityCount, string canonical)
    {
        Tick = tick;
        Hash = hash;
        EntityCount = entityCount;
        Canonical = canonical;
    }

    /// <summary>快照对应的绝对 tick。</summary>
    public long Tick { get; }

    /// <summary>规范文本的 FNV-1a 64 哈希。</summary>
    public ulong Hash { get; }

    /// <summary>快照覆盖的实体数。</summary>
    public int EntityCount { get; }

    /// <summary>
    /// 规范文本：每个实体一行，字段按组件类型名与字段声明顺序排列，数值用不变文化输出。
    /// 文本格式是实现细节，不保证跨版本稳定；跨版本比较请只用 <see cref="Hash"/> 判定「是否相同」。
    /// </summary>
    public string Canonical { get; }
}
