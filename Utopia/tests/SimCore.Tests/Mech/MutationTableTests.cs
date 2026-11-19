using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>MutationTable(03 §3.15):四类抽取、排除已持有、遗传继承、治疗反查、效果描述。</summary>
    public class MutationTableTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static ContentDB Load() => ContentDB.Load(DataDir());

        private static List<MutationDto> Mutations(ContentDB content)
        {
            var list = new List<MutationDto>();
            for (ushort h = 1; content.TryGetMutation(h, out MutationDto m); h++) list.Add(m);
            return list;
        }

        [Fact]
        public void RollMutation_ByCategoryAndExclusion()
        {
            ContentDB content = Load();
            var mutations = Mutations(content);
            Assert.NotEmpty(mutations);

            var ctx = new MutationContext(0, 0, 1, null, 0, null);
            RngStream rng = RngStream.Create(777);

            // 环境类只有 iron_blood
            MutationDto env = mutations.Find(m => m.Category == MutationCategory.Env);
            Assert.True(env.Id != 0);
            for (int i = 0; i < 20; i++)
                Assert.Equal(env.Id, MutationTable.RollMutation(ref rng, MutationCategory.Env, in ctx, content));

            // 药物类:无药物 = 不消耗随机数、返回 0
            RngStream probe = rng;
            var drugCtx = new MutationContext(0, 0, 1, null, 0, null);
            Assert.Equal(0, MutationTable.RollMutation(ref probe, MutationCategory.Drug, in drugCtx, content));
            Assert.Equal(rng.State, probe.State);

            var drugCtx2 = new MutationContext(0, 0, 1, null, content.ItemIdOf("item:herbal_salve"), null);
            MutationDto drug = mutations.Find(m => m.Category == MutationCategory.Drug);
            Assert.Equal(drug.Id, MutationTable.RollMutation(ref rng, MutationCategory.Drug, in drugCtx2, content));

            // 排除已持有:把随机类全部排除 → 0 且不耗随机
            var randomIds = mutations.FindAll(m => m.Category == MutationCategory.Random);
            ushort[] existing = new ushort[randomIds.Count];
            for (int i = 0; i < existing.Length; i++) existing[i] = randomIds[i].Id;
            var exhausted = new MutationContext(0, 0, 1, null, 0, existing);
            RngStream probe2 = rng;
            Assert.Equal(0, MutationTable.RollMutation(ref probe2, MutationCategory.Random, in exhausted, content));
            Assert.Equal(rng.State, probe2.State);

            // 随机类可命中
            int hits = 0;
            for (int i = 0; i < 50; i++)
                if (MutationTable.RollMutation(ref rng, MutationCategory.Random, in ctx, content) != 0) hits++;
            Assert.True(hits > 0);
        }

        [Fact]
        public void RollHeredity_InheritsParentMutationOrFallsBackToRandom()
        {
            ContentDB content = Load();
            var mutations = Mutations(content);
            MutationDto heredity = mutations.Find(m => m.Category == MutationCategory.Heredity);
            Assert.True(heredity.Id != 0);

            var ctx = new MutationContext(0, 0, 1, new[] { heredity.Id }, 0, null);
            RngStream rng = RngStream.Create(2026);
            bool inherited = false;
            for (int i = 0; i < 200 && !inherited; i++)
                inherited = MutationTable.RollHeredity(ref rng, in ctx, content) == heredity.Id;
            Assert.True(inherited, "200 次遗传判定应至少继承一次");

            // 已持有 → 跳过遗传,回退随机表
            var owned = new MutationContext(0, 0, 1, new[] { heredity.Id }, 0, new[] { heredity.Id });
            RngStream rng2 = RngStream.Create(9);
            for (int i = 0; i < 20; i++)
                Assert.NotEqual(heredity.Id, MutationTable.RollHeredity(ref rng2, in owned, content));
        }

        [Fact]
        public void CureAndDescribe()
        {
            ContentDB content = Load();
            var mutations = Mutations(content);
            MutationDto curable = mutations.Find(m => m.CureItemId != 0);
            Assert.True(curable.Id != 0);

            Assert.True(MutationTable.TryGetCure(curable.Id, content, out ushort cure));
            Assert.Equal(curable.CureItemId, cure);

            // M4:变异治疗内容铺量——当前全部变异都配置了治疗道具。
            for (int i = 0; i < mutations.Count; i++)
                Assert.True(MutationTable.TryGetCure(mutations[i].Id, content, out _),
                    $"变异 {mutations[i].Id} 应可被药物治疗");
            Assert.False(MutationTable.TryGetCure(65000, content, out _));

            Span<StatModifier> mods = stackalloc StatModifier[8];
            Span<uint> passives = stackalloc uint[4];
            (int sm, int pr) = MutationTable.Describe(curable.Id, content, mods, passives);
            Assert.Equal(curable.StatEffects.Length, sm);
            Assert.Equal(0, pr);
            Assert.Equal((0, 0), MutationTable.Describe(65000, content, mods, passives));
        }
    }
}
