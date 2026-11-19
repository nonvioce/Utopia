using System;
using System.Text.Json.Nodes;
using DataEditor.App.Services;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;
using Xunit;

namespace DataEditor.Tests
{
    public sealed class FieldValueCodecTests
    {
        private static FieldSchema Field(string key, FieldType type) => new FieldSchema
        {
            Key = key,
            Label = key,
            Type = type,
        };

        [Fact]
        public void 整数与浮点_字符串互转()
        {
            var obj = new JsonObject();
            FieldValueCodec.SetText(obj, Field("n", FieldType.Int), "12");
            Assert.Equal(12, (int)obj["n"]!.GetValue<long>());
            Assert.Equal("12", FieldValueCodec.GetText(obj, Field("n", FieldType.Int)));

            FieldValueCodec.SetText(obj, Field("f", FieldType.Fp32), "1.25");
            Assert.Equal("1.25", obj["f"]!.GetValue<string>());
        }

        [Fact]
        public void 布尔与数组()
        {
            var obj = new JsonObject();
            FieldValueCodec.SetText(obj, Field("b", FieldType.Bool), "true");
            Assert.True(obj["b"]!.GetValue<bool>());

            FieldValueCodec.SetText(obj, Field("a", FieldType.IntArray), "[1,2,3]");
            Assert.Equal(3, (obj["a"] as JsonArray)!.Count);
            JsonNode? round = JsonIO.Parse(FieldValueCodec.GetText(obj, Field("a", FieldType.IntArray)));
            Assert.Equal(3, (round as JsonArray)!.Count);
        }

        [Fact]
        public void 非法数值_抛出中文异常()
        {
            var obj = new JsonObject();
            Assert.Throws<FormatException>(() =>
                FieldValueCodec.SetText(obj, Field("n", FieldType.Int), "abc"));
            Assert.Throws<FormatException>(() =>
                FieldValueCodec.SetText(obj, Field("a", FieldType.IntArray), "{}"));
        }

        [Fact]
        public void 空值_可选字段移除_必填字段拒绝()
        {
            var obj = new JsonObject { ["n"] = 1 };
            FieldValueCodec.SetText(obj, Field("n", FieldType.Int), "");
            Assert.False(obj.ContainsKey("n"));

            var required = Field("n", FieldType.Int);
            required.Required = true;
            Assert.Throws<FormatException>(() => FieldValueCodec.SetText(new JsonObject(), required, ""));
        }
    }
}
