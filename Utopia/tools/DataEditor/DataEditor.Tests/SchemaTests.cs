using System.Linq;
using DataEditor.Core.Schema;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class SchemaTests
    {
        [Fact]
        public void Schema_加载全部表且无重复键()
        {
            SchemaDocument schema = SchemaLoader.Load(TestPaths.SchemaPath);
            Assert.True(schema.Tables.Count >= 38, "表数量不足: " + schema.Tables.Count);
            Assert.Equal(schema.Tables.Count,
                schema.Tables.Select(t => t.Key).Distinct().Count());
            Assert.Contains("items", schema.ByKey.Keys);
            Assert.Contains("skills", schema.ByKey.Keys);
            Assert.Contains("towns", schema.ByKey.Keys);
            Assert.Contains("calendar", schema.ByKey.Keys);
            Assert.Contains("fusions", schema.ByKey.Keys);
            Assert.Contains("constants", schema.ByKey.Keys);
        }

        [Fact]
        public void Schema_枚举与引用目标存在()
        {
            SchemaDocument schema = SchemaLoader.Load(TestPaths.SchemaPath);
            foreach (TableSchema table in schema.Tables)
            {
                foreach (FieldSchema field in table.Fields)
                {
                    if (field.EnumRef != null)
                        Assert.True(schema.Enums.ContainsKey(field.EnumRef), field.EnumRef);
                    if (field.RefTable != null)
                        Assert.True(schema.ByKey.ContainsKey(field.RefTable), field.RefTable);
                }
            }
        }
    }
}
