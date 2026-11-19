using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 繁殖材料影响(03 §3.6 MaterialInfluence):指定位点替换为指定等位基因,带权重。
    /// 材料数组行序逐项按 weight 占比判定生效,后命中覆盖前命中(05 材料表语义)。
    /// </summary>
    public readonly struct MaterialInfluence
    {
        /// <summary>目标位点索引。</summary>
        public readonly byte Locus;
        /// <summary>替换等位基因索引。</summary>
        public readonly byte Allele;
        /// <summary>生效权重(≥0;0 = 恒不生效)。</summary>
        public readonly int Weight;

        public MaterialInfluence(byte locus, byte allele, int weight)
        {
            Locus = locus;
            Allele = allele;
            Weight = weight;
        }
    }

    /// <summary>
    /// GeneticsEngine(03 §3.6):作物与角色共用的二倍体孟德尔分离/重组、跨种族位点拼接与表现型展开。
    ///
    /// <para><b>基因组编码</b>(CompGenome.packedPairs):byte[] 打包位点对,每个等位基因
    /// 2 字节 (locusIdx, alleleIdx),二倍体每位点 4 字节;数组序 = 基因表 loci 行序,
    /// 禁止重排;位点/等位基因各 ≤255,超限 ContentDB 拒绝。</para>
    ///
    /// <para><b>确定性</b>:随机只来自传入 rng(调用方用实体"遗传"盐子流);同 rng 状态 +
    /// 同输入 → 同子代。亲代须 <see cref="Validate"/> 通过;位点数不等以母系为准。</para>
    /// </summary>
    public static class GeneticsEngine
    {
        /// <summary>显性关系常量(05 genes.loci.dominance)。</summary>
        public static class DominanceKind
        {
            /// <summary>显性:取低索引等位基因效应。</summary>
            public const byte Dominant = 0;
            /// <summary>隐性:取高索引等位基因效应。</summary>
            public const byte Recessive = 1;
            /// <summary>共显:取两等位基因效应的 Fp32 均值。</summary>
            public const byte Codominant = 2;
        }

        /// <summary>
        /// 基因组合法性校验:长度 = 位点数 × 4;每个等位基因索引在其位点等位基因数内。
        /// </summary>
        public static bool Validate(ReadOnlySpan<byte> genome, in GeneDto table)
        {
            if (genome.Length != table.Loci.Length * 4) return false;
            for (int i = 0; i < table.Loci.Length; i++)
            {
                int baseOffset = i * 4;
                if (genome[baseOffset] != i || genome[baseOffset + 2] != i) return false; // 位点序不可重排
                if (genome[baseOffset + 1] >= table.Loci[i].Alleles.Length
                    || genome[baseOffset + 3] >= table.Loci[i].Alleles.Length)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 二倍体杂交(03 §3.6 Cross):按位点序每对等位基因分别抽母/父一侧(自由组合);
        /// 随后材料影响按行序 weight 占比判定替换;随后逐位点按变异率随机换等位基因。
        /// 子代位点集 = 母系基因表;父系跨种族时按位点索引映射(无对应位点取默认等位基因 0),
        /// 并按母表跨种族扰动率(cross_perturb)对每个等位基因做随机扰动。
        /// </summary>
        public static byte[] Cross(ReadOnlySpan<byte> mother, ReadOnlySpan<byte> father, ref RngStream rng,
            ReadOnlySpan<MaterialInfluence> materials, in GeneDto motherTable, in GeneDto fatherTable)
        {
            int loci = motherTable.Loci.Length;
            byte[] child = new byte[loci * 4];

            // 跨种族扰动率(母表 cross_perturb 按父表句柄;同表或未配置 = 0,不消耗随机数)
            Fp32 perturb = Fp32.Zero;
            if (fatherTable.Id != 0 && fatherTable.Id != motherTable.Id
                && fatherTable.Id - 1 < motherTable.CrossPerturb.Length)
                perturb = Fp32.FromRatio(motherTable.CrossPerturb[fatherTable.Id - 1], 100);

            // M4 跨种族位点映射:母系位点 i → 父系位点;缺省 = 同位点下标。
            ReadOnlySpan<byte> fatherMap = default;
            if (fatherTable.Id != 0 && fatherTable.Id != motherTable.Id)
            {
                for (int i = 0; i < motherTable.CrossCompat.Length; i++)
                {
                    if (motherTable.CrossCompat[i].OtherGene == fatherTable.Id)
                    {
                        fatherMap = motherTable.CrossCompat[i].LocusMap;
                        break;
                    }
                }
            }

            for (int i = 0; i < loci; i++)
            {
                int off = i * 4;
                child[off] = (byte)i;
                child[off + 2] = (byte)i;

                // 1. 等位基因抽取:每位点两枚,分别 NextInt(0,2) 选母/父侧(自由组合)
                int motherAlleleCount = motherTable.Loci[i].Alleles.Length;
                child[off + 1] = PickAllele(mother, father, i, 0, ref rng, fatherMap, motherAlleleCount);
                child[off + 3] = PickAllele(mother, father, i, 1, ref rng, fatherMap, motherAlleleCount);

                // 2. 材料影响:按行序 weight 占比判定(累计权重后一次抽取;命中替换两枚为指定等位基因)
                ApplyMaterials(materials, i, ref rng, ref child[off + 1], ref child[off + 3], motherAlleleCount);

                // 3. 变异:逐位点 NextChance(mutation_rate),命中取该位点随机等位基因
                Fp32 rate = motherTable.Loci[i].MutationRate;
                if (rate.Raw > 0)
                {
                    if (rng.NextChance(rate.Raw, Fp32.OneRaw))
                        child[off + 1] = (byte)rng.NextInt(0, motherTable.Loci[i].Alleles.Length);
                    if (rng.NextChance(rate.Raw, Fp32.OneRaw))
                        child[off + 3] = (byte)rng.NextInt(0, motherTable.Loci[i].Alleles.Length);
                }

                // 4. 跨种族扰动:每个等位基因 NextChance(perturb) 随机换位点内等位基因
                if (perturb.Raw > 0)
                {
                    if (rng.NextChance(perturb.Raw, Fp32.OneRaw))
                        child[off + 1] = (byte)rng.NextInt(0, motherTable.Loci[i].Alleles.Length);
                    if (rng.NextChance(perturb.Raw, Fp32.OneRaw))
                        child[off + 3] = (byte)rng.NextInt(0, motherTable.Loci[i].Alleles.Length);
                }
            }
            return child;
        }

        /// <summary>
        /// 表现型展开(03 §3.6 Phenotype):按位点序展开显性关系——
        /// 显性取低索引等位基因效应;隐性取高索引;共显取两等位效应的 Fp32 均值。
        /// 输出属性修正(StatModifier),输出序 = 位点表序(确定性)。
        /// </summary>
        public static int Phenotype(ReadOnlySpan<byte> genome, in GeneDto table, Span<StatModifier> outMods)
        {
            int written = 0;
            for (int i = 0; i < table.Loci.Length && i * 4 + 3 < genome.Length; i++)
            {
                LocusDto locus = table.Loci[i];
                int off = i * 4;
                byte a1 = genome[off + 1];
                byte a2 = genome[off + 3];

                AlleleDto selected;
                if (locus.Dominance == DominanceKind.Codominant && locus.Alleles.Length > 0)
                {
                    // 共显:两等位效应逐条取均值合并(行序:先 a1 行序后 a2 行序,同键聚合取均值)
                    written = MergeCodominant(locus.Alleles[a1], locus.Alleles[a2], outMods, written);
                    continue;
                }

                int pick = locus.Dominance == DominanceKind.Recessive ? Math.Max(a1, a2) : Math.Min(a1, a2);
                if (pick < locus.Alleles.Length)
                {
                    selected = locus.Alleles[pick];
                    for (int m = 0; m < selected.TraitMods.Length && written < outMods.Length; m++)
                        outMods[written++] = selected.TraitMods[m];
                }
            }
            return written;
        }

        /// <summary>共显合并:两等位基因的修正按行序输出,同 StatKey 的加法修正合并为一条(先 a1 后 a2)。</summary>
        private static int MergeCodominant(in AlleleDto a, in AlleleDto b, Span<StatModifier> outMods, int written)
        {
            // 第一趟:a 全量输出
            for (int i = 0; i < a.TraitMods.Length && written < outMods.Length; i++)
                outMods[written++] = a.TraitMods[i];
            // 第二趟:b 按行序输出;同(StatKey, Mode)的 Add 修正与上一趟合并取均值(简单确定性合并)
            for (int i = 0; i < b.TraitMods.Length && written < outMods.Length; i++)
            {
                StatModifier m = b.TraitMods[i];
                int merged = FindMergeTarget(outMods, written, m);
                if (merged >= 0)
                {
                    StatModifier prev = outMods[merged];
                    outMods[merged] = new StatModifier(m.StatKey, (prev.Value + m.Value) / Fp32.FromInt(2), m.Mode);
                }
                else
                {
                    outMods[written++] = m;
                }
            }
            return written;
        }

        private static int FindMergeTarget(ReadOnlySpan<StatModifier> mods, int count, in StatModifier m)
        {
            for (int i = 0; i < count; i++)
                if (mods[i].StatKey == m.StatKey && mods[i].Mode == m.Mode) return i;
            return -1;
        }

        /// <summary>抽取单个等位基因:NextInt(0,2) 选母(0)/父(1)侧;父侧越界(跨种族位点缺失)取默认 0。</summary>
        private static byte PickAllele(ReadOnlySpan<byte> mother, ReadOnlySpan<byte> father, int locus, int slot,
            ref RngStream rng, ReadOnlySpan<byte> fatherMap, int motherAlleleCount)
        {
            int off = locus * 4 + slot * 2 + 1;
            int side = rng.NextInt(0, 2);
            if (side == 0) return mother[off];

            // 跨种族:母系位点 → 父系位点(0xFF/越界 = 无对应位点,取默认等位基因 0)。
            int fatherLocus = locus;
            if (fatherMap.Length > 0)
            {
                if (locus >= fatherMap.Length) return 0;
                fatherLocus = fatherMap[locus];
                if (fatherLocus == 0xFF) return 0;
            }
            int fatherOff = fatherLocus * 4 + slot * 2 + 1;
            byte allele = fatherOff < father.Length ? father[fatherOff] : (byte)0;
            // 子代须对母系基因表合法:父系等位基因超出母系该位点数量时退化为 0。
            return allele < motherAlleleCount ? allele : (byte)0;
        }

        /// <summary>材料影响:累计材料权重一次抽取(命中该材料则两枚等位基因都替换;总权重 0 = 不消耗随机数)。</summary>
        private static void ApplyMaterials(ReadOnlySpan<MaterialInfluence> materials, int locus, ref RngStream rng,
            ref byte allele1, ref byte allele2, int motherAlleleCount)
        {
            int total = 0;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i].Locus == locus && materials[i].Weight > 0) total += materials[i].Weight;
            if (total <= 0) return;

            int roll = rng.NextInt(0, total);
            int cum = 0;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i].Locus != locus || materials[i].Weight <= 0) continue;
                cum += materials[i].Weight;
                if (roll < cum)
                {
                    // 材料配置的等位基因必须落在母体位点范围内,否则子代基因非法。
                    if (materials[i].Allele >= motherAlleleCount) return;
                    allele1 = materials[i].Allele;
                    allele2 = materials[i].Allele;
                    return;
                }
            }
        }
    }
}
