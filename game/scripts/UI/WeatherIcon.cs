using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 天气小图标：晴/雨用简单几何图形绘制，不依赖额外贴图。
/// 只在天气变化时重绘，不参与任何规则判断。
/// </summary>
public partial class WeatherIcon : Control
{
    private string _weather = "sunny";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetWeather(string weather)
    {
        _weather = string.IsNullOrEmpty(weather) ? "sunny" : weather;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            size = new Vector2(44f, 44f);
        }

        Vector2 center = size * 0.5f;
        if (_weather.Contains("rain", System.StringComparison.OrdinalIgnoreCase))
        {
            DrawRain(center, size);
            return;
        }

        DrawSun(center, Mathf.Min(size.X, size.Y) * 0.24f);
    }

    private void DrawSun(Vector2 center, float radius)
    {
        var sun = new Color(1f, 0.83f, 0.3f);
        DrawCircle(center, radius, sun);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Pi / 4f;
            Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
            DrawLine(center + dir * (radius + 3f), center + dir * (radius + 9f), sun, 2.5f);
        }
    }

    private void DrawRain(Vector2 center, Vector2 size)
    {
        var cloud = new Color(0.72f, 0.78f, 0.9f);
        float r = size.X * 0.16f;
        DrawCircle(center + new Vector2(-r * 0.9f, -r * 0.2f), r, cloud);
        DrawCircle(center + new Vector2(0f, -r * 0.6f), r * 1.15f, cloud);
        DrawCircle(center + new Vector2(r * 0.95f, -r * 0.15f), r * 0.9f, cloud);
        DrawRect(new Rect2(center.X - r * 1.6f, center.Y - r * 0.15f, r * 3.2f, r * 0.8f), cloud);

        var drop = new Color(0.45f, 0.68f, 1f);
        for (int i = -1; i <= 1; i++)
        {
            Vector2 start = center + new Vector2(i * r * 1.1f, r * 0.9f);
            DrawLine(start, start + new Vector2(-3f, 7f), drop, 2.5f);
        }
    }
}
