using System;

namespace SimCore.Infra
{
    /// <summary>
    /// B3b 邻居更新传播规则常量(红石类玩法地基)。
    ///
    /// <para><b>方向序</b>:固定为 <b>W → E → S → N</b>(<see cref="DirectionOrder"/>),
    /// 坐标约定右为 +x、下为 +y(见 <see cref="Cell"/>),即
    /// (-1,0) → (1,0) → (0,+1) → (0,-1)。顺序是确定性契约的一部分,
    /// 不得按字典/哈希/插入顺序遍历;调整顺序会改变同 tick 的通知顺序。</para>
    ///
    /// <para><b>上限</b>:链式深度超过 <see cref="MaxDepth"/> 的通知直接丢弃;
    /// 单 tick 通知总数超过 <see cref="MaxNotificationsPerTick"/> 的部分丢弃。
    /// 丢弃计入 <c>SimEngine.NeighborUpdatesDiscarded</c>(可观测)。</para>
    /// </summary>
    public static class NeighborUpdateRules
    {
        /// <summary>链式传播最大深度(1 起;超出即丢弃并计数,防 A↔B 类无限循环)。</summary>
        public const int MaxDepth = 16;

        /// <summary>单 tick 邻居通知总量上限(超出丢弃并计数,防一次爆量)。</summary>
        public const int MaxNotificationsPerTick = 256;

        private static readonly Cell[] Directions =
        {
            new Cell(-1, 0), // W
            new Cell(1, 0),  // E
            new Cell(0, 1),  // S(+y 向下)
            new Cell(0, -1), // N
        };

        /// <summary>固定方向序 W→E→S→N(见类型注释;顺序即契约,不得重排)。</summary>
        public static ReadOnlySpan<Cell> DirectionOrder => Directions;
    }

    /// <summary>
    /// 0x11E 邻居更新通知载荷(B3b):某格变化后,其一个邻居在下一 tick 收到的通知。
    ///
    /// <para><see cref="Depth"/> 从 1 起:源格变化的链式深度。订阅方若在收到通知后
    /// 同步发出 0x110 改变 <see cref="Cell"/>,该变化会自动登记下一层调度刻
    /// (深度 +1),形成逐 tick 的链式传播。</para>
    /// </summary>
    public readonly struct NeighborUpdatePayload
    {
        /// <summary>收到通知的邻居格。</summary>
        public readonly Cell Cell;

        /// <summary>触发本次通知的源格(上一 tick 发生变化的格)。</summary>
        public readonly Cell Source;

        /// <summary>方向序索引(0=W、1=E、2=S、3=N,见 <see cref="NeighborUpdateRules.DirectionOrder"/>)。</summary>
        public readonly byte Direction;

        /// <summary>链式深度(1 起;源格自身为外部变化时其邻居收到深度 1)。</summary>
        public readonly int Depth;

        public NeighborUpdatePayload(Cell cell, Cell source, byte direction, int depth)
        {
            Cell = cell;
            Source = source;
            Direction = direction;
            Depth = depth;
        }
    }
}
