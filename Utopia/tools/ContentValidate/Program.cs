using System;
using System.IO;
using SimCore.Content;

namespace ContentValidate
{
    /// <summary>
    /// 数据表校验 CLI:content-validate [dataDir]
    /// 退出码:0 = 通过;1 = 校验失败(列出全部错误);2 = 参数/路径错误。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string dataDir = args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

            if (!Directory.Exists(dataDir))
            {
                Console.Error.WriteLine($"content-validate: 数据目录不存在: {dataDir}");
                return 2;
            }

            try
            {
                ContentDB db = ContentDB.Load(dataDir);
                if (db.Errors.Count > 0)
                {
                    Console.Error.WriteLine($"content-validate: 失败,{db.Errors.Count} 项错误:");
                    for (int i = 0; i < db.Errors.Count; i++)
                        Console.Error.WriteLine($"  [{i + 1}] {db.Errors[i]}");
                    return 1;
                }

                Console.WriteLine($"content-validate: OK ({dataDir})");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("content-validate: 异常: " + ex);
                return 1;
            }
        }
    }
}
