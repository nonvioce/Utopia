using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using DataEditor.Core.Data;

namespace DataEditor.Core.Blueprint
{
    public sealed class BlueprintBuilding
    {
        public JsonObject? Source { get; set; }
        public int Block { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; } = 1;
        public int H { get; set; } = 1;
    }

    public sealed class BlueprintNpc
    {
        public JsonObject? Source { get; set; }
        public int Role { get; set; }
        public int Dx { get; set; }
        public int Dy { get; set; }
        public int Name { get; set; }
    }

    public sealed class BlueprintStock
    {
        public JsonObject? Source { get; set; }
        public string Item { get; set; } = string.Empty;
        public int Count { get; set; }

        public override string ToString() => Item + " × " + Count;
    }

    /// <summary>towns/*.json 的可编辑蓝图模型；只处理 buildings/npcs/stock 与三个物品列表。</summary>
    public sealed class BlueprintModel
    {
        public List<BlueprintBuilding> Buildings { get; } = new List<BlueprintBuilding>();
        public List<BlueprintNpc> Npcs { get; } = new List<BlueprintNpc>();
        public List<BlueprintStock> Stock { get; } = new List<BlueprintStock>();
        public List<string> Produce { get; } = new List<string>();
        public List<string> Seeds { get; } = new List<string>();
        public List<string> Supplies { get; } = new List<string>();

        public string TownId { get; private set; } = string.Empty;
        public int TownX { get; private set; }
        public int TownY { get; private set; }

        /// <summary>读取整数字段:缺失用 fallback;存在但非整数/越 int 范围时抛错,避免静默写成 0。</summary>
        private static int ReadInt(JsonObject obj, string key, int fallback)
        {
            if (!obj.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return fallback;
            long? raw = JsonIO.Int64(obj, key);
            if (!raw.HasValue)
                throw new InvalidOperationException($"蓝图字段 {key} 不是整数");
            if (raw.Value < int.MinValue || raw.Value > int.MaxValue)
                throw new InvalidOperationException($"蓝图字段 {key} 超出 int 范围: {raw.Value}");
            return (int)raw.Value;
        }

        public static BlueprintModel FromRow(RowDocument row)
        {
            if (row.Node == null)
                throw new InvalidOperationException("城镇行不是对象");
            var model = new BlueprintModel
            {
                TownId = JsonIO.String(row.Node, "id") ?? row.RowKey,
                TownX = ReadInt(row.Node, "x", 0),
                TownY = ReadInt(row.Node, "y", 0),
            };
            ReadBuildings(row.Node, model);
            ReadNpcs(row.Node, model);
            ReadStock(row.Node, model);
            ReadItems(row.Node, "produce", model.Produce);
            ReadItems(row.Node, "seeds", model.Seeds);
            ReadItems(row.Node, "supplies", model.Supplies);
            return model;
        }

        private static void ReadBuildings(JsonObject root, BlueprintModel model)
        {
            if (root["buildings"] is not JsonArray array)
                return;
            foreach (JsonNode? node in array)
            {
                if (node is not JsonObject obj)
                    continue;
                model.Buildings.Add(new BlueprintBuilding
                {
                    Source = obj,
                    Block = ReadInt(obj, "block", 0),
                    X = ReadInt(obj, "x", 0),
                    Y = ReadInt(obj, "y", 0),
                    W = ReadInt(obj, "w", 1),
                    H = ReadInt(obj, "h", 1),
                });
            }
        }

        private static void ReadNpcs(JsonObject root, BlueprintModel model)
        {
            if (root["npcs"] is not JsonArray array)
                return;
            foreach (JsonNode? node in array)
            {
                if (node is not JsonObject obj)
                    continue;
                model.Npcs.Add(new BlueprintNpc
                {
                    Source = obj,
                    Role = ReadInt(obj, "role", 0),
                    Dx = ReadInt(obj, "dx", 0),
                    Dy = ReadInt(obj, "dy", 0),
                    Name = ReadInt(obj, "name", 0),
                });
            }
        }

        private static void ReadStock(JsonObject root, BlueprintModel model)
        {
            if (root["stock"] is not JsonArray array)
                return;
            foreach (JsonNode? node in array)
            {
                if (node is not JsonObject obj)
                    continue;
                model.Stock.Add(new BlueprintStock
                {
                    Source = obj,
                    Item = JsonIO.String(obj, "item") ?? string.Empty,
                    Count = ReadInt(obj, "count", 0),
                });
            }
        }

        private static void ReadItems(JsonObject root, string key, List<string> target)
        {
            if (root[key] is not JsonArray array)
                return;
            foreach (JsonNode? node in array)
            {
                if (node is JsonValue value && value.TryGetValue(out string? text) && !string.IsNullOrEmpty(text))
                    target.Add(text!);
            }
        }

        public JsonObject ToJson(JsonObject original)
        {
            JsonObject result = JsonIO.CloneObject(original);
            result["buildings"] = ToBuildingArray();
            result["npcs"] = ToNpcArray();
            result["stock"] = ToStockArray();
            result["produce"] = ToStringArray(Produce);
            result["seeds"] = ToStringArray(Seeds);
            result["supplies"] = ToStringArray(Supplies);
            return result;
        }

        private JsonArray ToBuildingArray()
        {
            var array = new JsonArray();
            foreach (BlueprintBuilding building in Buildings)
            {
                JsonObject obj = building.Source != null
                    ? JsonIO.CloneObject(building.Source)
                    : new JsonObject();
                obj["block"] = building.Block;
                obj["x"] = building.X;
                obj["y"] = building.Y;
                obj["w"] = building.W;
                obj["h"] = building.H;
                array.Add(obj);
            }
            return array;
        }

        private JsonArray ToNpcArray()
        {
            var array = new JsonArray();
            foreach (BlueprintNpc npc in Npcs)
            {
                JsonObject obj = npc.Source != null ? JsonIO.CloneObject(npc.Source) : new JsonObject();
                obj["role"] = npc.Role;
                obj["dx"] = npc.Dx;
                obj["dy"] = npc.Dy;
                obj["name"] = npc.Name;
                array.Add(obj);
            }
            return array;
        }

        private JsonArray ToStockArray()
        {
            var array = new JsonArray();
            foreach (BlueprintStock stock in Stock)
            {
                JsonObject obj = stock.Source != null ? JsonIO.CloneObject(stock.Source) : new JsonObject();
                obj["item"] = stock.Item;
                obj["count"] = stock.Count;
                array.Add(obj);
            }
            return array;
        }

        private static JsonArray ToStringArray(List<string> values)
        {
            var array = new JsonArray();
            foreach (string value in values)
                array.Add(value);
            return array;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            foreach (BlueprintBuilding building in Buildings)
            {
                if (building.Block <= 0)
                    errors.Add("建筑方块 ID 必须为正数");
                if (building.W < 1 || building.H < 1)
                    errors.Add($"建筑 @({building.X},{building.Y}) 宽高必须 ≥1");
            }
            foreach (BlueprintStock stock in Stock)
            {
                if (stock.Item.Length == 0)
                    errors.Add("库存物品 ID 不能为空");
                if (stock.Count < 0)
                    errors.Add($"库存 {stock.Item} 数量不能为负");
            }
            return errors;
        }

        public void AddBuilding(int block, int x, int y, int w = 1, int h = 1)
        {
            Buildings.Add(new BlueprintBuilding { Block = block, X = x, Y = y, W = w, H = h });
        }

        public void AddNpc(int role, int dx, int dy, int name = 0)
        {
            Npcs.Add(new BlueprintNpc { Role = role, Dx = dx, Dy = dy, Name = name });
        }

        public BlueprintBuilding? HitBuilding(int x, int y)
        {
            for (int i = Buildings.Count - 1; i >= 0; i--)
            {
                BlueprintBuilding b = Buildings[i];
                if (x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H)
                    return b;
            }
            return null;
        }

        public BlueprintNpc? HitNpc(int x, int y)
        {
            for (int i = Npcs.Count - 1; i >= 0; i--)
            {
                BlueprintNpc npc = Npcs[i];
                if (npc.Dx == x && npc.Dy == y)
                    return npc;
            }
            return null;
        }
    }
}
