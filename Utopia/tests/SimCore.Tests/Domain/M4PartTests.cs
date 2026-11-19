using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 物品部件代码层:可选 parts 表、物品 parts 引用、属性合并(数据由测试临时注入)。</summary>
    public class M4PartTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_part_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        [Fact]
        public void 部件表_物品引用与属性合并()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string partDir = Path.Combine(data, "parts");
                Directory.CreateDirectory(partDir);
                File.WriteAllText(Path.Combine(partDir, "test_blade.json"),
                    "{\n" +
                    "  \"id\": \"part:test_blade\", \"handle\": 1, \"name_key\": \"part.test_blade\",\n" +
                    "  \"slot\": \"blade\", \"material\": \"iron\",\n" +
                    "  \"stat_contrib\": [ { \"stat\": \"attack\", \"add\": \"4\" } ]\n" +
                    "}\n");
                File.WriteAllText(Path.Combine(data, "items", "test_sword.json"),
                    "{\n" +
                    "  \"id\": \"item:test_sword\", \"handle\": 200, \"name_key\": \"item.test_sword\",\n" +
                    "  \"main_category\": \"equipment\", \"equip_slot\": \"weapon\", \"stack_size\": 1,\n" +
                    "  \"stat_contrib\": [ { \"stat\": \"attack\", \"add\": \"6\" } ],\n" +
                    "  \"parts\": [\"part:test_blade\"], \"price_base\": \"10\"\n" +
                    "}\n");

                SimEngine engine = SimEngine.Create(data, 20261030);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));

                Assert.Equal(1, engine.Content.PartCount);
                ushort part = engine.Content.PartIdOf("part:test_blade");
                Assert.NotEqual((ushort)0, part);
                Assert.True(engine.Content.TryGetPart(part, out PartDto partDto));
                Assert.Equal("blade", partDto.Slot);
                Assert.Equal("iron", partDto.Material);

                ushort sword = engine.Content.ItemIdOf("item:test_sword");
                Assert.NotEqual((ushort)0, sword);
                Assert.True(engine.Content.TryGetItem(sword, out ItemDto item));
                Assert.Single(item.PartRefs);
                Assert.Equal(part, item.PartRefs[0]);
                int attackAdd = 0;
                for (int i = 0; i < item.StatContrib.Length; i++)
                    if (item.StatContrib[i].StatKey == (ushort)StatKey.Attack)
                        attackAdd += item.StatContrib[i].Value.ToIntRounded();
                Assert.Equal(10, attackAdd);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
