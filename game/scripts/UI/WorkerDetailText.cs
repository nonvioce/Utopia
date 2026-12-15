using Funfun.Sim.Content;
using Funfun.Sim.State;

namespace Funfun.Game.UI;

/// <summary>
/// 工人详情浮层的纯文案源：只做定义字段与只读状态的展示格式化，
/// 不换算百分比、不推导效率/收益结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class WorkerDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "工人";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public static string KindOf(bool isRobot) => isRobot ? "机器人" : "工人";

    public static string SalaryText(bool isRobot, long salary) =>
        isRobot ? EmptyText : salary + " 金";

    public static string LunchText(string cropName, int units, int hour) =>
        units <= 0 || string.IsNullOrEmpty(cropName)
            ? "不吃午饭"
            : cropName + " × " + units + " · " + hour + " 时";

    public static string ActivityText(WorkerActivity activity) => activity switch
    {
        WorkerActivity.Idle => "空闲",
        WorkerActivity.Working => "作业中",
        WorkerActivity.Resting => "休息",
        WorkerActivity.Moving => "移动",
        _ => "未知",
    };

    public static string TaskText(WorkKind task) => task switch
    {
        WorkKind.None => EmptyText,
        WorkKind.Sow => "播种",
        WorkKind.Grow => "打理",
        WorkKind.Harvest => "收获",
        _ => "未知",
    };

    public static string PositionText(int x, int y) =>
        x >= 0 && y >= 0
            ? "第 " + x + " 列 · 第 " + y + " 行"
            : "未定位";

    public static string EquipmentText(
        bool hasEquipment,
        string equipmentName,
        int workBonusBp)
    {
        if (!hasEquipment)
        {
            return "无装备";
        }

        return workBonusBp == 0
            ? equipmentName
            : equipmentName + " +" + workBonusBp + "（万分比）";
    }

    public static string PlotText(int plotValue) =>
        plotValue <= 0 ? EmptyText : "地块 #" + plotValue;

    public static DetailRow[] Rows(
        WorkerDef definition,
        string lunchCropName,
        bool owned,
        int power,
        int brain,
        int satisfaction,
        int stamina,
        int staminaMax,
        WorkerActivity activity,
        WorkKind task,
        int gridX,
        int gridY,
        int plotValue,
        bool hasEquipment,
        string equipmentName,
        int equipmentBonusBp)
    {
        if (!owned)
        {
            return new[]
            {
                new DetailRow("类型", KindOf(definition.IsRobot)),
                new DetailRow("初始力量", definition.Power.ToString()),
                new DetailRow("初始脑力", definition.Brain.ToString()),
                new DetailRow("体力上限", definition.Stamina.ToString()),
                new DetailRow("雇佣费", definition.HireCost + " 金"),
                new DetailRow("月薪", SalaryText(definition.IsRobot, definition.Salary)),
                new DetailRow(
                    "午饭",
                    LunchText(lunchCropName, definition.LunchUnits, definition.LunchHour)),
            };
        }

        return new[]
        {
            new DetailRow("类型", KindOf(definition.IsRobot)),
            new DetailRow("初始力量", definition.Power.ToString()),
            new DetailRow("初始脑力", definition.Brain.ToString()),
            new DetailRow("体力上限", definition.Stamina.ToString()),
            new DetailRow("雇佣费", definition.HireCost + " 金"),
            new DetailRow("月薪", SalaryText(definition.IsRobot, definition.Salary)),
            new DetailRow(
                "午饭",
                LunchText(lunchCropName, definition.LunchUnits, definition.LunchHour)),
            new DetailRow("当前力量", power.ToString()),
            new DetailRow("当前脑力", brain.ToString()),
            new DetailRow("满意度", satisfaction.ToString()),
            new DetailRow("当前体力", stamina + " / " + staminaMax),
            new DetailRow("行为状态", ActivityText(activity)),
            new DetailRow("所在位置", PositionText(gridX, gridY)),
            new DetailRow(
                "当前装备",
                EquipmentText(hasEquipment, equipmentName, equipmentBonusBp)),
            new DetailRow("当前作业", TaskText(task)),
            new DetailRow("当前地块", PlotText(plotValue)),
        };
    }
}
