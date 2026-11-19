using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>知识解锁状态视图(03 §3.11 KnowledgeState:四途径的输入,只读)。</summary>
    public readonly struct KnowledgeState
    {
        /// <summary>相关熟练度点数(proficiency 途径)。</summary>
        public readonly int Proficiency;
        /// <summary>书本是否已阅读(book 途径)。</summary>
        public readonly bool BookRead;
        /// <summary>是否有导师(npc 途径)。</summary>
        public readonly bool HasMentor;
        /// <summary>导师是否已会该知识(npc 途径)。</summary>
        public readonly bool MentorKnows;
        /// <summary>任务是否已奖励(quest 途径)。</summary>
        public readonly bool QuestRewarded;

        public KnowledgeState(int proficiency, bool bookRead, bool hasMentor, bool mentorKnows, bool questRewarded)
        {
            Proficiency = proficiency;
            BookRead = bookRead;
            HasMentor = hasMentor;
            MentorKnows = mentorKnows;
            QuestRewarded = questRewarded;
        }
    }

    /// <summary>
    /// 知识位集(03 §3.11 KnowledgeBitset):ulong 分块位图,位下标由 ContentDB 启动期
    /// 按知识表行序(ID 字典序)分配——跨运行一致,可确定性序列化。
    /// </summary>
    public struct KnowledgeBitset
    {
        /// <summary>位块(第 i 块覆盖知识下标 [i×64, (i+1)×64))。</summary>
        public ulong[] Blocks;

        /// <summary>确保容量覆盖下标 index。</summary>
        private void Ensure(int index)
        {
            int needed = index / 64 + 1;
            if (Blocks == null || Blocks.Length < needed)
            {
                int next = Math.Max(needed, Blocks == null ? 1 : Blocks.Length * 2);
                Array.Resize(ref Blocks, next);
            }
        }

        /// <summary>是否已解锁下标 index 的知识。</summary>
        public readonly bool IsSet(int index)
        {
            return Blocks != null && index / 64 < Blocks.Length && (Blocks[index / 64] & (1UL << (index % 64))) != 0;
        }

        /// <summary>置位(幂等;返回是否新置位)。</summary>
        public bool Set(int index)
        {
            Ensure(index);
            ulong mask = 1UL << (index % 64);
            if ((Blocks[index / 64] & mask) != 0) return false;
            Blocks[index / 64] |= mask;
            return true;
        }
    }

    /// <summary>
    /// KnowledgeGate(03 §3.11):五种途径(书本/熟练度/导师/任务/方向融合)统一判定知识解锁。
    ///
    /// <para><b>v0.3 融合为第五途径</b>(架构 ADR-0015):融合规则独立定义于
    /// `data/knowledge/fusions.json`(<see cref="FusionRuleDto"/>),不在 knowledge 表的
    /// unlock_paths 内;<see cref="CheckFusion"/> 查 ContentDB 融合规则索引(按 dir 分组),
    /// 只查变更方向参与的规则,双进度达标即输出待解锁知识 ID——调用方(EntityCore 0x105
    /// 熟练度写入后)转 0x163 KnowledgeGrantRequest(source=fusion) → 0x16A。</para>
    ///
    /// <para>判定序固定(确定性):bitset 已解锁 → book → proficiency → npc → quest;
    /// 全程只读、无随机、无时间依赖。</para>
    /// </summary>
    public static class KnowledgeGate
    {
        /// <summary>
        /// 四途径判定:任一满足即 true。bitset 已解锁恒 true(幂等语义);
        /// 判定序固定:bitset → book → proficiency → npc(HasMentor 且 MentorKnows)→ quest。
        /// </summary>
        public static bool CanUnlock(ushort knowledgeId, in KnowledgeBitset bits, in KnowledgeState state, IContent content)
        {
            if (!content.TryGetKnowledge(knowledgeId, out KnowledgeDto dto)) return false;
            if (bits.IsSet(dto.Id - 1)) return true;

            for (int i = 0; i < dto.UnlockPaths.Length; i++)
            {
                KnowledgeUnlockPath path = dto.UnlockPaths[i];
                switch (path.Type)
                {
                    case KnowledgeUnlockType.Book:
                        if (state.BookRead) return true;
                        break;
                    case KnowledgeUnlockType.Proficiency:
                        if (state.Proficiency >= path.Param) return true;
                        break;
                    case KnowledgeUnlockType.Npc:
                        if (state.HasMentor && state.MentorKnows) return true;
                        break;
                    case KnowledgeUnlockType.Quest:
                        if (state.QuestRewarded) return true;
                        break;
                }
            }
            return false;
        }

        /// <summary>
        /// 置位解锁(幂等):未知知识返回 false;已解锁返回 false;新解锁返回 true。
        /// 位下标 = 句柄-1(ContentDB 按 ID 字典序分配,跨运行一致)。
        /// </summary>
        public static bool ApplyUnlock(ushort knowledgeId, ref KnowledgeBitset bits, IContent content)
        {
            if (!content.TryGetKnowledge(knowledgeId, out KnowledgeDto dto)) return false;
            return bits.Set(dto.Id - 1);
        }

        /// <summary>
        /// 融合判定(v0.3,ADR-0015):取与 changedDir 相关的融合规则(任一方向 == changedDir),
        /// 按(另一方向, ID)升序遍历(ContentDB 索引保证序),双进度达标 → 输出待解锁知识 ID 到
        /// unlockOut(字符串句柄由调用方映射;这里输出知识句柄数组——签名以 ushort 为准)。
        /// 返回命中条数;无规则零开销(只查不迭代)。
        /// </summary>
        public static int CheckFusion(byte changedDir, in DirectionProgress progress, IContent content, Span<ushort> unlockOut)
        {
            Span<FusionRuleDto> rules = stackalloc FusionRuleDto[16];
            int n = content.FusionsWithDir(changedDir, rules);
            if (n > rules.Length) n = rules.Length; // 缓冲截断(规则数超 16 时按序截断,记开发警告由调用方负责)

            int written = 0;
            for (int i = 0; i < n; i++)
            {
                FusionRuleDto rule = rules[i];
                if (progress.Of((Direction)rule.DirA) < rule.MinA) continue;
                if (progress.Of((Direction)rule.DirB) < rule.MinB) continue;
                if (unlockOut.Length > written) unlockOut[written] = rule.UnlockKnowledge;
                written++;
            }
            return written; // 命中总数;缓冲不足时只截断写入,调用方须按 min(返回值, 缓冲长度) 遍历
        }
    }
}
