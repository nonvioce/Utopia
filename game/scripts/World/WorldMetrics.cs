using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界比例尺的唯一来源：所有视图的缩放、占地和像素换算都从这里取。
/// 约定：Cute_Fantasy 源图 1 格 = 16px，世界 1 格 = 48px，所以统一 3 倍。
/// 禁止在各 View 里另写 scale 常量。
/// </summary>
public static class WorldMetrics
{
    /// <summary>世界格边长（像素）。</summary>
    public const float CellSize = 48f;

    /// <summary>Cute_Fantasy 源图格边长（像素）。</summary>
    public const float SourceTile = 16f;

    /// <summary>源图像素 → 世界像素的统一缩放。</summary>
    public const float Scale = CellSize / SourceTile;

    /// <summary>遮挡提示：被树冠/建筑挡住的角色上方物件淡出到的不透明度。</summary>
    public const float OccludedAlpha = 0.6f;

    /// <summary>角色身体矩形：左右各 0.55 格。</summary>
    public const float BodyHalfWidthCells = 0.55f;

    /// <summary>角色身体矩形：从脚底向上 2.6 格。</summary>
    public const float BodyHeightCells = 2.6f;

    /// <summary>源图像素换算成世界像素。</summary>
    public static float PixelsToWorld(float sourcePixels) => sourcePixels * Scale;

    /// <summary>角色身体矩形：以脚底为基准，供遮挡淡出统一判定。</summary>
    public static Rect2 ActorBodyRect(Vector2 foot, float cellSize)
    {
        float halfWidth = cellSize * BodyHalfWidthCells;
        float height = cellSize * BodyHeightCells;
        return new Rect2(foot.X - halfWidth, foot.Y - height, halfWidth * 2f, height);
    }

    /// <summary>源图像素占多少格（向上取整，用于建筑占地）。</summary>
    public static int CellsFor(float sourcePixels) => Mathf.CeilToInt(sourcePixels / SourceTile);
}
