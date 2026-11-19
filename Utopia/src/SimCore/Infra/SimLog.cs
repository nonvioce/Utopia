using System;

namespace SimCore.Infra
{
    /// <summary>
    /// SimCore 统一日志(01 §1.11:非法请求"丢弃 + 开发日志"中的日志即此)。
    ///
    /// <para>确定性纪律:不使用 DateTime/环境读取(架构 R-04);调用方显式传入 tick,
    /// 日志只用于开发期观察,不影响模拟状态。</para>
    /// <para>实现:有界环形缓冲(512 条)供开发面板/崩溃转储读取;同步输出到 <see cref="Sink"/>
    /// (默认 stderr,Game.dll 可替换为 Godot 日志)。Error 级别不受 <see cref="MinLevel"/> 过滤。</para>
    /// </summary>
    public static class SimLog
    {
        /// <summary>日志级别,数值越大越严重。</summary>
        public enum Level : byte { Debug = 0, Info = 1, Warning = 2, Error = 3 }

        /// <summary>环形缓冲容量:开发面板最多回看这么多条。</summary>
        private const int RingCapacity = 512;

        /// <summary>运行期可调的最低输出级别(低于此级别的 Debug/Info/Warning 被丢弃;Error 恒输出)。</summary>
        public static Level MinLevel { get; set; } = Level.Info;

        /// <summary>输出槽:默认写 stderr;表现层可替换(如写入 Godot 控制台)。属性形式保持日志注入点可写。</summary>
        public static Action<Level, string>? Sink { get; set; }

        private static readonly string?[] _ring = new string?[RingCapacity];
        private static int _head;      // 下一条写入位置
        private static int _count;     // 当前缓冲条数(≤ RingCapacity)

        /// <summary>各级别累计计数(开发面板显示,含被 MinLevel 过滤前的计数口径不同:这里只计实际写入)。</summary>
        public static readonly int[] LevelCounts = new int[4];

        /// <summary>写入一条日志(带级别前缀)。</summary>
        public static void Write(Level level, string message)
        {
            if (level < MinLevel && level != Level.Error) return;

            string line = $"[{level}] {message}";
            (Sink ?? DefaultSink)(level, line);

            // 环形缓冲:满则覆盖最旧
            _ring[_head] = line;
            _head = (_head + 1) % RingCapacity;
            if (_count < RingCapacity) _count++;
            LevelCounts[(int)level]++;
        }

        public static void Debug(string message) => Write(Level.Debug, message);
        public static void Info(string message) => Write(Level.Info, message);
        public static void Warn(string message) => Write(Level.Warning, message);
        public static void Error(string message) => Write(Level.Error, message);

        /// <summary>最近若干条日志,按时间序回放(环形缓冲定序读取,无 HashSet 迭代)。</summary>
        /// <param name="max">最多返回条数。</param>
        public static string[] Recent(int max)
        {
            if (_count == 0 || max <= 0) return Array.Empty<string>();
            int n = Math.Min(_count, max);
            string[] result = new string[n];
            int start = (_head - n + RingCapacity) % RingCapacity; // 最近 n 条中最早的一条
            for (int i = 0; i < n; i++)
            {
                int idx = (start + i) % RingCapacity;
                result[i] = _ring[idx] ?? string.Empty;
            }
            return result;
        }

        /// <summary>清空缓冲与计数(测试夹具复用)。</summary>
        public static void Clear()
        {
            Array.Clear(_ring, 0, RingCapacity);
            _head = 0;
            _count = 0;
            Array.Clear(LevelCounts, 0, LevelCounts.Length);
        }

        private static void DefaultSink(Level level, string line)
        {
            Console.Error.WriteLine(line);
        }
    }
}
