using System;

namespace SimCore.Infra
{
    /// <summary>
    /// SimCore 内部不变量破坏时抛出的异常(01 §1.11 错误处理约定)。
    ///
    /// <para>抛出场景:定点数溢出、除以零、区间非法、ECS 存储不变量破坏等"模拟层自身逻辑错误"。
    /// 主循环捕获后做崩溃转储并提示发送存档,绝不回滚吞掉——确定性模拟宁可崩溃,
    /// 也不在错误的数值上继续运行。</para>
    ///
    /// <para>注意与"校验拒绝"的区别:玩家非法命令/请求走校验拒绝(丢弃 + 开发日志,不崩溃),
    /// 只有模拟层内部不变量破坏才抛本异常(01 §1.11 第三行)。</para>
    /// </summary>
    public sealed class SimException : Exception
    {
        /// <summary>异常发生时所在 tick(0 表示未知/非 tick 上下文),崩溃转储用。</summary>
        public ulong Tick { get; }

        public SimException() { }

        public SimException(string message) : base(message) { }

        public SimException(string message, ulong tick) : base(message) { Tick = tick; }

        public SimException(string message, Exception inner) : base(message, inner) { }
    }
}
