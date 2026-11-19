using System;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M7：365 天 + 24 节气表与 Calendar 纯函数。</summary>
    public sealed class M7CalendarTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 节气表_365天且边界正确()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(24, db.SolarTermCount);

            Assert.True(db.TryGetSolarTerm(0, out SolarTermDto lichun));
            Assert.Equal("term:lichun", lichun.Id);
            Assert.Equal(0, lichun.StartDay);
            Assert.Equal(15, lichun.Days);
            Assert.Equal(0, lichun.Season);

            Assert.True(db.TryGetSolarTerm(23, out SolarTermDto dahan));
            Assert.Equal(349, dahan.StartDay);
            Assert.Equal(16, dahan.Days);
            Assert.Equal(3, dahan.Season);

            int total = 0;
            for (byte i = 0; i < db.SolarTermCount; i++)
            {
                Assert.True(db.TryGetSolarTerm(i, out SolarTermDto t));
                total += t.Days;
            }
            Assert.Equal(365, total);

            Assert.Equal(0, db.TermOfDay(0));
            Assert.Equal(0, db.TermOfDay(14));
            Assert.Equal(1, db.TermOfDay(15));
            Assert.Equal(23, db.TermOfDay(349));
            Assert.Equal(23, db.TermOfDay(364));
        }

        [Fact]
        public void 跨年边界_第365天回到立春()
        {
            Assert.Equal(0, Calendar.TermOfDay(365));
            Assert.Equal(23, Calendar.TermOfDay(-1));
            Assert.Equal(0, Calendar.SeasonOfDay(365));
            Assert.Equal(0, Calendar.SeasonOfDay(0));
            Assert.Equal(1, Calendar.SeasonOfDay(91));
            Assert.Equal(2, Calendar.SeasonOfDay(184));
            Assert.Equal(3, Calendar.SeasonOfDay(274));
            Assert.Equal(3, Calendar.SeasonOfDay(364));
        }

        [Fact]
        public void 时钟_昼夜边界按四分之一缩放()
        {
            Assert.Equal(9000, SimClock.TicksPerDay);
            Assert.Equal(365, SimClock.YearDays);
            Assert.Equal(Calendar.Phase.Dawn, Calendar.PhaseOfTick(0));
            Assert.Equal(Calendar.Phase.Dawn, Calendar.PhaseOfTick(1499));
            Assert.Equal(Calendar.Phase.Day, Calendar.PhaseOfTick(1500));
            Assert.Equal(Calendar.Phase.Day, Calendar.PhaseOfTick(5249));
            Assert.Equal(Calendar.Phase.Dusk, Calendar.PhaseOfTick(5250));
            Assert.Equal(Calendar.Phase.Dusk, Calendar.PhaseOfTick(5999));
            Assert.Equal(Calendar.Phase.Night, Calendar.PhaseOfTick(6000));
            Assert.Equal(Calendar.Phase.Night, Calendar.PhaseOfTick(8999));
        }

        [Fact]
        public void 节气_温度与湿度基线随节气变化()
        {
            Fp32 lichun = Calendar.TermTemperatureBaseline(0, 0x11);
            Fp32 dashu = Calendar.TermTemperatureBaseline(11, 0x11);
            Assert.True(dashu.Raw > lichun.Raw);

            Fp32 lichunHum = Calendar.TermHumidityBaseline(0, 0x11);
            Fp32 dashuHum = Calendar.TermHumidityBaseline(11, 0x11);
            Assert.NotEqual(lichunHum.Raw, dashuHum.Raw);
        }

        [Fact]
        public void 睡眠_推进到次日黎明()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m7_sleep_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine e = SimEngine.Create(DataDir(), 20261107, root);
                e.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                Assert.True(e.SleepAllowed);
                Assert.True(e.TrySleepUntilDawn());
                Assert.Equal(0, Calendar.TickOfDay(e.TickCount));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 噩梦_睡眠被拒绝()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m7_sleep_nm_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine e = SimEngine.Create(DataDir(), 20261107, root);
                ushort nightmare = e.Content.DifficultyIdOf("difficulty:nightmare");
                Assert.NotEqual(0, nightmare);
                e.StartNewGame(new Cell(0, 0), new Cell(1, 0), difficulty: nightmare);
                Assert.False(e.SleepAllowed);
                Assert.False(e.TrySleepUntilDawn());
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 节气表_JSON与默认一致()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(Calendar.TermCount, db.SolarTermCount);
            for (byte i = 0; i < db.SolarTermCount; i++)
            {
                Assert.True(db.TryGetSolarTerm(i, out SolarTermDto t));
                Assert.Equal(Calendar.TermStartDay(i), t.StartDay);
                Assert.Equal(Calendar.TermDays(i), t.Days);
                Assert.Equal(Calendar.SeasonOfTerm(i), t.Season);
            }
        }

        [Fact]
        public void 节气天气倍率_解析且范围合法()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);

            Assert.True(db.TryGetSolarTerm(1, out SolarTermDto yushui));
            Assert.Equal(150, yushui.RainPct);
            Assert.Equal(50, yushui.SnowPct);
            Assert.Equal(90, yushui.StormPct);

            Assert.True(db.TryGetSolarTerm(20, out SolarTermDto daxue));
            Assert.Equal(200, daxue.SnowPct);
            Assert.True(db.TryGetSolarTerm(11, out SolarTermDto dashu));
            Assert.Equal(60, dashu.RainPct);

            for (byte i = 0; i < db.SolarTermCount; i++)
            {
                Assert.True(db.TryGetSolarTerm(i, out SolarTermDto t));
                Assert.InRange(t.RainPct, 25, 200);
                Assert.InRange(t.SnowPct, 25, 200);
                Assert.InRange(t.StormPct, 25, 200);
            }
        }

        [Fact]
        public void 节气天气倍率_越界报错()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_term_pct_" + Guid.NewGuid().ToString("N"));
            try
            {
                string dir = Path.Combine(root, "calendar");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "solar_terms.json"),
                    "{\"id\":\"calendar:solar_terms\",\"terms\":[{" +
                    "\"id\":\"term:bad\",\"name_key\":\"term.bad\",\"start_day\":0,\"days\":365," +
                    "\"season\":0,\"temp_base\":\"0\",\"hum_base\":\"0.5\"," +
                    "\"rain_pct\":10,\"snow_pct\":\"x\",\"storm_pct\":300}]}");
                ContentDB db = ContentDB.Load(root);
                Assert.Contains(db.Errors, e => e.Contains("rain_pct") && e.Contains("越界"));
                Assert.Contains(db.Errors, e => e.Contains("snow_pct") && e.Contains("整数"));
                Assert.Contains(db.Errors, e => e.Contains("storm_pct") && e.Contains("越界"));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 倍率归一化_遍历节气与状态_权重和恒为10000()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Span<int> row = stackalloc int[WeatherKind.Count];
            for (byte term = 0; term < db.SolarTermCount; term++)
            {
                Assert.True(db.TryGetSolarTerm(term, out SolarTermDto t));
                var bias = new WeatherBias(t.RainPct, t.SnowPct, t.StormPct);
                int season = Calendar.SeasonOfTerm(term);
                for (byte from = 0; from < WeatherKind.Count; from++)
                {
                    WeatherTable.Default.RowBiased(season, 0x11, from, in bias, row);
                    int sum = 0;
                    for (int i = 0; i < WeatherKind.Count; i++)
                    {
                        Assert.True(row[i] >= 0);
                        sum += row[i];
                    }
                    Assert.Equal(10000, sum);
                }
            }
        }

        [Fact]
        public void 倍率调制_清明雨天权重高于立春()
        {
            Span<int> neutral = stackalloc int[WeatherKind.Count];
            Span<int> qingming = stackalloc int[WeatherKind.Count];
            WeatherTable.Default.RowBiased(0, 0x11, WeatherKind.Sunny, WeatherBias.Neutral, neutral);
            WeatherTable.Default.RowBiased(0, 0x11, WeatherKind.Sunny, new WeatherBias(170, 40, 100), qingming);
            Assert.True(qingming[WeatherKind.Rain] > neutral[WeatherKind.Rain]);
            // 温带春季温度基线高于冻结阈值:雪权重必须为 0,节气倍率也不能把雪"放大"出来。
            Assert.Equal(0, neutral[WeatherKind.Snow]);
            Assert.Equal(0, qingming[WeatherKind.Snow]);
        }

        [Fact]
        public void 倍率调制_大雪雪天权重显著提高()
        {
            Span<int> neutral = stackalloc int[WeatherKind.Count];
            Span<int> daxue = stackalloc int[WeatherKind.Count];
            WeatherTable.Default.RowBiased(3, 0x11, WeatherKind.Sunny, WeatherBias.Neutral, neutral);
            WeatherTable.Default.RowBiased(3, 0x11, WeatherKind.Sunny, new WeatherBias(30, 200, 50), daxue);
            Assert.True(daxue[WeatherKind.Snow] > neutral[WeatherKind.Snow]);
        }

        [Fact]
        public void 倍率调制_同种子同状态逐位一致()
        {
            var a = new WeatherSample(WeatherKind.Sunny, Fp32.FromInt(10), Fp32.FromRatio(1, 2));
            var b = a;
            RngStream ra = RngStream.Create(12345).Fork(RngSalts.Weather);
            RngStream rb = RngStream.Create(12345).Fork(RngSalts.Weather);
            var bias = new WeatherBias(170, 40, 100);
            for (int i = 0; i < 200; i++)
            {
                a = Calendar.AdvanceForTerm(ref ra, in a, 4, 0x11, in bias);
                b = Calendar.AdvanceForTerm(ref rb, in b, 4, 0x11, in bias);
            }
            Assert.Equal(a.Weather, b.Weather);
            Assert.Equal(a.Temperature.Raw, b.Temperature.Raw);
            Assert.Equal(a.Humidity.Raw, b.Humidity.Raw);
        }

        [Fact]
        public void 暖季天气_非冻结点不产生雪()
        {
            ReadOnlySpan<int> climates = stackalloc int[] { 0x00, 0x10, 0x11, 0x20, 0x21, 0x22 };
            for (int season = 0; season < SimClock.SeasonCount; season++)
            {
                for (int ci = 0; ci < climates.Length; ci++)
                {
                    int climate = climates[ci];
                    if (Calendar.TemperatureBaseline(season, climate) <= Calendar.FreezingThreshold)
                        continue;
                    var s = new WeatherSample(WeatherKind.Sunny,
                        Calendar.TemperatureBaseline(season, climate),
                        Calendar.HumidityBaseline(season, climate));
                    RngStream rng = RngStream.Create((ulong)(9001 + season * 10 + ci)).Fork(RngSalts.Weather);
                    for (int i = 0; i < 3000; i++)
                    {
                        s = Calendar.Advance(ref rng, in s, season, climate);
                        Assert.NotEqual(WeatherKind.Snow, s.Weather);
                    }
                }
            }
        }

        [Fact]
        public void 暖季节气_非冻结基线不产生雪()
        {
            // 遍历全年节气:只对温带气候下温度基线高于冻结阈值的节气断言"无雪"。
            for (byte term = 0; term < Calendar.TermCount; term++)
            {
                if (Calendar.TermTemperatureBaseline(term, 0x11) <= Calendar.FreezingThreshold)
                    continue;
                var s = new WeatherSample(WeatherKind.Sunny,
                    Calendar.TermTemperatureBaseline(term, 0x11),
                    Calendar.TermHumidityBaseline(term, 0x11));
                RngStream rng = RngStream.Create((ulong)(7000 + term)).Fork(RngSalts.Weather);
                for (int n = 0; n < 3000; n++)
                {
                    s = Calendar.AdvanceForTerm(ref rng, in s, term, 0x11);
                    Assert.NotEqual(WeatherKind.Snow, s.Weather);
                }
            }
        }

        [Fact]
        public void 低温重映射_冬季节气不出现雨()
        {
            Assert.True(Calendar.TermTemperatureBaseline(21, 0x01) <= Calendar.FreezingThreshold);
            var s = new WeatherSample(WeatherKind.Sunny, Fp32.FromInt(-10), Fp32.FromRatio(1, 2));
            RngStream rng = RngStream.Create(777).Fork(RngSalts.Weather);
            var bias = new WeatherBias(200, 100, 100);
            int snow = 0;
            for (int i = 0; i < 2000; i++)
            {
                s = Calendar.AdvanceForTerm(ref rng, in s, 21, 0x01, in bias);
                // 低温重映射:雨→雪、风暴→雨;冻结条件下风暴永远不应出现。
                Assert.NotEqual(WeatherKind.Storm, s.Weather);
                if (s.Weather == WeatherKind.Snow) snow++;
            }
            Assert.True(snow > 0);
        }
    }
}
