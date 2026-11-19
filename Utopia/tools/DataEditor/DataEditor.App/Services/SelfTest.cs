using System;
using DataEditor.Core.Data;
using DataEditor.Core.Validation;

namespace DataEditor.App.Services
{
    /// <summary>无窗口冒烟：加载 Schema/全库并跑校验，供构建后快速验收。</summary>
    public static class SelfTest
    {
        public static int Run(ContentStoreOptions options)
        {
            try
            {
                ContentStore store = ContentStore.Load(options);
                Console.WriteLine($"DataEditor selftest: data={store.DataRoot}");
                Console.WriteLine($"tables={store.Tables.Count}");
                foreach (TableData table in store.Tables)
                    Console.WriteLine($"  {table.Schema.Key}: {table.Rows.Count}");
                ValidationReport schema = SchemaValidator.ValidateAll(store);
                ValidationReport sim = store.ValidateWithSim();
                int errors = CountErrors(schema) + CountErrors(sim) + CountErrors(store.LoadIssues);
                Console.WriteLine($"load_errors={CountErrors(store.LoadIssues)} schema_errors={CountErrors(schema)} sim_errors={CountErrors(sim)}");
                return errors == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("selftest failed: " + ex);
                return 2;
            }
        }

        private static int CountErrors(ValidationReport report)
        {
            int count = 0;
            foreach (ValidationIssue issue in report.Issues)
            {
                if (issue.IsError)
                {
                    count++;
                    Console.Error.WriteLine(issue.Display);
                }
            }
            return count;
        }
    }
}
