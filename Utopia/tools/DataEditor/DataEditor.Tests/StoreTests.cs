using DataEditor.Core.Data;
using DataEditor.Core.Validation;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class StoreTests
    {
        [Fact]
        public void Store_加载现有内容库()
        {
            ContentStore store = ContentStore.Load(TestPaths.Options());
            Assert.True(store.GetTable("items").Rows.Count >= 100);
            Assert.True(store.GetTable("passives").Rows.Count > 0);
            Assert.Equal(3, store.GetTable("towns").Rows.Count);
            Assert.True(store.GetTable("skills").Rows.Count > 0);
            Assert.Equal(24, store.GetTable("calendar").Rows.Count);
            Assert.Equal(24, store.GetTable("market").Rows.Count);
            Assert.Equal(4, store.GetTable("newspaper").Rows.Count);
            Assert.Single(store.GetTable("constants").Rows);
            foreach (ValidationIssue issue in store.LoadIssues.Issues)
            {
                if (issue.IsError)
                    Assert.Fail(issue.Display);
            }
        }

        [Fact]
        public void Store_现有内容Schema校验无错误()
        {
            ContentStore store = ContentStore.Load(TestPaths.Options());
            ValidationReport report = SchemaValidator.ValidateAll(store);
            foreach (ValidationIssue issue in report.Issues)
            {
                if (issue.IsError)
                    Assert.Fail(issue.Display);
            }
        }

        [Fact]
        public void Store_现有内容SimCore校验通过()
        {
            ContentStore store = ContentStore.Load(TestPaths.Options());
            ValidationReport report = store.ValidateWithSim();
            foreach (ValidationIssue issue in report.Issues)
            {
                if (issue.IsError)
                    Assert.Fail(issue.Display);
            }
        }
    }
}
