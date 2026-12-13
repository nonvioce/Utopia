using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 进度条皮肤：槽用 UI_Bars 深色九宫格，填充用锁定成功绿。
/// 只改外观，数值范围/填充比例仍由 Godot ProgressBar 与调用方决定。
/// </summary>
public partial class KitProgressBar : ProgressBar
{
    public override void _Ready()
    {
        ThemeTypeVariation = "KitProgress";
        ShowPercentage = false;
        CustomMinimumSize = new Vector2(0f, 24f);
    }
}
