using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Infra;
using SimCore.Save;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// B1 常加载区块 v0:玩家放置「加载标记」后,所在区块进入常加载集合,
    /// 即使玩家走远也继续被模拟循环访问;集合只在放置/拆除/读档时变更。
    ///
    /// <para>上限:每玩家 4 个、单存档 16 个(常量,超限拒绝并记录可读理由)。</para>
    /// <para>持久化:随世界分节保存;旧档无 <c>pinned_chunks</c> 字段按空集合处理。</para>
    /// </summary>
    public sealed partial class WorldCore
    {
        // ==================== 常量 ====================

        /// <summary>每玩家最多常加载区块数。</summary>
        public const int LoadMarkPerPlayerMax = 4;

        /// <summary>单存档最多常加载区块数。</summary>
        public const int LoadMarkPerSaveMax = 16;

        // ==================== 状态 ====================

        /// <summary>常加载区块集合(放置/拆除/读档时变更;Tick 只读)。</summary>
        private readonly HashSet<ChunkPos> _pinnedChunks = new HashSet<ChunkPos>();

        /// <summary>常加载区块 → 放置者(每玩家配额统计)。</summary>
        private readonly Dictionary<ChunkPos, EntityId> _pinnedOwners = new Dictionary<ChunkPos, EntityId>();

        /// <summary>常加载区块最近一次被模拟循环访问的 tick(衍生数据,不入存档)。</summary>
        private readonly Dictionary<ChunkPos, ulong> _pinnedLastTick = new Dictionary<ChunkPos, ulong>();

        /// <summary>最近一次常加载操作的可读失败理由(成功时为空)。</summary>
        public string LastLoadMarkError { get; private set; } = string.Empty;

        // ==================== 查询 ====================

        /// <summary>常加载区块数量。</summary>
        public int PinnedChunkCount => _pinnedChunks.Count;

        /// <summary>指定区块是否常加载。</summary>
        public bool IsChunkPinned(ChunkPos cp) => _pinnedChunks.Contains(cp);

        /// <summary>指定区块最近被模拟循环访问的 tick(未常加载返回 0)。</summary>
        public ulong PinnedChunkLastTick(ChunkPos cp)
            => _pinnedLastTick.TryGetValue(cp, out ulong tick) ? tick : 0;

        /// <summary>常加载区块快照(按 X/Y 排序,供只读查询与存档)。</summary>
        public List<ChunkPos> PinnedChunksSorted()
        {
            var list = new List<ChunkPos>(_pinnedChunks);
            list.Sort(CompareChunk);
            return list;
        }

        // ==================== 变更(仅放置/拆除/读档) ====================

        /// <summary>把格所在区块加入常加载集合;超限或重复时返回 false 并记录理由。</summary>
        private bool TryPinChunk(Cell cell, EntityId owner)
        {
            LastLoadMarkError = string.Empty;
            ChunkPos cp = cell.ToChunk();
            if (_pinnedChunks.Contains(cp))
            {
                LastLoadMarkError = "该区块已是常加载";
                return false;
            }
            if (_pinnedChunks.Count >= LoadMarkPerSaveMax)
            {
                LastLoadMarkError = $"单存档常加载区块已达上限 {LoadMarkPerSaveMax}";
                return false;
            }
            int owned = 0;
            foreach (KeyValuePair<ChunkPos, EntityId> kv in _pinnedOwners)
            {
                if (kv.Value == owner) owned++;
            }
            if (owned >= LoadMarkPerPlayerMax)
            {
                LastLoadMarkError = $"每玩家常加载区块已达上限 {LoadMarkPerPlayerMax}";
                return false;
            }
            _pinnedChunks.Add(cp);
            _pinnedOwners[cp] = owner;
            // 不在此写 _pinnedLastTick:0 是「尚未被 tick 访问」的哨兵,
            // 由下一次 TickPinnedChunks 写入真实 tick(可正确区分 tick 0)。
            _loadedChunks.Add(cp); // 立即进入已加载集,不再等距离队列
            return true;
        }

        /// <summary>拆除标记时把格所在区块移出常加载集合。</summary>
        private void UnpinChunk(Cell cell)
        {
            ChunkPos cp = cell.ToChunk();
            if (!_pinnedChunks.Remove(cp)) return;
            _pinnedOwners.Remove(cp);
            _pinnedLastTick.Remove(cp);
        }

        /// <summary>每 tick 保证常加载区块仍处于加载集并刷新访问 tick(玩家走远也不停)。</summary>
        private void TickPinnedChunks(ulong tick)
        {
            foreach (ChunkPos cp in _pinnedChunks)
            {
                _loadedChunks.Add(cp);
                _pinnedLastTick[cp] = tick;
            }
        }

        /// <summary>读档重建前清空常加载集合(旧档随后按缺失字段留空)。</summary>
        private void ClearLoadMarksForLoad()
        {
            _pinnedChunks.Clear();
            _pinnedOwners.Clear();
            _pinnedLastTick.Clear();
            LastLoadMarkError = string.Empty;
        }

        // ==================== 持久化 ====================

        /// <summary>写出常加载区块集合(按区块序,确定性)。</summary>
        private void WriteLoadMarkSave(JsonObject section)
        {
            var arr = new JsonArray();
            foreach (ChunkPos cp in PinnedChunksSorted())
            {
                _pinnedOwners.TryGetValue(cp, out EntityId owner);
                arr.Add(new JsonObject
                {
                    ["x"] = cp.X,
                    ["y"] = cp.Y,
                    ["owner"] = owner.Value,
                });
            }
            section["pinned_chunks"] = arr;
        }

        /// <summary>读回常加载区块集合;字段缺失或非法条目按空/跳过处理。</summary>
        private void LoadLoadMarkSave(JsonObject? section)
        {
            ClearLoadMarksForLoad();
            if (section?["pinned_chunks"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject o) continue;
                if (_pinnedChunks.Count >= LoadMarkPerSaveMax) break;
                int x = o["x"]?.GetValue<int>() ?? 0;
                int y = o["y"]?.GetValue<int>() ?? 0;
                int owner = o["owner"]?.GetValue<int>() ?? 0;
                var cp = new ChunkPos(x, y);
                _pinnedChunks.Add(cp);
                if (owner != 0) _pinnedOwners[cp] = new EntityId((uint)owner);
                _loadedChunks.Add(cp);
            }
        }
    }
}
