using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;
using System.Text.Json.Nodes;
using SimCore.Save;


namespace SimCore.Domain.FarmCore
{
    public sealed partial class FarmCore : IFarmQuery, ISaveSource
    {
        private void QueueTransfer(EntityId from, EntityId to, ushort itemId, int qty, byte reason,
            byte[]? genome = null, byte quality = 0)
        {
            uint genomeHandle = genome != null && genome.Length > 0 ? _arena.AllocBytes(genome) : 0;
            var transfer = new DomainItem.TransferPayload(from, to, itemId, qty, reason, genomeHandle, quality);
            uint h = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, from, Fp32.Zero, h));
        }

        // ==================== IFarmQuery 实现 ====================

        public PlotView GetPlot(int plotId)
        {
            if (!_plots.TryGetValue(plotId, out PlotState? plot))
                return default;
            return ToView(plotId, plot);
        }

        public Fp32 GetMoisture(int plotId) => GetPlot(plotId).Moisture;

        public bool IsMature(int plotId) => GetPlot(plotId).Mature;

        /// <summary>
        /// 测试专用:跳过生长日结算,直接把地块置为成熟终态(与
        /// <see cref="SimEngine.DebugFarmAdvance"/> 同一调试口径,不改变玩法默认)。
        /// 用于验收场景快速满足「有成熟作物」的前提,避免每条用例空跑数千 tick。
        /// </summary>
        public void DebugSetMature(int plotId)
        {
            if (!_plots.TryGetValue(plotId, out PlotState? plot) || plot.CropId == 0) return;
            plot.Mature = true;
            if (_content.TryGetCrop(plot.CropId, out CropDto crop))
            {
                plot.Stage = (byte)crop.Stages.Length;
                plot.StageProgress = Fp32.One;
            }
        }

        public int PlotCount => _plots.Count;

        public PlotView GetPlotAt(int index)
        {
            if (index < 0 || index >= _plots.Count) return default;
            int[] ids = new int[_plots.Count];
            _plots.Keys.CopyTo(ids, 0);
            Array.Sort(ids);
            return ToView(ids[index], _plots[ids[index]]);
        }

        public int PlotIdAtCell(Cell cell)
        {
            return _plotByCell.TryGetValue(cell, out int plotId) ? plotId : 0;
        }

        public ReadOnlySpan<byte> GetCultivar(ushort cropId)
        {
            return _cultivars.TryGetValue(cropId, out byte[]? genome)
                ? genome.AsSpan()
                : ReadOnlySpan<byte>.Empty;
        }

        public ReadOnlySpan<byte> GetPlotGenome(int plotId)
        {
            return _plots.TryGetValue(plotId, out PlotState? plot)
                ? plot.Genome.AsSpan()
                : ReadOnlySpan<byte>.Empty;
        }

        private static PlotView ToView(int plotId, PlotState plot)
        {
            int stageCount = Math.Max(1, (int)plot.StageCount);
            Fp32 overall = plot.Mature || plot.RegrowDaysLeft > 0
                ? Fp32.One
                : Fp32.Clamp((Fp32.FromInt(plot.Stage) + plot.StageProgress)
                             / Fp32.FromInt(stageCount), Fp32.Zero, Fp32.One);
            return new PlotView(plotId, plot.Cell, plot.CropId, plot.Stage, overall,
                plot.StageProgress, plot.Moisture, plot.Pest, plot.Mature, plot.Owner,
                plot.Fertility, plot.IsFarmland, plot.RegrowDaysLeft, plot.HarvestCount,
                plot.Dead, plot.DeathReason, plot.FertilizerId, plot.FertilizerDaysLeft,
                plot.WateredToday);
        }

        // ==================== ISaveSource(06 §6.9:地块表) ====================

        /// <summary>写出:地块表(含基因组/主人)+ 品种库 + 下一地块 ID + 随机流。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("farm");
            var arr = new JsonArray();
            foreach (KeyValuePair<int, PlotState> kv in _plots)
            {
                arr.Add(new JsonObject
                {
                    ["id"] = kv.Key, ["x"] = kv.Value.Cell.X, ["y"] = kv.Value.Cell.Y,
                    ["crop"] = (int)kv.Value.CropId, ["stage"] = (int)kv.Value.Stage,
                    ["progress"] = kv.Value.StageProgress.Raw,
                    ["moisture"] = kv.Value.Moisture.Raw,
                    ["pest"] = kv.Value.Pest.Raw, ["mature"] = kv.Value.Mature,
                    ["owner"] = kv.Value.Owner.Value,
                    ["genome"] = Convert.ToBase64String(kv.Value.Genome),
                    ["fertility"] = kv.Value.Fertility.Raw,
                    ["farmland"] = kv.Value.IsFarmland,
                    ["watered_today"] = kv.Value.WateredToday,
                    ["watered_yesterday"] = kv.Value.WateredYesterday,
                    ["regrow_left"] = kv.Value.RegrowDaysLeft,
                    ["harvest_count"] = kv.Value.HarvestCount,
                    ["planted_day"] = kv.Value.PlantedDay,
                    ["dead"] = kv.Value.Dead,
                    ["death_reason"] = (int)kv.Value.DeathReason,
                    ["fert_id"] = (int)kv.Value.FertilizerId,
                    ["fert_days"] = kv.Value.FertilizerDaysLeft,
                    ["pest_immune"] = kv.Value.PestImmuneDays,
                    ["last_family"] = (int)kv.Value.LastFamily,
                });
            }
            s["plots"] = arr;
            s["next_id"] = _nextPlotId;
            var cultivars = new JsonObject();
            foreach (KeyValuePair<ushort, byte[]> kv in _cultivars)
                cultivars[kv.Key.ToString()] = Convert.ToBase64String(kv.Value);
            s["cultivars"] = cultivars;
            (ulong p0, ulong p1) = _pestRng.State;
            (ulong q0, ulong q1) = _plantRng.State;
            (ulong c0, ulong c1) = _crossRng.State;
            s["pest_rng"] = new JsonObject { ["s0"] = p0, ["s1"] = p1 };
            s["plant_rng"] = new JsonObject { ["s0"] = q0, ["s1"] = q1 };
            s["cross_rng"] = new JsonObject { ["s0"] = c0, ["s1"] = c1 };
        }

        /// <summary>读回:重建地块表/品种库;M1 通用地块(crop=0)跳过。</summary>
        public void LoadSave(SaveReader r)
        {
            _plots.Clear();
            _plotByCell.Clear();
            _cultivars.Clear();
            _nextPlotId = 1;
            JsonObject? s = r.Section("farm");
            if (s == null) return;

            if (s["pest_rng"] is JsonObject pestRng)
                _pestRng = RngStream.FromState(pestRng["s0"]!.GetValue<ulong>(), pestRng["s1"]!.GetValue<ulong>());
            if (s["plant_rng"] is JsonObject plantRng)
                _plantRng = RngStream.FromState(plantRng["s0"]!.GetValue<ulong>(), plantRng["s1"]!.GetValue<ulong>());
            if (s["cross_rng"] is JsonObject crossRng)
                _crossRng = RngStream.FromState(crossRng["s0"]!.GetValue<ulong>(), crossRng["s1"]!.GetValue<ulong>());
            if (s["cultivars"] is JsonObject cultivars)
            {
                foreach (KeyValuePair<string, JsonNode?> kv in cultivars)
                {
                    if (kv.Value is JsonValue v)
                        _cultivars[ushort.Parse(kv.Key)] = Convert.FromBase64String(v.GetValue<string>());
                }
            }

            if (s["plots"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                ushort cropId = (ushort)e["crop"]!.GetValue<int>();
                if (cropId == 0) continue; // M1 通用地块无作物定义,丢弃
                int id = e["id"]!.GetValue<int>();
                var plot = new PlotState
                {
                    Cell = new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>()),
                    CropId = cropId,
                    Owner = new EntityId(e["owner"]?.GetValue<uint>() ?? 0),
                    Stage = (byte)e["stage"]!.GetValue<int>(),
                    StageCount = _content.TryGetCrop(cropId, out CropDto loadedCrop)
                        ? (byte)Math.Clamp(loadedCrop.Stages.Length, 1, 255)
                        : (byte)1,
                    StageProgress = Fp32.FromRaw(e["progress"]?.GetValue<int>()
                                                 ?? e["growth"]?.GetValue<int>() ?? 0),
                    Moisture = Fp32.FromRaw(e["moisture"]!.GetValue<int>()),
                    Pest = Fp32.FromRaw(e["pest"]!.GetValue<int>()),
                    Mature = e["mature"]!.GetValue<bool>(),
                    Genome = e["genome"] is JsonValue g
                        ? Convert.FromBase64String(g.GetValue<string>())
                        : Array.Empty<byte>(),
                    Fertility = Fp32.FromRaw(e["fertility"]?.GetValue<int>() ?? Fp32.OneRaw),
                    IsFarmland = e["farmland"]?.GetValue<bool>() ?? false,
                    WateredToday = e["watered_today"]?.GetValue<bool>() ?? false,
                    WateredYesterday = e["watered_yesterday"]?.GetValue<bool>() ?? false,
                    RegrowDaysLeft = e["regrow_left"]?.GetValue<int>() ?? 0,
                    HarvestCount = e["harvest_count"]?.GetValue<int>() ?? 0,
                    PlantedDay = e["planted_day"]?.GetValue<int>() ?? 0,
                    Dead = e["dead"]?.GetValue<bool>() ?? false,
                    DeathReason = (byte)(e["death_reason"]?.GetValue<int>() ?? 0),
                    FertilizerId = (ushort)(e["fert_id"]?.GetValue<int>() ?? 0),
                    FertilizerDaysLeft = e["fert_days"]?.GetValue<int>() ?? 0,
                    PestImmuneDays = e["pest_immune"]?.GetValue<int>() ?? 0,
                    LastFamily = (byte)(e["last_family"]?.GetValue<int>() ?? 0xFF),
                };
                _plots[id] = plot;
                _plotByCell[plot.Cell] = id;
            }
            _nextPlotId = s["next_id"]?.GetValue<int>() ?? (_plots.Count == 0 ? 1 : MaxPlotId() + 1);
        }

        private int MaxPlotId()
        {
            int max = 0;
            foreach (int id in _plots.Keys) if (id > max) max = id;
            return max;
        }

        /// <summary>作物性状(0 基线 = 1 生长/产量倍率,0 抗虫,0 耐候)。</summary>
        private struct CropTraits
        {
            public Fp32 Growth;
            public Fp32 Yield;
            public Fp32 PestResist;
            public Fp32 Hardiness;

            public CropTraits(Fp32 growth, Fp32 yield, Fp32 pestResist, Fp32 hardiness)
            {
                Growth = growth;
                Yield = yield;
                PestResist = pestResist;
                Hardiness = hardiness;
            }
        }
    }
}
