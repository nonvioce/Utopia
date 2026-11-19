using Xunit;

namespace SimCore.Tests
{
    /// <summary>
    /// 性能门禁测试集合:串行执行,避免与其它并行测试争用 CPU 造成预算误判
    /// (QA-PERF-003/004;单独运行实测值见文档)。
    /// </summary>
    [CollectionDefinition("PerfSerial", DisableParallelization = true)]
    public sealed class PerfSerial
    {
    }
}
