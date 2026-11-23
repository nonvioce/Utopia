using System;

namespace SimCore.Infra
{
    /// <summary>
    /// RngStream:xorshift128+ 确定性随机流(T-04,算法细节见 03 §3.1)。
    ///
    /// <para><b>确定性保证</b>:全部为纯位运算(模 2^64 回绕),与平台、编译器、运行时无关;
    /// <see cref="Fork"/> 与 Next 不触碰任何共享状态;遍历顺序全部来自调用方传入的数组行序
    /// (加权抽取禁字典)。同一状态序列 → 逐位相同的输出序列(ADR-0003)。</para>
    ///
    /// <para><b>实体流分配</b>:实体创建时 worldSeed.Fork(entityId + 用途盐),伤害暴击/掉落/遗传/
    /// 变异各有独立盐(见 <see cref="RngSalts"/>),互不干扰;同实体同用途只 Fork 一次。
    /// 父流(世界流)不入存档——启动由世界种子重建;实体流随实体存档,读档经
    /// <see cref="FromState"/> 恢复后序列逐位续接。</para>
    ///
    /// <para>状态为 2×u64 共 16 字节,可序列化(<see cref="State"/>)。</para>
    /// </summary>
    public struct RngStream
    {
        // ==================== SplitMix64 常量 ====================

        /// <summary>黄金比例奇数常量(SplitMix64 步进增量)。</summary>
        private const ulong Golden = 0x9E3779B97F4A7C15;

        /// <summary>SplitMix64 第一混洗乘数。</summary>
        private const ulong MulA = 0xBF58476D1CE4E5B9;

        /// <summary>SplitMix64 第二混洗乘数。</summary>
        private const ulong MulB = 0x94D049BB133111EB;

        // ==================== 状态 ====================

        private ulong _s0;
        private ulong _s1;

        private RngStream(ulong s0, ulong s1)
        {
            _s0 = s0;
            _s1 = s1;
        }

        // ==================== 构造 ====================

        /// <summary>
        /// 由世界种子创建根流:SplitMix64 两步暖机,把任意种子(含 0 与相邻值)
        /// 充分混淆成全状态空间(直接拿裸种子当 xorshift 状态会有大量零位,输出质量差)。
        /// </summary>
        public static RngStream Create(ulong seed)
        {
            ulong z = seed + Golden;
            z = (z ^ (z >> 30)) * MulA;
            z = (z ^ (z >> 27)) * MulB;
            ulong s0 = z ^ (z >> 31);

            z = s0 + Golden;
            z = (z ^ (z >> 30)) * MulA;
            z = (z ^ (z >> 27)) * MulB;
            ulong s1 = z ^ (z >> 31);

            if ((s0 | s1) == 0) { s0 = Golden; s1 = 1; } // 全零状态会永远输出 0,防御性换入固定非零状态
            return new RngStream(s0, s1);
        }

        /// <summary>
        /// 读档续接(03 §3.1):按存档状态原样恢复,输出序列与存盘点逐位续接。
        /// 全零状态是损坏存档的标志(xorshift 会永远输出 0),抛 <see cref="SimException"/>。
        /// </summary>
        public static RngStream FromState(ulong s0, ulong s1)
        {
            if ((s0 | s1) == 0)
                throw new SimException("RngStream.FromState 收到全零状态(存档损坏?)");
            return new RngStream(s0, s1);
        }

        // ==================== 派生 ====================

        /// <summary>
        /// 派生子流:父流状态保持不变,子流 = 父状态与 salt 的 SplitMix64 混淆值混合(03 §3.1)。
        /// 不同 salt 得到统计独立的子流;同 salt 同父状态得到相同子流(确定性)。
        /// </summary>
        public RngStream Fork(ulong salt)
        {
            ulong z = salt + Golden;
            z = (z ^ (z >> 30)) * MulA;
            z = (z ^ (z >> 27)) * MulB;
            z ^= z >> 31;

            ulong c0 = _s0 ^ z;
            ulong c1 = ((_s1 << 17) | (_s1 >> 47)) ^ z; // rotl(_s1, 17)
            if ((c0 | c1) == 0) { c0 = Golden; c1 = 1; }
            return new RngStream(c0, c1);
        }

        // ==================== 抽取 ====================

        /// <summary>xorshift128+ 核心一步:返回 s1 + y(模 2^64)。</summary>
        public ulong NextU64()
        {
            ulong x = _s0, y = _s1;
            _s0 = y;
            x ^= x << 23;
            _s1 = x ^ y ^ (x >> 17) ^ (y >> 26);
            return _s1 + y;
        }

        /// <summary>取高 32 位(低位线性度略差,xorshift128+ 惯例用高半区)。</summary>
        public uint NextU32() => (uint)(NextU64() >> 32);

        /// <summary>
        /// [min, max) 均匀整数:拒绝采样消除模偏差(03 §3.1)。
        /// 区间非法(max &lt;= min)抛 <see cref="SimException"/>。
        /// </summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                throw new SimException($"RngStream.NextInt 区间非法:[{minInclusive}, {maxExclusive})");

            // 差按 uint 回绕语义计算:min=-2^31, max=2^31-1 时得到 2^32-1,恰好覆盖全区间
            uint range = (uint)(maxExclusive - minInclusive);

            // 丢弃 [0, threshold) 的高区偏差值,使 r % range 严格均匀
            uint threshold = (0u - range) % range;
            uint r;
            do { r = NextU32(); } while (r < threshold);

            return minInclusive + (int)(r % range);
        }

        /// <summary>
        /// num/den 概率判定:返回 true 的概率恰为 num/den。
        /// 边界:num ≤ 0 恒 false、num ≥ den 恒 true,两者均不消耗随机数(03 §3.6:变异率=0 时不消耗)。
        /// den ≤ 0 抛 <see cref="SimException"/>。
        /// </summary>
        public bool NextChance(int num, int den)
        {
            if (den <= 0) throw new SimException($"RngStream.NextChance 分母非法:{den}");
            if (num <= 0) return false;
            if (num >= den) return true;
            return NextInt(0, den) < num;
        }

        /// <summary>
        /// 加权抽取:按数组<b>行序</b>遍历权重(禁字典,顺序即契约),负权视为 0;
        /// 权重全零返回 -1。总量可超 int.MaxValue(long 路径),一次拒绝采样定位(03 §3.1)。
        /// </summary>
        public int NextWeighted(ReadOnlySpan<int> weights)
        {
            long total = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                int w = weights[i];
                if (w > 0) total += w;
            }
            if (total == 0) return -1;

            // 抽取值 x ∈ [0, total)
            long x = total > int.MaxValue
                ? (long)NextLong((ulong)total)
                : NextInt(0, (int)total);

            // 同一行序累加定位:首个 cum &gt; x 的下标(与求和序一致,必命中)
            long cum = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                int w = weights[i];
                if (w <= 0) continue;
                cum += w;
                if (x < cum) return i;
            }

            // 不可达:同一行序求和与定位,x &lt; total 必在途中命中
            throw new SimException("RngStream.NextWeighted 定位失败(内部不变量破坏)");
        }

        /// <summary>
        /// [0, range) 均匀 64 位抽取:与 <see cref="NextInt"/> 同构的拒绝采样(range 已保证 &gt; 0)。
        /// 加权总量超 int.MaxValue 时使用(03 §3.1)。
        /// </summary>
        public ulong NextLong(ulong rangeExclusive)
        {
            if (rangeExclusive == 0)
                throw new SimException("RngStream.NextLong 区间非法:[0, 0)");
            ulong threshold = (0ul - rangeExclusive) % rangeExclusive;
            ulong r;
            do { r = NextU64(); } while (r < threshold);
            return r % rangeExclusive;
        }

        // ==================== 状态访问 ====================

        /// <summary>当前状态(存档序列化用,两 u64 小端共 16 字节)。</summary>
        public (ulong S0, ulong S1) State => (_s0, _s1);

        // ==================== 内部 ====================
    }

    /// <summary>
    /// 子流用途盐常量(03 §3.1):实体子流 = worldSeed.Fork(entityId.Value ^ 用途盐)。
    /// 盐值固定、跨版本不变——改了会导致既有存档的随机序列漂移。
    /// 同实体同用途只 Fork 一次(由域模块缓存子流实例)。
    /// </summary>
    public static class RngSalts
    {
        /// <summary>伤害暴击判定(CombatCore 平 A/技能)。</summary>
        public const ulong Crit = 0x4352495400000001;

        /// <summary>掉落表抽取(CombatCore 击杀掉落)。</summary>
        public const ulong Loot = 0x4C4F4F5400000002;

        /// <summary>遗传重组(GeneticsEngine.Cross)。</summary>
        public const ulong Genetics = 0x47454E4500000003;

        /// <summary>变异抽取(MutationTable.RollMutation)。</summary>
        public const ulong Mutation = 0x4D55544100000004;

        /// <summary>被动效果判定(chance 原语/随机条件)。</summary>
        public const ulong Passive = 0x5041535300000005;

        /// <summary>AI 效用决策打破同分。</summary>
        public const ulong Ai = 0x4149434F00000006;

        /// <summary>驯服/逃逸判定(BreedCore)。</summary>
        public const ulong Tame = 0x54414D4500000007;

        /// <summary>虫害爆发抽取(FarmCore)。</summary>
        public const ulong Pest = 0x5045535400000008;

        /// <summary>天气马尔可夫转移(WorldCore 天气流)。</summary>
        public const ulong Weather = 0x5745415400000009;

        /// <summary>采集产出抽取(GatheringCore 0x1C0,v0.3)。</summary>
        public const ulong GatherLoot = 0x474154480000000A;

        /// <summary>繁殖重组(BreedCore 0x150)。</summary>
        public const ulong Breed = 0x425245440000000B;

        /// <summary>逃逸判定(BreedCore)。</summary>
        public const ulong Escape = 0x455343410000000C;

        /// <summary>状态 tick_effects 概率判定(EntityCore,M1)。</summary>
        public const ulong StatusTick = 0x535441540000000D;

        /// <summary>消耗品 use_effects 概率判定(SurvivalCore,M1)。</summary>
        public const ulong Consume = 0x434F4E530000000E;

        /// <summary>作物初始基因型随机化(FarmCore,M2)。</summary>
        public const ulong CropPlant = 0x43524F500000000F;

        /// <summary>作物杂交重组(FarmCore,M2)。</summary>
        public const ulong CropCross = 0x4352535300000010;

        /// <summary>作物收获数量抽取(FarmCore,M2)。</summary>
        public const ulong Harvest = 0x4852565300000011;

        /// <summary>动态任务板刷新(QuestCore,M2)。</summary>
        public const ulong QuestBoard = 0x5155455300000012;

        /// <summary>NPC 经济补货/需求波动(EconomyCore,M2)。</summary>
        public const ulong Economy = 0x45434F4E00000013;

        /// <summary>变异物食用后的变异抽取(SurvivalCore,B5-a)。</summary>
        public const ulong Mutagen = 0x4D55544700000014;

        /// <summary>变异遗传继承判定(BreedCore,B5-h;状态随 BreedCore 存档)。</summary>
        public const ulong Heredity = 0x4845524500000015;
    }
}
