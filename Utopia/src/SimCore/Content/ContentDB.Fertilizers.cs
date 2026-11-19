using System.Collections.Generic;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        /// <summary>肥料表构建(种田 v2):物品 ↔ 肥料一对一,句柄 1 起连续。</summary>
        private void BuildFertilizers(Dictionary<string, RawFertilizer> raw,
            Dictionary<string, ushort> idByName, ContentDB db, List<string> errors)
        {
            var list = new List<FertilizerDto>();
            _fertilizerByItem.Clear();
            foreach (KeyValuePair<string, RawFertilizer> kv in OrderById(raw))
            {
                RawFertilizer r = kv.Value;
                ushort itemRef = ItemIdOf(r.Item);
                if (itemRef == 0)
                {
                    errors.Add($"肥料 {kv.Key} 引用未知物品 {r.Item}");
                    continue;
                }
                if (!TryGetItem(itemRef, out ItemDto item) || (item.Tags & ItemTags.Fertilizer) == 0)
                {
                    errors.Add($"肥料 {kv.Key} 物品 {r.Item} 缺 fertilizer 标签");
                    continue;
                }
                if (_fertilizerByItem.ContainsKey(itemRef))
                {
                    errors.Add($"物品 {r.Item} 已映射到肥料 #{_fertilizerByItem[itemRef]},不允许重复");
                    continue;
                }
                ushort id = idByName[kv.Key];
                _fertilizerByItem[itemRef] = id;
                list.Add(new FertilizerDto(id, itemRef, r.SpeedPct, r.QualityBoost, r.RetainPct,
                    r.YieldPct, r.FertilityAdd, r.DurationDays, r.ApplyAfterPlant, r.Organic));
            }
            _fertilizers = ToHandleArray(list, x => x.Id);
        }
    }
}
