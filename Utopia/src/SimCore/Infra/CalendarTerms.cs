using System;

namespace SimCore.Infra
{
    /// <summary>
    /// 24 节气默认表(M7):真实节气日期基线,固定 365 天。
    /// 数据表 data/calendar/solar_terms.json 必须与此表一致;测试守护。
    /// 运行期纯函数,不读取环境;天气/温度由 WorldCore 按节气采样。
    /// </summary>
    public static class CalendarTerms
    {
        public const int Count = 24;

        private readonly struct Def
        {
            public readonly int StartDay;
            public readonly byte Days;
            public readonly byte Season;

            public Def(int startDay, byte days, byte season)
            {
                StartDay = startDay;
                Days = days;
                Season = season;
            }
        }

        // 春 0-5 / 夏 6-11 / 秋 12-17 / 冬 18-23
        private static readonly Def[] Terms =
        {
            new Def(0, 15, 0),   // 立春
            new Def(15, 15, 0),  // 雨水
            new Def(30, 15, 0),  // 惊蛰
            new Def(45, 15, 0),  // 春分
            new Def(60, 15, 0),  // 清明
            new Def(75, 16, 0),  // 谷雨
            new Def(91, 15, 1),  // 立夏
            new Def(106, 16, 1), // 小满
            new Def(122, 15, 1), // 芒种
            new Def(137, 16, 1), // 夏至
            new Def(153, 15, 1), // 小暑
            new Def(168, 16, 1), // 大暑
            new Def(184, 15, 2), // 立秋
            new Def(199, 15, 2), // 处暑
            new Def(214, 15, 2), // 白露
            new Def(229, 15, 2), // 秋分
            new Def(244, 15, 2), // 寒露
            new Def(259, 15, 2), // 霜降
            new Def(274, 15, 3), // 立冬
            new Def(289, 15, 3), // 小雪
            new Def(304, 15, 3), // 大雪
            new Def(319, 15, 3), // 冬至
            new Def(334, 15, 3), // 小寒
            new Def(349, 16, 3), // 大寒
        };

        // 与 data/calendar/solar_terms.json 的 temp_base/hum_base 保持一致(测试守护)。
        private static readonly int[] TermTempBase =
        {
            4, 6, 10, 14, 18, 22, 26, 28, 30, 32, 34, 35,
            30, 27, 23, 19, 15, 10, 5, 0, -4, -8, -10, -8,
        };

        private static readonly int[] TermHumPct =
        {
            50, 55, 60, 55, 65, 70, 65, 70, 75, 70, 60, 55,
            60, 60, 65, 60, 55, 50, 45, 50, 55, 50, 45, 40,
        };

        /// <summary>节气基准温度(℃)。</summary>
        public static int TermTempBaseCelsius(byte term) => TermTempBase[ClampTerm(term)];

        /// <summary>节气基准湿度(0..1)。</summary>
        public static Fp32 TermHumidity(byte term) => Fp32.FromRatio(TermHumPct[ClampTerm(term)], 100);

        /// <summary>一年中的第几天回绕到 0..364。</summary>
        public static int WrapDay(int dayOfYear)
        {
            int d = dayOfYear % SimClock.YearDays;
            return d < 0 ? d + SimClock.YearDays : d;
        }

        /// <summary>第几天所属节气(0..23)。</summary>
        public static byte TermOfDay(int dayOfYear)
        {
            int d = WrapDay(dayOfYear);
            for (byte i = 0; i < Count; i++)
            {
                Def t = Terms[i];
                if (d >= t.StartDay && d < t.StartDay + t.Days) return i;
            }
            return 23;
        }

        /// <summary>第几天所属季节分组(0..3)。</summary>
        public static byte SeasonOfDay(int dayOfYear) => Terms[TermOfDay(dayOfYear)].Season;

        /// <summary>节气起始日。</summary>
        public static int TermStartDay(byte term) => Terms[ClampTerm(term)].StartDay;

        /// <summary>节气天数。</summary>
        public static byte TermDays(byte term) => Terms[ClampTerm(term)].Days;

        /// <summary>节气所属季节。</summary>
        public static byte SeasonOfTerm(byte term) => Terms[ClampTerm(term)].Season;

        private static int ClampTerm(byte term) => Math.Clamp((int)term, 0, Count - 1);
    }
}
