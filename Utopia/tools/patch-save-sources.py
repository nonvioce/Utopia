# -*- coding: utf-8 -*-
"""为六个域模块追加 ISaveSource 实现(存档分节)。幂等:断言旧模式存在才替换。"""
import io

def patch(path, old, new, count=1):
    s = io.open(path, encoding='utf-8').read()
    if new in s:
        print('already patched', path)
        return
    if s.count(old) < count:
        raise RuntimeError('pattern not found in %s: %s' % (path, old[:60]))
    s = s.replace(old, new, count)
    io.open(path, 'w', encoding='utf-8').write(s)
    print('patched', path)

# ---------- GatheringCore ----------
p = 'src/SimCore/Domain/GatheringCore/GatheringCore.cs'
patch(p, 'using DomainWorld = SimCore.Domain.WorldCore;',
      'using DomainWorld = SimCore.Domain.WorldCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class GatheringCore : IGatherQuery\n    {',
      'public sealed class GatheringCore : IGatherQuery, ISaveSource\n    {')
patch(p, '''        /// <summary>采集熟练度键(第一版:skills 表 skill:gathering 句柄;0 = 未配置则熟练度恒 0)。</summary>
        private ushort ProficiencyKey => _content.SkillIdOf("skill:gathering");
    }''',
      '''        /// <summary>采集熟练度键(第一版:skills 表 skill:gathering 句柄;0 = 未配置则熟练度恒 0)。</summary>
        private ushort ProficiencyKey => _content.SkillIdOf("skill:gathering");

        // ==================== ISaveSource(06 §6.9:再生计时表) ====================

        /// <summary>写出:再生记录 {格 → (采集物句柄, 到期 tick)}(散布本身在 Region 差异,由 WorldCore 存档)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("gather");
            var arr = new JsonArray();
            foreach (KeyValuePair<Cell, (ushort GatherableId, ulong RespawnTick)> kv in _respawns)
            {
                arr.Add(new JsonObject
                {
                    ["x"] = kv.Key.X, ["y"] = kv.Key.Y,
                    ["gid"] = kv.Value.GatherableId, ["tick"] = kv.Value.RespawnTick,
                });
            }
            s["respawns"] = arr;
        }

        /// <summary>读回:重建再生计时表(绝对 tick 语义,06 §6.3 设计要点)。</summary>
        public void LoadSave(SaveReader r)
        {
            _respawns.Clear();
            JsonObject? s = r.Section("gather");
            if (s?["respawns"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                _respawns[new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>())]
                    = ((ushort)e["gid"]!.GetValue<int>(), e["tick"]!.GetValue<ulong>());
            }
        }
    }''')

# ---------- FarmCore ----------
p = 'src/SimCore/Domain/FarmCore/FarmCore.cs'
patch(p, 'using DomainWorld = SimCore.Domain.WorldCore;',
      'using DomainWorld = SimCore.Domain.WorldCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class FarmCore : IFarmQuery\n    {',
      'public sealed class FarmCore : IFarmQuery, ISaveSource\n    {')
patch(p, '''        public bool IsMature(int plotId) => GetPlot(plotId).Mature;
    }''',
      '''        public bool IsMature(int plotId) => GetPlot(plotId).Mature;

        // ==================== ISaveSource(06 §6.9:地块表) ====================

        /// <summary>写出:地块表(plotId → 状态)+ 下一地块 ID。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("farm");
            var arr = new JsonArray();
            foreach (KeyValuePair<int, PlotState> kv in _plots)
            {
                arr.Add(new JsonObject
                {
                    ["id"] = kv.Key, ["x"] = kv.Value.Cell.X, ["y"] = kv.Value.Cell.Y,
                    ["crop"] = kv.Value.CropId, ["stage"] = kv.Value.Stage,
                    ["growth"] = kv.Value.Growth.Raw, ["moisture"] = kv.Value.Moisture.Raw,
                    ["pest"] = kv.Value.Pest.Raw, ["mature"] = kv.Value.Mature,
                });
            }
            s["plots"] = arr;
            s["next_id"] = _nextPlotId;
        }

        /// <summary>读回:重建地块表。</summary>
        public void LoadSave(SaveReader r)
        {
            _plots.Clear();
            _plotByCell.Clear();
            JsonObject? s = r.Section("farm");
            if (s?["plots"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                int id = e["id"]!.GetValue<int>();
                var plot = new PlotState
                {
                    Cell = new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>()),
                    CropId = (ushort)e["crop"]!.GetValue<int>(),
                    Stage = (byte)e["stage"]!.GetValue<int>(),
                    Growth = Fp32.FromRaw(e["growth"]!.GetValue<int>()),
                    Moisture = Fp32.FromRaw(e["moisture"]!.GetValue<int>()),
                    Pest = Fp32.FromRaw(e["pest"]!.GetValue<int>()),
                    Mature = e["mature"]!.GetValue<bool>(),
                };
                _plots[id] = plot;
                _plotByCell[plot.Cell] = id;
            }
            _nextPlotId = s["next_id"]?.GetValue<int>() ?? _plots.Count + 1;
        }
    }''')

# ---------- EconomyCore ----------
p = 'src/SimCore/Domain/EconomyCore/EconomyCore.cs'
patch(p, 'using DomainItem = SimCore.Domain.ItemCore;',
      'using DomainItem = SimCore.Domain.ItemCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class EconomyCore : IEconomyQuery\n    {',
      'public sealed class EconomyCore : IEconomyQuery, ISaveSource\n    {')
patch(p, '''        /// <summary>0x18A 订阅:敌对阵营城镇冻结交易并撤单(第一版:撤该城镇全部挂单)。</summary>
        public void OnFactionHostilityChanged(in SimEvent ev)
        {
            // 第一版:无阵营数据,空实现(扩展位;04 §4.9 语义)
        }
    }''',
      '''        /// <summary>0x18A 订阅:敌对阵营城镇冻结交易并撤单(第一版:撤该城镇全部挂单)。</summary>
        public void OnFactionHostilityChanged(in SimEvent ev)
        {
            // 第一版:无阵营数据,空实现(扩展位;04 §4.9 语义)
        }

        // ==================== ISaveSource(06 §6.9:城镇与订单) ====================

        /// <summary>写出:城镇库存/价格缓存/last_settle + 订单簿。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("economy");
            var towns = new JsonObject();
            foreach (KeyValuePair<uint, TownState> kv in _towns)
            {
                var stock = new JsonObject();
                foreach (KeyValuePair<ushort, int> st in kv.Value.Stock) stock[st.Key.ToString()] = st.Value;
                var prices = new JsonObject();
                foreach (KeyValuePair<ushort, Fp32> pc in kv.Value.PriceCache) prices[pc.Key.ToString()] = pc.Value.Raw;
                towns[kv.Key.ToString()] = new JsonObject
                {
                    ["stock"] = stock, ["prices"] = prices, ["last_settle"] = kv.Value.LastSettleTick,
                };
            }
            s["towns"] = towns;
            var orders = new JsonArray();
            foreach (KeyValuePair<uint, MarketOrder> kv in _orders)
            {
                orders.Add(new JsonObject
                {
                    ["id"] = kv.Value.OrderId, ["town"] = kv.Value.TownId, ["owner"] = kv.Value.Owner.Value,
                    ["item"] = kv.Value.ItemId, ["count"] = kv.Value.Count, ["limit"] = kv.Value.Limit.Raw,
                    ["side"] = kv.Value.Side, ["tick"] = kv.Value.Tick,
                });
            }
            s["orders"] = orders;
            s["next_order"] = _nextOrderId;
        }

        /// <summary>读回:重建城镇与订单簿。</summary>
        public void LoadSave(SaveReader r)
        {
            _towns.Clear();
            _orders.Clear();
            JsonObject? s = r.Section("economy");
            if (s == null) return;
            if (s["towns"] is JsonObject towns)
            {
                foreach (KeyValuePair<string, JsonNode?> kv in towns)
                {
                    if (kv.Value is not JsonObject t) continue;
                    var town = new TownState { LastSettleTick = t["last_settle"]?.GetValue<ulong>() ?? 0 };
                    if (t["stock"] is JsonObject stock)
                        foreach (KeyValuePair<string, JsonNode?> st in stock)
                            town.Stock[ushort.Parse(st.Key)] = st.Value!.GetValue<int>();
                    if (t["prices"] is JsonObject prices)
                        foreach (KeyValuePair<string, JsonNode?> pc in prices)
                            town.PriceCache[ushort.Parse(pc.Key)] = Fp32.FromRaw(pc.Value!.GetValue<int>());
                    _towns[uint.Parse(kv.Key)] = town;
                }
            }
            if (s["orders"] is JsonArray orders)
            {
                foreach (JsonNode? node in orders)
                {
                    if (node is not JsonObject o) continue;
                    var order = new MarketOrder
                    {
                        OrderId = o["id"]!.GetValue<uint>(), TownId = o["town"]!.GetValue<uint>(),
                        Owner = new EntityId(o["owner"]!.GetValue<uint>()), ItemId = (ushort)o["item"]!.GetValue<int>(),
                        Count = o["count"]!.GetValue<int>(), Limit = Fp32.FromRaw(o["limit"]!.GetValue<int>()),
                        Side = (byte)o["side"]!.GetValue<int>(), Tick = o["tick"]!.GetValue<ulong>(),
                    };
                    _orders[order.OrderId] = order;
                }
            }
            _nextOrderId = s["next_order"]?.GetValue<uint>() ?? (uint)(_orders.Count + 1);
        }
    }''')

# ---------- MoralityCore ----------
p = 'src/SimCore/Domain/MoralityCore/MoralityCore.cs'
patch(p, 'using DomainEntity = SimCore.Domain.EntityCore;',
      'using DomainEntity = SimCore.Domain.EntityCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class MoralityCore : IMoralityQuery\n    {',
      'public sealed class MoralityCore : IMoralityQuery, ISaveSource\n    {')
patch(p, '''        public bool IsHostile(EntityId a, EntityId b)
        {
            return State(a) == MoralityState.Wanted || State(b) == MoralityState.Wanted;
        }
    }''',
      '''        public bool IsHostile(EntityId a, EntityId b)
        {
            return State(a) == MoralityState.Wanted || State(b) == MoralityState.Wanted;
        }

        // ==================== ISaveSource(06 §6.9:道德值) ====================

        /// <summary>写出:各实体道德值(CompMorality 组件快照)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("morality");
            int count = _world.Count<CompMorality, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompMorality, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                ref CompMorality m = ref _world.Get<CompMorality>(entities[i]);
                s[entities[i].Value.ToString()] = m.Morality;
            }
        }

        /// <summary>读回:恢复道德值(实体由开档流程装配)。</summary>
        public void LoadSave(SaveReader r)
        {
            JsonObject? s = r.Section("morality");
            if (s == null) return;
            foreach (KeyValuePair<string, JsonNode?> kv in s)
            {
                if (kv.Value is not JsonValue v) continue;
                EntityId id = new EntityId(uint.Parse(kv.Key));
                if (_world.Has<CompMorality>(id))
                    _world.Get<CompMorality>(id).Morality = v.GetValue<int>();
            }
        }
    }''')

# ---------- BreedCore ----------
p = 'src/SimCore/Domain/BreedCore/BreedCore.cs'
patch(p, 'using DomainItem = SimCore.Domain.ItemCore;',
      'using DomainItem = SimCore.Domain.ItemCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class BreedCore : IBreedQuery\n    {',
      'public sealed class BreedCore : IBreedQuery, ISaveSource\n    {')
patch(p, '''        public bool IsBreedReady(EntityId id)
        {
            return !_breedCooldownUntil.TryGetValue(id, out ulong until) || _tick >= until;
        }
    }''',
      '''        public bool IsBreedReady(EntityId id)
        {
            return !_breedCooldownUntil.TryGetValue(id, out ulong until) || _tick >= until;
        }

        // ==================== ISaveSource(06 §6.9:繁殖冷却/蛋) ====================

        /// <summary>写出:繁殖冷却表与蛋记录(绝对 tick;pending 基因组为同 tick 瞬态,不存)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("breed");
            var cooldowns = new JsonObject();
            foreach (KeyValuePair<EntityId, ulong> kv in _breedCooldownUntil)
                cooldowns[kv.Key.Value.ToString()] = kv.Value;
            s["cooldowns"] = cooldowns;
            var eggs = new JsonArray();
            foreach (KeyValuePair<EntityId, EggRecord> kv in _eggs)
            {
                eggs.Add(new JsonObject
                {
                    ["egg"] = kv.Key.Value, ["due"] = kv.Value.HatchDueTick,
                    ["owner"] = kv.Value.Owner.Value, ["genome"] = Convert.ToBase64String(kv.Value.Genome),
                });
            }
            s["eggs"] = eggs;
            s["next_correlation"] = _nextCorrelation;
        }

        /// <summary>读回:重建冷却与蛋记录。</summary>
        public void LoadSave(SaveReader r)
        {
            _breedCooldownUntil.Clear();
            _eggs.Clear();
            JsonObject? s = r.Section("breed");
            if (s == null) return;
            if (s["cooldowns"] is JsonObject cooldowns)
                foreach (KeyValuePair<string, JsonNode?> kv in cooldowns)
                    _breedCooldownUntil[new EntityId(uint.Parse(kv.Key))] = kv.Value!.GetValue<ulong>();
            if (s["eggs"] is JsonArray eggs)
            {
                foreach (JsonNode? node in eggs)
                {
                    if (node is not JsonObject e) continue;
                    _eggs[new EntityId(e["egg"]!.GetValue<uint>())] = new EggRecord
                    {
                        HatchDueTick = e["due"]!.GetValue<ulong>(),
                        Owner = new EntityId(e["owner"]!.GetValue<uint>()),
                        Genome = Convert.FromBase64String(e["genome"]!.GetValue<string>()),
                    };
                }
            }
            _nextCorrelation = s["next_correlation"]?.GetValue<uint>() ?? 1;
        }
    }''')

# ---------- QuestCore ----------
p = 'src/SimCore/Domain/QuestCore/QuestCore.cs'
patch(p, 'using DomainItem = SimCore.Domain.ItemCore;',
      'using DomainItem = SimCore.Domain.ItemCore;\nusing System.Text.Json.Nodes;\nusing SimCore.Save;')
patch(p, 'public sealed class QuestCore : IQuestQuery\n    {',
      'public sealed class QuestCore : IQuestQuery, ISaveSource\n    {')
patch(p, '''        public bool IsCompleted(EntityId owner, ushort questRef) => State(owner, questRef) == 2;
    }''',
      '''        public bool IsCompleted(EntityId owner, ushort questRef) => State(owner, questRef) == 2;

        // ==================== ISaveSource(06 §6.9:任务实例) ====================

        /// <summary>写出:任务实例(owner → 任务 → 阶段/计数/完成)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("quests");
            var owners = new JsonObject();
            foreach (KeyValuePair<EntityId, Dictionary<ushort, QuestInstance>> kv in _quests)
            {
                var list = new JsonArray();
                foreach (KeyValuePair<ushort, QuestInstance> q in kv.Value)
                {
                    var counts = new JsonArray();
                    for (int i = 0; i < q.Value.Counts.Length; i++) counts.Add(q.Value.Counts[i]);
                    list.Add(new JsonObject
                    {
                        ["ref"] = q.Key, ["stage"] = q.Value.Stage, ["counts"] = counts, ["done"] = q.Value.Completed,
                    });
                }
                owners[kv.Key.Value.ToString()] = list;
            }
            s["owners"] = owners;
        }

        /// <summary>读回:重建任务实例。</summary>
        public void LoadSave(SaveReader r)
        {
            _quests.Clear();
            JsonObject? s = r.Section("quests");
            if (s?["owners"] is not JsonObject owners) return;
            foreach (KeyValuePair<string, JsonNode?> kv in owners)
            {
                var owned = new Dictionary<ushort, QuestInstance>();
                if (kv.Value is JsonArray list)
                {
                    foreach (JsonNode? node in list)
                    {
                        if (node is not JsonObject q) continue;
                        var counts = new System.Collections.Generic.List<int>();
                        if (q["counts"] is JsonArray countsArr)
                            foreach (JsonNode? c in countsArr) counts.Add(c!.GetValue<int>());
                        owned[(ushort)q["ref"]!.GetValue<int>()] = new QuestInstance
                        {
                            QuestRef = (ushort)q["ref"]!.GetValue<int>(),
                            Stage = (byte)q["stage"]!.GetValue<int>(),
                            Counts = counts.ToArray(),
                            Completed = q["done"]!.GetValue<bool>(),
                        };
                    }
                }
                _quests[new EntityId(uint.Parse(kv.Key))] = owned;
            }
        }
    }''')

print('all patched')
