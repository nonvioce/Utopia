using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>
/// 仓库里的一摞货。分摞键 =（作物、品质、冻结加价）：加价是每单位的绝对金额，
/// 不同加价的货必须分摞，否则加价会被同摞的其他单位稀释。
/// </summary>
public struct BarnSlot : IComponent
{
    /// <summary>作物句柄。</summary>
    public int CropHandle;

    /// <summary>单位数（恒大于 0；空摞会被销毁）。</summary>
    public int Units;

    /// <summary>品质（0..4）。</summary>
    public int Quality;

    /// <summary>收获时冻结的每单位加价（金额）；0 表示没有。</summary>
    public int PriceBonus;
}

/// <summary>道具库存的一摞。</summary>
public struct ItemStack : IComponent
{
    /// <summary>道具句柄。</summary>
    public int ItemHandle;

    /// <summary>持有数（恒大于 0；空摞会被销毁）。</summary>
    public int Units;
}
