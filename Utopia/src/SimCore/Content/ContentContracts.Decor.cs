namespace SimCore.Content
{
    /// <summary>装饰物分类(data/decor/decor.json;N-012a)。</summary>
    public static class DecorCategories
    {
        /// <summary>功能观赏:火把/木凳/挂画/货架。</summary>
        public const byte Functional = 1;
        /// <summary>纯观赏:花坛/石灯笼/旗帜/草堆。</summary>
        public const byte Decorative = 2;
        /// <summary>主题套件:供 N-011 按主题批量筛选。</summary>
        public const byte Theme = 3;

        /// <summary>数据表字符串 → 分类(未知 = false)。</summary>
        public static bool TryParse(string text, out byte category)
        {
            switch (text)
            {
                case "functional": category = Functional; return true;
                case "decorative": category = Decorative; return true;
                case "theme": category = Theme; return true;
                default: category = 0; return false;
            }
        }

        /// <summary>分类 → 数据表字符串(未知 = "unknown")。</summary>
        public static string Name(byte category) => category switch
        {
            Functional => "functional",
            Decorative => "decorative",
            Theme => "theme",
            _ => "unknown",
        };
    }

    /// <summary>程序化像素图案枚举;图集生成器与 SimCore 校验共用同一套名字。</summary>
    public static class DecorArtPatterns
    {
        public const byte Torch = 1;
        public const byte Bench = 2;
        public const byte Painting = 3;
        public const byte Shelf = 4;
        public const byte FlowerBed = 5;
        public const byte StoneLantern = 6;
        public const byte Banner = 7;
        public const byte Haystack = 8;
        public const byte Sign = 9;
        public const byte WindChime = 10;

        /// <summary>数据表字符串 → 图案(未知 = false)。</summary>
        public static bool TryParse(string text, out byte pattern)
        {
            switch (text)
            {
                case "torch": pattern = Torch; return true;
                case "bench": pattern = Bench; return true;
                case "painting": pattern = Painting; return true;
                case "shelf": pattern = Shelf; return true;
                case "flower_bed": pattern = FlowerBed; return true;
                case "stone_lantern": pattern = StoneLantern; return true;
                case "banner": pattern = Banner; return true;
                case "haystack": pattern = Haystack; return true;
                case "sign": pattern = Sign; return true;
                case "wind_chime": pattern = WindChime; return true;
                default: pattern = 0; return false;
            }
        }
    }

    /// <summary>
    /// 装饰物定义(N-012a):纯表现物件,不参与碰撞/通行/寻路。
    /// <para>尺寸为未旋转 footprint(格):1×1 或 1×2;旋转 90°/270° 时 1×2 交换宽高。</para>
    /// </summary>
    public readonly struct DecorDto
    {
        /// <summary>句柄(1 起连续;数据表显式 handle 固定)。</summary>
        public readonly ushort Id;

        /// <summary>字符串 ID(如 decor:torch;图集/存档查询用)。</summary>
        public readonly string StringId;

        /// <summary>显示名(中文;数据表 name)。</summary>
        public readonly string Name;

        /// <summary>分类(<see cref="DecorCategories"/>)。</summary>
        public readonly byte Category;

        /// <summary>主题套件标签(N-011 筛选用,如 common/village)。</summary>
        public readonly string Theme;

        /// <summary>未旋转宽度(格)。</summary>
        public readonly byte SizeW;

        /// <summary>未旋转高度(格)。</summary>
        public readonly byte SizeH;

        /// <summary>是否可旋转(必须与 art.directional 一致)。</summary>
        public readonly bool Rotatable;

        /// <summary>程序化图案(<see cref="DecorArtPatterns"/>)。</summary>
        public readonly byte ArtPattern;

        /// <summary>主色 0xRRGGBB。</summary>
        public readonly uint ArtBase;

        /// <summary>点缀色 0xRRGGBB。</summary>
        public readonly uint ArtAccent;

        /// <summary>细节色 0xRRGGBB。</summary>
        public readonly uint ArtDetail;

        /// <summary>图案是否具有方向性(与 <see cref="Rotatable"/> 一致)。</summary>
        public readonly bool ArtDirectional;

        /// <summary>是否带纯表现光源(不参与模拟)。</summary>
        public readonly bool HasLight;

        /// <summary>光源颜色 0xRRGGBB。</summary>
        public readonly uint LightColor;

        /// <summary>光源半径(格)。</summary>
        public readonly int LightRadius;

        /// <summary>光源强度(百分比 1..100)。</summary>
        public readonly int LightEnergy;

        /// <summary>HUD 排序(越小越靠前)。</summary>
        public readonly int Sort;

        public DecorDto(ushort id, string stringId, string name, byte category, string theme,
            byte sizeW, byte sizeH, bool rotatable, byte artPattern, uint artBase, uint artAccent,
            uint artDetail, bool artDirectional, bool hasLight, uint lightColor, int lightRadius,
            int lightEnergy, int sort)
        {
            Id = id;
            StringId = stringId;
            Name = name;
            Category = category;
            Theme = theme;
            SizeW = sizeW;
            SizeH = sizeH;
            Rotatable = rotatable;
            ArtPattern = artPattern;
            ArtBase = artBase;
            ArtAccent = artAccent;
            ArtDetail = artDetail;
            ArtDirectional = artDirectional;
            HasLight = hasLight;
            LightColor = lightColor;
            LightRadius = lightRadius;
            LightEnergy = lightEnergy;
            Sort = sort;
        }

        /// <summary>旋转后 footprint 宽度(1×1 不变;1×2 在 90°/270° 交换)。</summary>
        public int FootprintW(byte rotation) => Rotatable && (rotation & 1) == 1 ? SizeH : SizeW;

        /// <summary>旋转后 footprint 高度。</summary>
        public int FootprintH(byte rotation) => Rotatable && (rotation & 1) == 1 ? SizeW : SizeH;
    }
}
