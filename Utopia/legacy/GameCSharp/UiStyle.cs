using Godot;

namespace Utopia.Presentation
{
    /// <summary>M0 UI 配色与字体(像素字体 + 系统中文字体兜底)。</summary>
    public static class UiStyle
    {
        public static readonly Color PanelBg = new Color(0.07f, 0.055f, 0.09f, 0.88f);
        public static readonly Color PanelBgSoft = new Color(0.07f, 0.055f, 0.09f, 0.62f);
        public static readonly Color Border = new Color(0.72f, 0.58f, 0.36f, 0.95f);
        public static readonly Color Text = new Color(0.95f, 0.92f, 0.84f);
        public static readonly Color TextDim = new Color(0.68f, 0.64f, 0.6f);
        public static readonly Color Hp = new Color(0.84f, 0.22f, 0.24f);
        public static readonly Color Mp = new Color(0.25f, 0.48f, 0.9f);
        public static readonly Color Gold = new Color(1f, 0.84f, 0.35f);
        public static readonly Color Good = new Color(0.45f, 0.85f, 0.45f);
        public static readonly Color Warn = new Color(1f, 0.55f, 0.25f);
        public static readonly Color NeedHunger = new Color(0.55f, 0.7f, 0.3f);
        public static readonly Color NeedThirst = new Color(0.3f, 0.62f, 0.78f);

        /// <summary>
        /// HUD 字体:系统中文字体(中文/英文混排度量一致)。
        /// 像素字体 CuteFantasy-5x9 保留给纯 ASCII 数字场景(见 <see cref="CreatePixelFont"/>)。
        /// </summary>
        public static Font CreateFont()
        {
            return new SystemFont
            {
                FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" },
            };
        }

        /// <summary>Cute Fantasy 5×9 像素字体(ASCII;缺失字形回退系统中文字体)。</summary>
        public static Font CreatePixelFont()
        {
            var pixel = GD.Load<FontFile>("res://assets/fonts/CuteFantasy-5x9.ttf");
            var sys = new SystemFont
            {
                FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" },
            };
            pixel.Fallbacks = new Godot.Collections.Array<Font> { sys };
            return pixel;
        }
    }
}
