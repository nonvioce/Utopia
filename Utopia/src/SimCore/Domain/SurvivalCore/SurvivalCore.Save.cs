using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Save;

namespace SimCore.Domain.SurvivalCore
{
    public sealed partial class SurvivalCore
    {
        // ==================== ISaveSource(M1:需求值 + 疾病) ====================

        /// <summary>写出:每实体需求四值 + 疾病实例(含潜伏) + 低温暴露(全部 raw/绝对 tick)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("survival");
            var needs = new JsonArray();
            foreach (KeyValuePair<EntityId, EntityStateNeeds> kv in SnapshotNeeds())
            {
                needs.Add(new JsonObject
                {
                    ["id"] = kv.Key.Value, ["h"] = kv.Value.Hunger.Raw, ["t"] = kv.Value.Thirst.Raw,
                    ["bt"] = kv.Value.BodyTemp.Raw, ["d"] = kv.Value.Disease.Raw,
                });
            }
            s["needs"] = needs;

            var diseases = new JsonArray();
            foreach (KeyValuePair<EntityId, List<DiseaseInstance>> kv in _diseases)
            {
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    DiseaseInstance d = kv.Value[i];
                    diseases.Add(new JsonObject
                    {
                        ["id"] = kv.Key.Value, ["did"] = (int)d.DiseaseId, ["active"] = d.Active,
                        ["at"] = d.ActiveAtTick, ["applied"] = d.StatusApplied, ["src"] = d.Source.Value,
                    });
                }
            }
            s["diseases"] = diseases;

            var cold = new JsonArray();
            foreach (KeyValuePair<EntityId, int> kv in _coldExposure)
                cold.Add(new JsonObject { ["id"] = kv.Key.Value, ["ticks"] = kv.Value });
            s["cold"] = cold;

            // 难度衰减残差(读档后继续累加,避免分数衰减相位漂移)。
            s["hunger_carry"] = _hungerCarry;
            s["thirst_carry"] = _thirstCarry;

            // 变异物抽取流状态(B5-a):读档后随机序列从原位置继续。
            (ulong ms0, ulong ms1) = _mutagenRng.State;
            s["mutagen_rng"] = new JsonObject { ["s0"] = ms0, ["s1"] = ms1 };
        }

        /// <summary>读回:覆盖实体需求与疾病表(实体须已由 EntityCore 重建)。</summary>
        public void LoadSave(SaveReader r)
        {
            _diseases.Clear();
            _coldExposure.Clear();
            _criticalMask.Clear();
            _needBuckets.Clear();
            JsonObject? s = r.Section("survival");
            if (s == null) return;

            if (s["needs"] is JsonArray needs)
            {
                foreach (JsonNode? node in needs)
                {
                    if (node is not JsonObject e) continue;
                    EntityId id = new EntityId(e["id"]!.GetValue<uint>());
                    if (!_world.Has<CompNeeds>(id)) continue;
                    _world.Get<CompNeeds>(id) = new CompNeeds
                    {
                        Hunger = Fp32.FromRaw(e["h"]?.GetValue<int>() ?? Fp32.OneRaw),
                        Thirst = Fp32.FromRaw(e["t"]?.GetValue<int>() ?? Fp32.OneRaw),
                        BodyTemp = Fp32.FromRaw(e["bt"]?.GetValue<int>() ?? Fp32.FromInt(20).Raw),
                        Disease = Fp32.FromRaw(e["d"]?.GetValue<int>() ?? 0),
                    };
                }
            }

            if (s["diseases"] is JsonArray diseases)
            {
                foreach (JsonNode? node in diseases)
                {
                    if (node is not JsonObject e) continue;
                    EntityId id = new EntityId(e["id"]!.GetValue<uint>());
                    if (!_diseases.TryGetValue(id, out List<DiseaseInstance>? list))
                    {
                        list = new List<DiseaseInstance>(2);
                        _diseases.Add(id, list);
                    }
                    list.Add(new DiseaseInstance
                    {
                        DiseaseId = (ushort)e["did"]!.GetValue<int>(),
                        Active = e["active"]?.GetValue<bool>() ?? true,
                        ActiveAtTick = e["at"]?.GetValue<ulong>() ?? 0,
                        StatusApplied = e["applied"]?.GetValue<bool>() ?? false,
                        Source = new EntityId(e["src"]?.GetValue<uint>() ?? 0),
                    });
                }
            }

            if (s["cold"] is JsonArray cold)
            {
                foreach (JsonNode? node in cold)
                {
                    if (node is not JsonObject e) continue;
                    _coldExposure[new EntityId(e["id"]!.GetValue<uint>())] = e["ticks"]!.GetValue<int>();
                }
            }

            // 难度衰减残差(SetDifficulty 已在 meta 载入时清零,此处恢复存档值)。
            _hungerCarry = s["hunger_carry"]?.GetValue<long>() ?? 0;
            _thirstCarry = s["thirst_carry"]?.GetValue<long>() ?? 0;

            if (s["mutagen_rng"] is JsonObject mr)
                _mutagenRng = RngStream.FromState(mr["s0"]!.GetValue<ulong>(), mr["s1"]!.GetValue<ulong>());
        }

        /// <summary>需求快照(实体 ID 升序,确定性写出序)。</summary>
        private List<KeyValuePair<EntityId, EntityStateNeeds>> SnapshotNeeds()
        {
            int count = _world.Count<CompNeeds, CompStats>();
            var result = new List<KeyValuePair<EntityId, EntityStateNeeds>>(count);
            if (count == 0) return result;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompNeeds, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (!_entityQuery.IsAlive(id)) continue;
                ref CompNeeds n = ref _world.Get<CompNeeds>(id);
                result.Add(new KeyValuePair<EntityId, EntityStateNeeds>(id,
                    new EntityStateNeeds { Hunger = n.Hunger, Thirst = n.Thirst, BodyTemp = n.BodyTemp, Disease = n.Disease }));
            }
            result.Sort(static (a, b) => a.Key.Value.CompareTo(b.Key.Value));
            return result;
        }

        private struct EntityStateNeeds
        {
            public Fp32 Hunger, Thirst, BodyTemp, Disease;
        }
    }
}
