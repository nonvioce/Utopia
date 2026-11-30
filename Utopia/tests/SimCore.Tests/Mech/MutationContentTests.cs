using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>
    /// B5-f 变异内容扩充:新增 6 条(纯属性 2 / 条件 2 / 被动 2)全部可加载、句柄唯一;
    /// 全表加权抽样覆盖所有条目,且频次随 weight 增大。
    /// </summary>
    public class MutationContentTests
    {
        private const ushort HandleScanLimit = 256;

        private static readonly string[] NewMutationIds =
        {
            "mutation:boulder_bones",
            "mutation:cloud_step",
            "mutation:blood_moon",
            "mutation:ember_heart",
            "mutation:stone_skin",
            "mutation:beast_blood",
        };

        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static ContentDB Load() => ContentDB.Load(DataDir());

        private static List<ushort> Handles(ContentDB content)
        {
            var list = new List<ushort>();
            for (ushort h = 1; h < HandleScanLimit; h++)
                if (content.TryGetMutation(h, out _)) list.Add(h);
            return list;
        }

        [Fact]
        public void 变异内容_新增六条全部可加载且句柄唯一()
        {
            ContentDB content = Load();
            Assert.Empty(content.Errors);

            var handles = new HashSet<ushort>();
            for (int i = 0; i < NewMutationIds.Length; i++)
            {
                ushort handle = content.MutationIdOf(NewMutationIds[i]);
                Assert.NotEqual((ushort)0, handle);
                Assert.True(handles.Add(handle), $"句柄重复:{NewMutationIds[i]} → {handle}");
                Assert.True(content.TryGetMutation(handle, out MutationDto dto));
                Assert.Equal(NewMutationIds[i], dto.StringId);
                Assert.Equal(handle, dto.Id);
            }
            Assert.Equal(NewMutationIds.Length, handles.Count);

            // 被动型 2 条:走通用 passives 解析路径,引用解析为非 0 被动句柄。
            Assert.True(content.TryGetMutation(content.MutationIdOf("mutation:stone_skin"), out MutationDto stone));
            // 被动句柄必须真的解析成非 0 句柄;空数组/0 句柄都说明引用没接上。
            Assert.NotEqual(0u, stone.Passives[0]);
            Assert.True(content.TryGetMutation(content.MutationIdOf("mutation:beast_blood"), out MutationDto beast));
            Assert.NotEqual(0u, beast.Passives[0]);

            // 条件型 2 条:阈值来自数据(50% / 15%)。
            Assert.True(content.TryGetMutation(content.MutationIdOf("mutation:blood_moon"), out MutationDto moon));
            Assert.Equal(50, moon.HpBelowPercent);
            Assert.True(content.TryGetMutation(content.MutationIdOf("mutation:ember_heart"), out MutationDto ember));
            Assert.Equal(15, ember.HpBelowPercent);
        }

        [Fact]
        public void 变异内容_权重随机覆盖全部条目()
        {
            ContentDB content = Load();
            List<ushort> all = Handles(content);
            // 钉死条目数:增删变异必须同批改这里与内容手册,防止「少加载了条目仍全绿」。
            Assert.Equal(13, all.Count);

            const int draws = 10000;
            var hits = new Dictionary<ushort, int>();
            var ctx = new MutationContext(0, 0, 1, null, 0, null);
            RngStream rng = RngStream.Create(20261123);
            for (int i = 0; i < draws; i++)
            {
                ushort h = MutationTable.RollWeighted(ref rng, in ctx, content);
                Assert.NotEqual((ushort)0, h);
                hits.TryGetValue(h, out int n);
                hits[h] = n + 1;
            }

            // 每条(含新增 6 条)至少被抽中一次,且没有抽到表外句柄。
            for (int i = 0; i < all.Count; i++)
            {
                Assert.True(hits.ContainsKey(all[i]) && hits[all[i]] > 0,
                    $"变异句柄 {all[i]} 权重抽样未被抽中");
            }
            Assert.Equal(all.Count, hits.Count);

            // 频次与 weight 成比例:权重 5 的条目合计出现次数 > 权重 1 的条目。
            int weightFive = 0, weightOne = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Assert.True(content.TryGetMutation(all[i], out MutationDto m));
                hits.TryGetValue(all[i], out int n);
                if (m.Weight == 5) weightFive += n;
                if (m.Weight == 1) weightOne += n;
            }
            Assert.True(weightOne > 0, "权重 1 的条目应被抽中");
            Assert.True(weightFive > weightOne, $"权重 5 合计 {weightFive} 应大于权重 1 的 {weightOne}");
        }
    }
}
