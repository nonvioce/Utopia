using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainWorld = SimCore.Domain.WorldCore;
using System.Text.Json.Nodes;
using SimCore.Save;


namespace SimCore.Domain.ItemCore
{
    public sealed partial class ItemCore : IItemQuery, ISaveSource
    {
        /// <summary>读回:重建库存/装备/知识(分节缺失 = 空态)。</summary>
        public void LoadSave(SaveReader r)
        {
            _inventories.Clear();
            _equipped.Clear();
            _knowledge.Clear();
            _craftJobs.Clear();
            _borrowedTools.Clear();
            JsonObject? s = r.Section("items");
            if (s == null) return;
            ReadCraftJobs(s);
            ReadInventories(s);
            ReadEquipped(s);
            ReadKnowledge(s);
            ReadGround(s);
            ReadStorages(s);
            ReadBorrowedTools(s);
        }

        private void ReadCraftJobs(JsonObject s)
        {
            if (s["craft_jobs"] is not System.Text.Json.Nodes.JsonArray jobs) return;
            foreach (System.Text.Json.Nodes.JsonNode? node in jobs)
            {
                if (node is not JsonObject e) continue;
                _craftJobs.Add(new CraftJob
                {
                    Owner = new EntityId(e["owner"]!.GetValue<uint>()),
                    RecipeRef = (ushort)e["recipe"]!.GetValue<int>(),
                    Count = e["count"]!.GetValue<int>(),
                    DueTick = e["due"]!.GetValue<ulong>(),
                });
            }
        }

        private void ReadInventories(JsonObject s)
        {
            if (s["inventories"] is not JsonObject inv) return;
            foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> kv in inv)
            {
                var stacks = new List<StackEntry>();
                if (kv.Value is System.Text.Json.Nodes.JsonArray arr)
                    foreach (System.Text.Json.Nodes.JsonNode? node in arr)
                    {
                        if (node is not JsonObject e) continue;
                        ushort itemId = (ushort)e["item"]!.GetValue<int>();
                        int durability = e["dur"]?.GetValue<int>()
                            ?? (_content.TryGetItem(itemId, out ItemDto itemDto) ? itemDto.Durability : 0);
                        byte[]? genome = null;
                        string? genomeText = e["genome"]?.GetValue<string>();
                        if (!string.IsNullOrEmpty(genomeText))
                        {
                            try { genome = Convert.FromBase64String(genomeText); }
                            catch (FormatException) { genome = null; }
                        }
                        stacks.Add(new StackEntry
                        {
                            ItemId = itemId,
                            Count = e["count"]!.GetValue<int>(),
                            Slot = e["slot"]!.GetValue<int>(),
                            Durability = durability,
                            Genome = genome,
                            Quality = (byte)Math.Clamp(e["q"]?.GetValue<int>() ?? 0, 0, 3),
                        });
                    }
                _inventories[new EntityId(uint.Parse(kv.Key))] = stacks;
            }
        }

        private void ReadEquipped(JsonObject s)
        {
            if (s["equipped"] is not JsonObject equip) return;
            foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> kv in equip)
            {
                var slots = new Dictionary<byte, ushort>();
                if (kv.Value is JsonObject slotsObj)
                    foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> e in slotsObj)
                        slots[byte.Parse(e.Key)] = (ushort)e.Value!.GetValue<int>();
                _equipped[new EntityId(uint.Parse(kv.Key))] = slots;
            }
        }

        private void ReadKnowledge(JsonObject s)
        {
            if (s["knowledge"] is not JsonObject knowledge) return;
            foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> kv in knowledge)
            {
                var bits = new KnowledgeBitset();
                if (kv.Value is System.Text.Json.Nodes.JsonArray arr && arr.Count > 0)
                {
                    bits.Blocks = new ulong[arr.Count];
                    for (int i = 0; i < arr.Count; i++)
                        bits.Blocks[i] = ulong.Parse(arr[i]!.GetValue<string>());
                }
                _knowledge[new EntityId(uint.Parse(kv.Key))] = bits;
            }
        }

        private void ReadGround(JsonObject s)
        {
            if (s["ground"] is System.Text.Json.Nodes.JsonArray ground)
            {
                foreach (System.Text.Json.Nodes.JsonNode? node in ground)
                {
                    if (node is not JsonObject e) continue;
                    ushort itemId = (ushort)e["item"]!.GetValue<int>();
                    int count = e["count"]!.GetValue<int>();
                    byte[]? genome = null;
                    string? genomeText = e["genome"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(genomeText))
                    {
                        try { genome = Convert.FromBase64String(genomeText); }
                        catch (FormatException) { genome = null; }
                    }
                    var cell = new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>());
                    int durability = e["durability"]?.GetValue<int>() ?? -1;
                    byte quality = (byte)Math.Clamp(e["q"]?.GetValue<int>() ?? 0, 0, 3);
                    EntityId gid = SpawnGroundItem(cell, itemId, count, genome, permanent: true,
                        durability: durability, quality: quality);
                    if (!gid.IsValid) continue;
                    ref CompGroundItem g = ref _world.Get<CompGroundItem>(gid);
                    g.PickupTick = e["pickup"]!.GetValue<ulong>();
                    g.DespawnTick = e["despawn"]?.GetValue<ulong>() ?? 0;
                }
            }
        }
    }
}
