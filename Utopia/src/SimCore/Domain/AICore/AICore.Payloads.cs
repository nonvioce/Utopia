using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Domain.AICore
{
    /// <summary>0x190 TaskAssignRequest 载荷(04 §4.11)。</summary>
    public readonly struct TaskAssignPayload
    {
        /// <summary>任务类型(<see cref="TaskTypes"/>)。</summary>
        public readonly ushort TaskType;
        /// <summary>任务目标(实体/格打包;第一版:目标实体)。</summary>
        public readonly EntityId Target;
        /// <summary>分配者。</summary>
        public readonly EntityId Assigner;
        /// <summary>优先级(数值越大越先执行;0 = 自动任务,<see cref="AICore.ExplicitTaskPriority"/> = 玩家显式派令)。</summary>
        public readonly byte Priority;

        public TaskAssignPayload(ushort taskType, EntityId target, EntityId assigner,
            byte priority = 0)
        {
            TaskType = taskType;
            Target = target;
            Assigner = assigner;
            Priority = priority;
        }
    }

    /// <summary>0x191 SquadOrderRequest 载荷(M3)。</summary>
    public readonly struct SquadOrderPayload
    {
        /// <summary>0 跟随 / 1 停留 / 2 攻击 / 3 移动到目标格。</summary>
        public readonly byte Order;
        /// <summary>目标实体(攻击/移动目的地)。</summary>
        public readonly EntityId Target;
        /// <summary>显式目标格(M4;HasTargetCell = true 时优先于 Target 实体所在格)。</summary>
        public readonly Cell TargetCell;
        /// <summary>是否携带显式目标格。</summary>
        public readonly bool HasTargetCell;

        public SquadOrderPayload(byte order, EntityId target, Cell targetCell = default,
            bool hasTargetCell = false)
        {
            Order = order;
            Target = target;
            TargetCell = targetCell;
            HasTargetCell = hasTargetCell;
        }
    }

    /// <summary>0x198 TaskCompleted 载荷(M3;B2b-1c 起带终止原因)。</summary>
    public readonly struct TaskResultPayload
    {
        public readonly ushort TaskType;
        public readonly EntityId Worker;
        public readonly bool Success;
        /// <summary>失败原因(<see cref="ExplicitDropReasons"/>;0 = 未分类/成功)。</summary>
        public readonly byte Reason;

        public TaskResultPayload(ushort taskType, EntityId worker, bool success, byte reason = 0)
        {
            TaskType = taskType;
            Worker = worker;
            Success = success;
            Reason = reason;
        }
    }
}
