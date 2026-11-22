using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Infra;

namespace SimCore.Domain.ItemCore
{
    /// <summary>容器搬运筛选模式(存档以整数 0/1/2 落盘;B4-d 起为新存档格式,不迁移旧档)。</summary>
    public enum ContainerHaulFilterMode : byte
    {
        /// <summary>不过滤(与 B4-c2 行为完全一致)。</summary>
        None = 0,
        /// <summary>白名单:只搬列出的物品句柄。</summary>
        Whitelist = 1,
        /// <summary>黑名单:排除列出的物品句柄;空名单 = 不过滤。</summary>
        Blacklist = 2,
    }

    /// <summary>
    /// 容器搬运筛选规则:按<b>物品句柄</b>(内容表 <c>item:...</c> 的稳定 handle)匹配,
    /// 不新造平行枚举。句柄表在构造时排序去重,存档顺序因此确定。
    ///
    /// <para><b>语义</b>:<see cref="ContainerHaulFilterMode.Whitelist"/> 只放行名单内物品
    /// (空名单 = 什么都不搬);<see cref="ContainerHaulFilterMode.Blacklist"/> 放行名单外物品
    /// (空名单 = 全放行);<see cref="ContainerHaulFilterMode.None"/> 全放行。</para>
    /// </summary>
    public readonly struct ContainerHaulFilter
    {
        private readonly ushort[]? _itemIds;

        /// <summary>筛选模式。</summary>
        public ContainerHaulFilterMode Mode { get; }

        /// <summary>名单内物品句柄(升序、去重、不含 0;只读)。</summary>
        public IReadOnlyList<ushort> ItemIds => _itemIds ?? Array.Empty<ushort>();

        /// <summary>构造筛选;句柄 0 视为无效并丢弃,列表排序去重。</summary>
        public ContainerHaulFilter(ContainerHaulFilterMode mode, ushort[]? itemIds)
        {
            Mode = mode;
            if (mode == ContainerHaulFilterMode.None || itemIds == null || itemIds.Length == 0)
            {
                _itemIds = Array.Empty<ushort>();
                return;
            }
            var sorted = new List<ushort>(itemIds.Length);
            for (int i = 0; i < itemIds.Length; i++)
                if (itemIds[i] != 0) sorted.Add(itemIds[i]);
            sorted.Sort();
            int unique = 0;
            for (int i = 0; i < sorted.Count; i++)
                if (i == 0 || sorted[i] != sorted[i - 1]) sorted[unique++] = sorted[i];
            if (unique != sorted.Count) sorted.RemoveRange(unique, sorted.Count - unique);
            _itemIds = sorted.ToArray();
        }

        /// <summary>该物品句柄是否允许被搬运。</summary>
        public bool Allows(ushort itemId)
        {
            if (Mode == ContainerHaulFilterMode.None) return true;
            bool listed = Array.BinarySearch(_itemIds ?? Array.Empty<ushort>(), itemId) >= 0;
            return Mode == ContainerHaulFilterMode.Whitelist ? listed : !listed;
        }
    }

    /// <summary>
    /// B4-d 容器搬运筛选:按<b>源仓廪格</b>挂规则(搬运链接由信号方向推导,源格即链接锚点)。
    /// 只影响 <see cref="TryHaulOne"/> 的取件选择,不影响手动存/取。
    ///
    /// <para><b>持久化</b>:随 items 分节写为 <c>containerHaulFilters</c>
    /// (<c>x/y/mode/items</c>);无筛选时不写该字段,读档按空表处理。</para>
    /// </summary>
    public sealed partial class ItemCore
    {
        private readonly Dictionary<Cell, ContainerHaulFilter> _containerHaulFilters =
            new Dictionary<Cell, ContainerHaulFilter>();

        /// <summary>取该源仓廪的搬运筛选(未设置返回 <see cref="ContainerHaulFilterMode.None"/>)。</summary>
        public ContainerHaulFilter GetContainerHaulFilter(Cell cell)
            => _containerHaulFilters.TryGetValue(cell, out ContainerHaulFilter filter)
                ? filter
                : default;

        /// <summary>
        /// 设置源仓廪的搬运筛选;<paramref name="mode"/> 为 <see cref="ContainerHaulFilterMode.None"/>
        /// 时清除。名单按物品句柄给出(内容表 handle,非新枚举)。
        /// </summary>
        public void SetContainerHaulFilter(Cell cell, ContainerHaulFilterMode mode,
            params ushort[]? itemIds)
        {
            if (mode == ContainerHaulFilterMode.None)
            {
                _containerHaulFilters.Remove(cell);
                return;
            }
            _containerHaulFilters[cell] = new ContainerHaulFilter(mode, itemIds);
        }

        /// <summary>清除该格筛选(仓廪拆除时调用)。</summary>
        public void ClearContainerHaulFilter(Cell cell) => _containerHaulFilters.Remove(cell);

        /// <summary>源仓廪里第一堆允许搬运的物品下标(slot 升序;无匹配返回 -1)。</summary>
        private int FindHaulableStack(Cell from, List<StackEntry> stacks)
        {
            ContainerHaulFilter filter = GetContainerHaulFilter(from);
            for (int i = 0; i < stacks.Count; i++)
                if (filter.Allows(stacks[i].ItemId)) return i;
            return -1;
        }

        /// <summary>写出搬运筛选(按格 y/x 升序、句柄升序;确定性)。</summary>
        private void WriteContainerHaulFilters(JsonObject section)
        {
            if (_containerHaulFilters.Count == 0) return;
            var cells = new List<Cell>(_containerHaulFilters.Keys);
            cells.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            var arr = new JsonArray();
            for (int i = 0; i < cells.Count; i++)
            {
                Cell cell = cells[i];
                ContainerHaulFilter filter = _containerHaulFilters[cell];
                var items = new JsonArray();
                IReadOnlyList<ushort> ids = filter.ItemIds;
                for (int j = 0; j < ids.Count; j++) items.Add((int)ids[j]);
                arr.Add(new JsonObject
                {
                    ["x"] = cell.X,
                    ["y"] = cell.Y,
                    ["mode"] = (int)filter.Mode,
                    ["items"] = items,
                });
            }
            section["containerHaulFilters"] = arr;
        }

        /// <summary>
        /// 读回搬运筛选:未知模式按 <see cref="ContainerHaulFilterMode.None"/> 忽略;
        /// 缺 <c>items</c> 视为空名单;无该节 = 无筛选。筛选格一并登记为空仓廪,
        /// 保证空容器上的筛选也能随档往返。
        /// </summary>
        private void ReadContainerHaulFilters(JsonObject section)
        {
            if (section["containerHaulFilters"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                if (e["x"] is not JsonValue xv || !xv.TryGetValue(out int x)) continue;
                if (e["y"] is not JsonValue yv || !yv.TryGetValue(out int y)) continue;
                ContainerHaulFilterMode mode =
                    e["mode"] is JsonValue mv && mv.TryGetValue(out int modeValue)
                        ? modeValue switch
                        {
                            1 => ContainerHaulFilterMode.Whitelist,
                            2 => ContainerHaulFilterMode.Blacklist,
                            _ => ContainerHaulFilterMode.None,
                        }
                        : ContainerHaulFilterMode.None;
                if (mode == ContainerHaulFilterMode.None) continue;
                var ids = new List<ushort>(4);
                if (e["items"] is JsonArray items)
                {
                    foreach (JsonNode? itemNode in items)
                    {
                        if (itemNode is not JsonValue iv || !iv.TryGetValue(out int id)) continue;
                        if (id > 0 && id <= ushort.MaxValue) ids.Add((ushort)id);
                    }
                }
                var cell = new Cell(x, y);
                _containerHaulFilters[cell] = new ContainerHaulFilter(mode, ids.ToArray());
                if (!_storages.ContainsKey(cell)) _storages[cell] = new List<StackEntry>(8);
                if (!_unvalidatedStorageAnchors.Contains(cell))
                    _unvalidatedStorageAnchors.Add(cell);
            }
        }
    }
}
