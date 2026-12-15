using Funfun.Sim.Content;
using Funfun.Sim.State;

namespace Funfun.Game.UI;

/// <summary>
/// 车辆详情浮层的纯文案源：只做定义字段与只读状态的展示格式化，
/// 不换算百分比、不推导速度/收益结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class VehicleDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "车辆";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public static string CargoText(int cargoBp) =>
        cargoBp == 0 ? EmptyText : "+" + cargoBp + "（万分比）";

    public static string PhaseText(VehiclePhase phase) =>
        phase switch
        {
            VehiclePhase.Idle => "空闲",
            VehiclePhase.ToPickup => "已装货",
            VehiclePhase.ToBarn => "运往谷仓",
            VehiclePhase.Returning => "回车库",
            _ => "未知",
        };

    public static string PositionText(int x, int y) =>
        x >= 0 && y >= 0
            ? "第 " + x + " 列 · 第 " + y + " 行"
            : "未定位";

    public static string NextUpgradeText(bool owned, long upgradeCost)
    {
        if (!owned)
        {
            return EmptyText;
        }

        return upgradeCost >= 0 ? upgradeCost + " 金" : "已满级";
    }

    public static DetailRow[] Rows(
        VehicleDef definition,
        bool owned,
        int level,
        int capacity,
        long upgradeCost,
        VehiclePhase phase,
        int gridX,
        int gridY)
    {
        return new[]
        {
            new DetailRow("购车费", definition.BuyCost + " 金"),
            new DetailRow("基础载重", definition.Capacity + " 单位"),
            new DetailRow("速度", definition.SpeedBp + "（万分比）"),
            new DetailRow("装运加成", CargoText(definition.CargoBp)),
            new DetailRow("升级费", definition.UpgradeCost + " 金"),
            new DetailRow("每级载重", "+" + definition.UpgradeCapacity + " 单位"),
            new DetailRow("最高等级", definition.MaxLevel + " 级"),
            new DetailRow("当前等级", owned ? level + " 级" : EmptyText),
            new DetailRow("当前载重", owned ? capacity + " 单位" : EmptyText),
            new DetailRow("下一级费用", NextUpgradeText(owned, upgradeCost)),
            new DetailRow("所在位置", owned ? PositionText(gridX, gridY) : EmptyText),
            new DetailRow("当前状态", owned ? PhaseText(phase) : "未拥有"),
        };
    }
}
