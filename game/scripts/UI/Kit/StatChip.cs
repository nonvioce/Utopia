using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 顶栏信息芯片：钢蓝九宫格底 + 48×48 图标 + 数值。
/// 场景里放 Row/Icon 与 Row/Value，脚本只负责主题变体和取节点；
/// 不格式化数值、不读模拟层。
/// </summary>
public partial class StatChip : PanelContainer
{
    private Label? _value;

    public Label ValueLabel => _value ??= GetNode<Label>("Row/Value");

    public override void _Ready()
    {
        ThemeTypeVariation = "Chip";
        _value = GetNodeOrNull<Label>("Row/Value");
    }
}
