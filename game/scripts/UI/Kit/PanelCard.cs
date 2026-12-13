using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 统一卡片容器：只负责把主题里的 CardPanel 变体挂上，不碰任何游戏状态。
/// 面板/底栏/顶栏共用同一套木框九宫格与 24px 内容留白。
/// </summary>
public partial class PanelCard : PanelContainer
{
    public override void _Ready()
    {
        ThemeTypeVariation = "CardPanel";
    }
}
