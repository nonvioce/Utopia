using System;

namespace SimCore.Infra
{
    /// <summary>
    /// 模拟时钟常量(02 §2.3 / T-08):全部可配置的默认值集中于此。
    /// 实际生效值以 ContentDB 配置表为准(运行期经 <see cref="IClockConfig"/> 读取),
    /// 本类常量是"未加载配置时"的兜底与测试基线。
    /// </summary>
    public static class SimClock
    {
        /// <summary>模拟频率:每秒 tick 数(30Hz 固定步长,01 §1.3)。</summary>
        public const int TicksPerSecond = 30;

        /// <summary>1 游戏日 = 9000 tick = 5 现实分钟(M7:365 天/年)。</summary>
        public const int TicksPerDay = 9000;

        /// <summary>一年游戏日数(M7:365 天,无闰年)。</summary>
        public const int YearDays = 365;

        /// <summary>旧季节长度(仅兼容旧引用;M7 起季节由 24 节气分组决定)。</summary>
        public const int SeasonLenDays = 10;

        /// <summary>1 季节 tick 数 = 360000。</summary>
        public const int TicksPerSeason = TicksPerDay * SeasonLenDays;

        /// <summary>季节数(春夏秋冬,Calendar 以 0-3 编号)。</summary>
        public const int SeasonCount = 4;

        // 昼夜相位边界(02 §2.3,左闭右开)
        /// <summary>黎明起始 tick-of-day(0)。</summary>
        public const int DawnStart = 0;

        /// <summary>白天起始 tick-of-day(1500)。</summary>
        public const int DayStart = 1500;

        /// <summary>黄昏起始 tick-of-day(5250)。</summary>
        public const int DuskStart = 5250;

        /// <summary>夜晚起始 tick-of-day(6000)。</summary>
        public const int NightStart = 6000;
    }

    /// <summary>
    /// 历法纯函数(02 §2.3 / 03 §3.14):tick → 日/季节/昼夜相位/天气,全部无状态、无环境读取。
    /// 季节影响气候基线;天气由 WorldCore 持有当前采样并沿马尔可夫矩阵推进,
    /// 存档只存"当前天气 + 下次变化 tick",中间值重算(确定性)。
    /// </summary>
    public static class Calendar
    {
        // ==================== tick → 日/季节 ====================

        /// <summary>第几天(0 起)。</summary>
        public static int DayOfTick(ulong tick) => (int)(tick / (ulong)SimClock.TicksPerDay);

        /// <summary>当日内 tick(0 .. TicksPerDay-1)。</summary>
        public static int TickOfDay(ulong tick) => (int)(tick % (ulong)SimClock.TicksPerDay);

        /// <summary>季节编号(0 春 / 1 夏 / 2 秋 / 3 冬);按 365 天 + 24 节气分组。</summary>
        public static int SeasonOfTick(ulong tick)
            => CalendarTerms.SeasonOfDay(DayOfTick(tick) % SimClock.YearDays);

        /// <summary>第几天在一年中的序号(0..364,自动回绕)。</summary>
        public static int DayOfYear(ulong tick) => DayOfTick(tick) % SimClock.YearDays;

        /// <summary>节气序号(0..23)。</summary>
        public static byte TermOfDay(int dayOfYear) => CalendarTerms.TermOfDay(dayOfYear);

        /// <summary>节气对应的季节分组(0..3)。</summary>
        public static byte SeasonOfDay(int dayOfYear) => CalendarTerms.SeasonOfDay(dayOfYear);

        /// <summary>节气起始日。</summary>
        public static int TermStartDay(byte term) => CalendarTerms.TermStartDay(term);

        /// <summary>节气天数(15/16)。</summary>
        public static byte TermDays(byte term) => CalendarTerms.TermDays(term);

        /// <summary>节气所属季节。</summary>
        public static byte SeasonOfTerm(byte term) => CalendarTerms.SeasonOfTerm(term);

        /// <summary>节气数量(24)。</summary>
        public static int TermCount => CalendarTerms.Count;

        // ==================== 昼夜相位 ====================

        /// <summary>昼夜相位枚举:0 黎明 / 1 白天 / 2 黄昏 / 3 夜晚(0x11A 的 V 载荷)。</summary>
        public enum Phase : byte { Dawn = 0, Day = 1, Dusk = 2, Night = 3 }

        /// <summary>tick 所在昼夜相位(02 §2.3 边界:黎明 [0,6000) / 白天 [6000,21000) / 黄昏 [21000,24000) / 夜晚 [24000,36000))。</summary>
        public static Phase PhaseOfTick(ulong tick)
        {
            int tod = TickOfDay(tick);
            if (tod < SimClock.DayStart) return Phase.Dawn;
            if (tod < SimClock.DuskStart) return Phase.Day;
            if (tod < SimClock.NightStart) return Phase.Dusk;
            return Phase.Night;
        }

        /// <summary>是否夜晚(黄昏 + 夜晚:怪物刷新/作息判断用)。</summary>
        public static bool IsNight(ulong tick) => PhaseOfTick(tick) >= Phase.Dusk;

        // ==================== 天气 ====================

        /// <summary>冻结阈值:气温 ≤ 0 时降雨转雪、风暴降为雨(03 §3.14)。</summary>
        public static readonly Fp32 FreezingThreshold = Fp32.Zero;

        /// <summary>
        /// 按温度基线做雨/雪/风暴互斥重映射:冻结时雨→雪、风暴→雨;非冻结时雪→雨。
        /// 转移矩阵仍可为任何状态留权重,统一在这里收口,避免暖季直接抽到雪后驻留。
        /// </summary>
        private static byte ApplyTemperatureRemap(byte nextWeather, Fp32 tempBaseline)
        {
            if (tempBaseline <= FreezingThreshold)
            {
                if (nextWeather == WeatherKind.Rain) return WeatherKind.Snow;
                if (nextWeather == WeatherKind.Storm) return WeatherKind.Rain;
            }
            else if (nextWeather == WeatherKind.Snow)
            {
                return WeatherKind.Rain;
            }
            return nextWeather;
        }

        /// <summary>
        /// 季节稳态抽样(无当前态,03 §3.14):从"晴 + 基线温湿度"起推进 64 步马尔可夫转移,
        /// 使样本逼近平稳分布(64 步足以收敛;步数固定保证确定性)。
        /// </summary>
        public static WeatherSample RollWeather(ref RngStream rng, int season, int biomeClimate)
        {
            season = ClampSeason(season);
            int climate = ClampClimate(biomeClimate);

            // 初始态:晴,温湿度取气候基线
            WeatherSample current = new WeatherSample(
                WeatherKind.Sunny,
                TemperatureBaseline(season, climate),
                HumidityBaseline(season, climate));
            for (int i = 0; i < 64; i++)
                current = Advance(ref rng, in current, season, climate);
            return current;
        }

        /// <summary>
        /// 单 tick 天气马尔可夫转移(03 §3.14):按当前态的转移矩阵行(per 季节×气候,行和 = 10000)
        /// 抽一次 NextInt(0,10000) 定下一态;温湿度向季节气候基线逼近一步;
        /// 低温时雨→雪、风暴→雨。连续推进必须逐 tick 调本函数(转移是马尔可夫的,不可跳步)。
        /// </summary>
        public static WeatherSample Advance(ref RngStream rng, in WeatherSample current, int season, int biomeClimate)
        {
            season = ClampSeason(season);
            int climate = ClampClimate(biomeClimate);

            // 1. 天气态转移:取 (season, climate, 当前态) 行,一次抽取
            ReadOnlySpan<int> row = WeatherTable.Default.Row(season, climate, current.Weather);
            int roll = rng.NextInt(0, 10000);
            byte nextWeather = PickByWeights(row, roll);

            // 2. 温度重映射:冻结时雨→雪、风暴→雨;非冻结时雪→雨。
            //    只按"温度基线"判断,防止暖季转移矩阵直接抽到雪后一路保持。
            Fp32 tempBaseline = TemperatureBaseline(season, climate);
            nextWeather = ApplyTemperatureRemap(nextWeather, tempBaseline);

            // 3. 温湿度向基线逼近一步(固定 1/16 步长,确定性)
            Fp32 step = Fp32.FromRatio(1, 16);
            Fp32 temperature = current.Temperature + (tempBaseline - current.Temperature) * step;
            Fp32 humidityBaseline = HumidityBaseline(season, climate);
            Fp32 humidity = Fp32.Clamp(current.Humidity + (humidityBaseline - current.Humidity) * step, Fp32.Zero, Fp32.One);

            return new WeatherSample(nextWeather, temperature, humidity);
        }

        /// <summary>节气基准温度(℃):节气表基准 + 气候温度带偏移。</summary>
        public static Fp32 TermTemperatureBaseline(byte term, int climate)
        {
            int band = (ClampClimate(climate) >> 4) & 0xF;
            int offset = band switch { 0 => -12, 2 => 12, _ => 0 };
            return Fp32.FromInt(CalendarTerms.TermTempBaseCelsius(term) + offset);
        }

        /// <summary>节气基准湿度(0..1):节气表基准 + 气候湿度档偏移。</summary>
        public static Fp32 TermHumidityBaseline(byte term, int climate)
        {
            int band = ClampClimate(climate) & 0xF;
            Fp32 hum = CalendarTerms.TermHumidity(term);
            if (band == 0) hum -= Fp32.FromRatio(15, 100);
            if (band == 2) hum += Fp32.FromRatio(15, 100);
            return Fp32.Clamp(hum, Fp32.Zero, Fp32.One);
        }

        /// <summary>按节气推进天气马尔可夫链(温度/湿度向节气基线逼近)。</summary>
        public static WeatherSample AdvanceForTerm(ref RngStream rng, in WeatherSample current, byte term, int climate)
            => AdvanceForTerm(ref rng, in current, term, climate, WeatherBias.Neutral);

        /// <summary>
        /// 按节气推进天气马尔可夫链,并用节气倍率调制雨/雪/风暴的转移权重。
        /// 倍率只影响"下一态"的抽取,不改变温湿度逼近与低温重映射逻辑。
        /// </summary>
        public static WeatherSample AdvanceForTerm(ref RngStream rng, in WeatherSample current, byte term,
            int climate, in WeatherBias bias)
        {
            int climateC = ClampClimate(climate);
            int season = CalendarTerms.SeasonOfTerm(term);

            Span<int> row = stackalloc int[WeatherKind.Count];
            WeatherTable.Default.RowBiased(season, climateC, current.Weather, in bias, row);
            int roll = rng.NextInt(0, 10000);
            byte nextWeather = PickByWeights(row, roll);

            Fp32 tempBaseline = TermTemperatureBaseline(term, climateC);
            nextWeather = ApplyTemperatureRemap(nextWeather, tempBaseline);

            Fp32 step = Fp32.FromRatio(1, 16);
            Fp32 temperature = current.Temperature + (tempBaseline - current.Temperature) * step;
            Fp32 humidityBaseline = TermHumidityBaseline(term, climateC);
            Fp32 humidity = Fp32.Clamp(current.Humidity + (humidityBaseline - current.Humidity) * step,
                Fp32.Zero, Fp32.One);

            return new WeatherSample(nextWeather, temperature, humidity);
        }

        /// <summary>
        /// 季节气候基线温度(单位:摄氏度,Fp32)。四个季节按正弦取基线,叠加气候温度带偏移。
        /// climate 编码:高字节温度带(0 寒 / 1 温 / 2 热)、低字节湿度档(0 干 / 1 中 / 2 湿)(03 §3.14 补充定义)。
        /// </summary>
        public static Fp32 TemperatureBaseline(int season, int climate)
        {
            // 季节基线:春 8 / 夏 24 / 秋 10 / 冬 -6(单位℃)
            Span<int> seasonal = stackalloc int[] { 8, 24, 10, -6 };
            int baseTemp = seasonal[ClampSeason(season)];

            // 温度带偏移:寒 -12 / 温 0 / 热 +12
            int band = (climate >> 4) & 0xF;
            int offset = band switch { 0 => -12, 2 => 12, _ => 0 };
            return Fp32.FromInt(baseTemp + offset);
        }

        /// <summary>季节气候基线湿度(0..1):湿度档 0 干 0.25 / 1 中 0.55 / 2 湿 0.85;雨季 +0.1、旱季 -0.1。</summary>
        public static Fp32 HumidityBaseline(int season, int climate)
        {
            int band = climate & 0xF;
            Fp32 hum = band switch
            {
                0 => Fp32.FromRatio(1, 4),   // 0.25 干
                2 => Fp32.FromRatio(17, 20), // 0.85 湿
                _ => Fp32.FromRatio(11, 20), // 0.55 中
            };
            // 夏多雨 +0.1,冬干燥 -0.1
            int s = ClampSeason(season);
            if (s == 1) hum += Fp32.FromRatio(1, 10);
            if (s == 3) hum -= Fp32.FromRatio(1, 10);
            return Fp32.Clamp(hum, Fp32.Zero, Fp32.One);
        }

        // ==================== 内部 ====================

        private static int ClampSeason(int season) => Math.Clamp(season, 0, SimClock.SeasonCount - 1);
        private static int ClampClimate(int climate) => Math.Clamp(climate, 0, 0x22); // 温度带 0-2、湿度档 0-2

        /// <summary>按行序权重定位(权重和 = 10000,roll ∈ [0,10000);防呆:越界回落到最后一个非零权重态)。</summary>
        private static byte PickByWeights(ReadOnlySpan<int> weights, int roll)
        {
            int cum = 0;
            byte fallback = 0;
            for (byte i = 0; i < weights.Length; i++)
            {
                int w = weights[i];
                if (w <= 0) continue;
                fallback = i;
                cum += w;
                if (roll < cum) return i;
            }
            return fallback;
        }
    }

    /// <summary>天气态常量(0x11C 的 V 载荷;SDF/表现层按此编号渲染)。</summary>
    public static class WeatherKind
    {
        public const byte Sunny = 0;  // 晴
        public const byte Rain = 1;   // 雨
        public const byte Snow = 2;   // 雪
        public const byte Storm = 3;  // 风暴
        public const byte Count = 4;
    }

    /// <summary>
    /// 天气采样(03 §3.14):当前天气态 + 温湿度。WorldCore 持有的天气状态即此结构。
    /// </summary>
    public readonly struct WeatherSample
    {
        /// <summary>天气态(<see cref="WeatherKind"/>)。</summary>
        public readonly byte Weather;

        /// <summary>气温(℃)。</summary>
        public readonly Fp32 Temperature;

        /// <summary>湿度(0..1)。</summary>
        public readonly Fp32 Humidity;

        public WeatherSample(byte weather, Fp32 temperature, Fp32 humidity)
        {
            Weather = weather;
            Temperature = temperature;
            Humidity = humidity;
        }
    }

    /// <summary>
    /// 节气天气倍率(M7+):雨/雪/风暴相对季节基准的整数百分比,100 = 不变。
    /// 只参与 <see cref="Calendar.AdvanceForTerm(ref RngStream, in WeatherSample, byte, int, in WeatherBias)"/>
    /// 的权重调制,不存储、不入存档。
    /// </summary>
    public readonly struct WeatherBias
    {
        public readonly int RainPct;
        public readonly int SnowPct;
        public readonly int StormPct;

        public WeatherBias(int rainPct, int snowPct, int stormPct)
        {
            RainPct = Math.Clamp(rainPct, 25, 200);
            SnowPct = Math.Clamp(snowPct, 25, 200);
            StormPct = Math.Clamp(stormPct, 25, 200);
        }

        /// <summary>中性倍率(四个状态都 100)。</summary>
        public static readonly WeatherBias Neutral = new WeatherBias(100, 100, 100);

        /// <summary>按天气态取倍率(晴固定 100)。</summary>
        public int PctFor(byte weather) => weather switch
        {
            WeatherKind.Rain => RainPct,
            WeatherKind.Snow => SnowPct,
            WeatherKind.Storm => StormPct,
            _ => 100,
        };
    }

    /// <summary>
    /// 天气转移矩阵表(03 §3.14):维度 [季节 4][气候 16][当前态 4][下一态 4],每行权重和 = 10000。
    /// 正式版由 ContentDB 从 curves 表加载;M0 用内置默认表(结构一致,替换无痛)。
    /// 只做索引查找,永不迭代(确定性)。
    /// </summary>
    public sealed class WeatherTable
    {
        // 默认表:由基础行按季节调制生成(见 BuildDefault)
        private static readonly WeatherTable _default = BuildDefault();

        // 气候编码 = 高半字节温度带(0..2)+ 低半字节湿度档(0..2),有效值 0x00..0x22。
        // 表按完整编码展开,避免 0x10/0x20 被 clamp 到同一行。
        private const int ClimateCount = 0x23;

        // 存储:展平一维数组,索引 [season][climate][from][to]。
        // 展平是为了 Row() 零拷贝返回 ReadOnlySpan(多维数组无法切片)。
        private readonly int[] _weights;

        /// <summary>M0 内置默认表(晴/雨/雪/风暴,温带气候)。</summary>
        public static WeatherTable Default => _default;

        private WeatherTable(int[] weights) { _weights = weights; }

        /// <summary>取 (season, climate, from) 行的 4 个权重(调用方只读遍历,行和 = 10000)。</summary>
        public ReadOnlySpan<int> Row(int season, int climate, byte fromWeather)
        {
            int s = Math.Clamp(season, 0, SimClock.SeasonCount - 1);
            int c = Math.Clamp(climate, 0, ClimateCount - 1);
            int f = Math.Clamp((int)fromWeather, 0, WeatherKind.Count - 1);
            return _weights.AsSpan(RowOffset(s, c, f), WeatherKind.Count);
        }

        /// <summary>
        /// 取行并按节气倍率缩放,输出和为 10000 的权重(确定性整数运算)。
        /// 步骤:逐态缩放(四舍五入)→ 最大余数归一到 10000;余数相同按状态序号升序。
        /// 晴的倍率固定 100,由 <see cref="WeatherBias.PctFor"/> 保证。
        /// </summary>
        public void RowBiased(int season, int climate, byte fromWeather, in WeatherBias bias, Span<int> dest)
        {
            ReadOnlySpan<int> baseRow = Row(season, climate, fromWeather);
            if (dest.Length < WeatherKind.Count)
            {
                baseRow.CopyTo(dest);
                return;
            }

            Span<long> scaled = stackalloc long[WeatherKind.Count];
            long sum = 0;
            for (int i = 0; i < WeatherKind.Count; i++)
            {
                long v = ((long)baseRow[i] * bias.PctFor((byte)i) + 50) / 100;
                scaled[i] = v;
                sum += v;
            }
            if (sum <= 0)
            {
                baseRow.CopyTo(dest);
                return;
            }

            Span<long> remainders = stackalloc long[WeatherKind.Count];
            int assigned = 0;
            for (int i = 0; i < WeatherKind.Count; i++)
            {
                long product = scaled[i] * 10000;
                dest[i] = (int)(product / sum);
                remainders[i] = product % sum;
                assigned += dest[i];
            }

            int rest = 10000 - assigned;
            while (rest > 0)
            {
                int best = -1;
                long bestRem = -1;
                for (int i = 0; i < WeatherKind.Count; i++)
                {
                    if (remainders[i] < 0) continue;
                    if (remainders[i] > bestRem)
                    {
                        bestRem = remainders[i];
                        best = i;
                    }
                }
                if (best < 0) break;
                dest[best]++;
                remainders[best] = -1;
                rest--;
            }
            if (rest > 0) dest[WeatherKind.Sunny] += rest;
        }

        private static int RowOffset(int s, int c, int f)
            => ((s * ClimateCount + c) * WeatherKind.Count + f) * WeatherKind.Count;

        /// <summary>
        /// 构造默认表:每个 (季节, 气候) 组合内,状态自保持概率高、跨态转移概率低;
        /// 冬季雪概率显著提高、夏季雨概率提高、风暴恒定低概率(仅潮湿档略高)。
        /// 数值为确定性常量,与文档 03 §3.14 的语义一致(行和 = 10000)。
        /// </summary>
        private static WeatherTable BuildDefault()
        {
            var w = new int[SimClock.SeasonCount * ClimateCount * WeatherKind.Count * WeatherKind.Count];
            Span<int> row = stackalloc int[WeatherKind.Count]; // 方法级单次 stackalloc,循环内复用(CA2014)

            for (int s = 0; s < SimClock.SeasonCount; s++)
            {
                for (int c = 0; c < ClimateCount; c++)
                {
                    int tempBand = (c >> 4) & 0xF;  // 0 寒 / 1 温 / 2 热
                    int humBand = c & 0xF;          // 0 干 / 1 中 / 2 湿

                    // 基础转移行:晴→雨 300 / 晴→雪 100 / 晴→风暴 50;雨/雪/风暴自保持 8500/9000/8000,回落晴。
                    // 雪只在温度基线 ≤ 冻结阈值时进入转移表:暖季/温带夏季权重为 0,避免"夏天飘雪"。
                    bool freezing = Calendar.TemperatureBaseline(s, c) <= Calendar.FreezingThreshold;
                    int rainBase = s == 1 ? 600 : 300;      // 夏多雨
                    int snowBase = 0;
                    if (freezing)
                        snowBase = s == 3 ? 1500 : (tempBand == 0 ? 800 : 100);
                    int stormBase = humBand == 2 ? 200 : 50;                   // 潮湿带风暴略多

                    // from=晴: [晴保持, 雨, 雪, 风暴]
                    row[WeatherKind.Sunny] = 10000 - rainBase - snowBase - stormBase;
                    row[WeatherKind.Rain] = rainBase;
                    row[WeatherKind.Snow] = snowBase;
                    row[WeatherKind.Storm] = stormBase;
                    WriteRow(w, s, c, WeatherKind.Sunny, row);

                    // from=雨: [晴, 雨保持, 雪, 风暴]
                    row[WeatherKind.Sunny] = 1500;
                    row[WeatherKind.Rain] = 10000 - 1500 - snowBase - 100;
                    row[WeatherKind.Snow] = snowBase;
                    row[WeatherKind.Storm] = 100;
                    WriteRow(w, s, c, WeatherKind.Rain, row);

                    // from=雪: [晴, 雨, 雪保持, 风暴]。非冻结时雪态退出到雨(不驻留)。
                    row[WeatherKind.Sunny] = freezing ? 1000 : 2000;
                    row[WeatherKind.Rain] = freezing ? 200 : 7950;
                    row[WeatherKind.Snow] = freezing ? 10000 - 1000 - 200 - 50 : 0;
                    row[WeatherKind.Storm] = 50;
                    WriteRow(w, s, c, WeatherKind.Snow, row);

                    // from=风暴: [晴, 雨, 雪, 风暴保持]
                    row[WeatherKind.Sunny] = 2000;
                    row[WeatherKind.Rain] = 500;
                    row[WeatherKind.Snow] = snowBase / 4;
                    row[WeatherKind.Storm] = 10000 - 2000 - 500 - row[WeatherKind.Snow];
                    WriteRow(w, s, c, WeatherKind.Storm, row);
                }
            }
            return new WeatherTable(w);
        }

        private static void WriteRow(int[] w, int s, int c, byte from, ReadOnlySpan<int> row)
        {
            row.CopyTo(w.AsSpan(RowOffset(s, c, from), WeatherKind.Count));
        }
    }

    /// <summary>运行期时钟配置读取接口(配置表覆盖 <see cref="SimClock"/> 默认值的入口)。</summary>
    public interface IClockConfig
    {
        /// <summary>1 游戏日 tick 数(默认 36000)。</summary>
        int TicksPerDay { get; }

        /// <summary>每季节游戏日数(默认 10)。</summary>
        int SeasonLenDays { get; }
    }
}
