using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameCore.World;
using Godot;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.Domain.AutoCore;
using SimCore.Domain.BreedCore;
using SimCore.Domain.CombatCore;
using SimCore.Domain.EconomyCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.MoralityCore;
using SimCore.Domain.QuestCore;
using SimCore.Domain.SurvivalCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.Save;
using SimCore.Save.Sqlite;
using SimCore.World;

namespace Utopia.Bridge
{
    public partial class SimHost : Node
    {
        // ==================== 只读查询 ====================

        public int get_block(int x, int y) => _engine?.WorldCore.GetBlock(new Cell(x, y)) ?? 0;

        /// <summary>自然基底地形(忽略覆盖/采集物;1=草,2=石)。表现层 SDF 掩码与清除格回填用。</summary>
        public int natural_base(int x, int y) => _engine?.WorldCore.NaturalBase(new Cell(x, y)) ?? 0;

        // ==================== B1:常加载区块 ====================

        /// <summary>常加载区块数量。</summary>
        public int get_pinned_chunk_count() => _engine?.WorldCore.PinnedChunkCount ?? 0;

        /// <summary>格所在区块是否常加载。</summary>
        public bool is_chunk_pinned(int x, int y)
            => _engine?.WorldCore.IsChunkPinned(new Cell(x, y).ToChunk()) ?? false;

        /// <summary>最近一次加载标记操作的可读失败理由(成功或未操作时为空串)。</summary>
        public string get_loadmark_error() => _engine?.WorldCore.LastLoadMarkError ?? "";

        /// <summary>常加载区块最近被模拟循环访问的 tick(未常加载返回 0)。</summary>
        public long get_pinned_chunk_tick(int x, int y)
            => (long)(_engine?.WorldCore.PinnedChunkLastTick(new Cell(x, y).ToChunk()) ?? 0);

        /// <summary>常加载区块快照 JSON:[{x,y,tick}] (按 X/Y 排序)。</summary>
        public string get_pinned_chunks_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            foreach (ChunkPos cp in _engine.WorldCore.PinnedChunksSorted())
            {
                arr.Add(new JsonObject
                {
                    ["x"] = cp.X,
                    ["y"] = cp.Y,
                    ["tick"] = (long)_engine.WorldCore.PinnedChunkLastTick(cp),
                });
            }
            return arr.ToJsonString();
        }

        // ==================== B2a:工作区 ====================

        /// <summary>工作区数量。</summary>
        public int get_workarea_count() => _engine?.WorldCore.WorkAreaCount ?? 0;

        /// <summary>最近一次工作区操作的可读失败理由(成功或未操作时为空串)。</summary>
        public string get_workarea_error() => _engine?.WorldCore.LastWorkAreaError ?? "";

        /// <summary>工作区快照 JSON:[{id,x,y,radius,owner,teammates}] (按句柄升序)。</summary>
        public string get_workareas_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            foreach (WorkAreaView area in _engine.WorldCore.WorkAreasSorted())
            {
                arr.Add(new JsonObject
                {
                    ["id"] = area.Id,
                    ["x"] = area.Anchor.X,
                    ["y"] = area.Anchor.Y,
                    ["radius"] = area.Radius,
                    ["owner"] = area.Owner.Value,
                    ["teammates"] = area.TeammateCount,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>队友是否已绑定工作区。</summary>
        public bool has_workarea(int npc) => _engine?.WorldCore.HasWorkArea(new EntityId((uint)npc)) ?? false;

        /// <summary>格是否在队友绑定的工作区内。</summary>
        public bool is_cell_in_workarea(int npc, int x, int y)
            => _engine?.WorldCore.IsCellInWorkAreaOf(new EntityId((uint)npc), new Cell(x, y)) ?? false;

        /// <summary>B2a 玩家入口:把队友指派到指定锚点的工作区(仅玩家动作触发)。</summary>
        public bool bind_npc_to_workarea(int npc, int x, int y)
            => _engine != null && _engine.BindNpcToWorkArea(new EntityId((uint)npc), new Cell(x, y));

        /// <summary>B2a 玩家入口:按队友解绑(不影响其他队友与区域)。</summary>
        public bool unbind_npc_workarea(int npc)
            => _engine != null && _engine.UnbindNpcFromWorkArea(new EntityId((uint)npc));

        /// <summary>B2a 自检:把 NPC 指派到其<b>当前所在格</b>的工作区(该格必须恰好是锚点格)。</summary>
        public bool debug_bind_workarea(int npc)
            => _engine != null && _engine.BindNpcToWorkArea(new EntityId((uint)npc));

        /// <summary>
        /// B2a 自检报告:区域内目标数 / 区域外目标数 / 队友实际接活数 / 被拒数。
        /// 目标 = 锚点周围(半径 + 4 格)内可采集地形;区域按切比雪夫半径判定。
        /// </summary>
        public string debug_workarea_report(int npc)
        {
            if (_engine == null) return "{}";
            var id = new EntityId((uint)npc);
            if (!_engine.WorldCore.TryGetWorkAreaOf(id, out WorkAreaView area))
            {
                return $"{{\"bound\":false,\"accepted\":{_engine.WorkAcceptedCount(id)},"
                    + $"\"rejected\":{_engine.WorkRejectedCount(id)}}}";
            }
            int inside = 0, outside = 0;
            int scan = area.Radius + 4;
            for (int dy = -scan; dy <= scan; dy++)
            {
                for (int dx = -scan; dx <= scan; dx++)
                {
                    var c = new Cell(area.Anchor.X + dx, area.Anchor.Y + dy);
                    if (_engine.Content.GatherableOfTerrain(_engine.WorldCore.GetBlock(c)) == 0) continue;
                    if (area.Contains(c)) inside++;
                    else outside++;
                }
            }
            return $"area={area.Id} anchor=({area.Anchor.X},{area.Anchor.Y}) r={area.Radius} "
                + $"teammates={area.TeammateCount} targets_in={inside} targets_out={outside} "
                + $"accepted={_engine.WorkAcceptedCount(id)} rejected={_engine.WorkRejectedCount(id)}";
        }


        /// <summary>成就列表(M5):[{id,name,desc,category,hidden,unlocked,progress,target}]。</summary>
        public string get_achievements_json()
        {
            if (_engine == null) return "[]";
            var list = new System.Text.Json.Nodes.JsonArray();
            var ach = _engine.Achievements;
            for (ushort h = 1; h <= _engine.Content.AchievementCount; h++)
            {
                if (!_engine.Content.TryGetAchievement(h, out AchievementDto d) || d.Id == 0) continue;
                bool unlocked = ach.IsUnlocked(h);
                int progress = d.Objectives.Length > 0 ? ach.ProgressOf(h, 0) : 0;
                int target = d.Objectives.Length > 0 ? d.Objectives[0].Count : 0;
                bool hide = d.Hidden && !unlocked;
                list.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["handle"] = h,
                    ["name"] = hide ? "???" : d.Name,
                    ["desc"] = hide ? "探索后发现" : d.Description,
                    ["category"] = (int)d.Category,
                    ["hidden"] = d.Hidden,
                    ["unlocked"] = unlocked,
                    ["progress"] = Math.Min(progress, target),
                    ["target"] = target,
                });
            }
            return list.ToJsonString();
        }

        /// <summary>覆盖码:-1 = 无覆盖;≥0 = 覆盖方块 ID(0 = Air)。</summary>
        public int get_override_code(int x, int y)
        {
            if (_engine == null) return -1;
            return _engine.WorldCore.TryGetOverride(new Cell(x, y), out ushort block) ? block : -1;
        }

        public bool is_cell_loaded(int x, int y) => _engine?.WorldCore.IsCellLoaded(new Cell(x, y)) ?? false;

        /// <summary>立即加载指定区块(表现层开档预热视野用;绕过 tick 加载预算)。</summary>
        public void ensure_chunk_loaded(int chunkX, int chunkY)
            => _engine?.WorldCore.EnsureLoaded(new Cell(chunkX * ChunkPos.Size, chunkY * ChunkPos.Size));
        public bool is_gatherable_block(int block) => _engine?.Content.GatherableOfTerrain((ushort)block) != 0;

        /// <summary>方块/采集物裸手挖掘 tick(M5 硬度表;未配置 = 12)。</summary>
        public int get_block_hardness(int block)
        {
            if (_engine == null) return 12;
            ushort gid = _engine.Content.GatherableOfTerrain((ushort)block);
            if (gid != 0 && _engine.Content.TryGetGatherable(gid, out GatherableDto g))
                return Math.Max(1, g.Hardness);
            return _engine.Content.TryGetBlock((ushort)block, out BlockDto b) ? Math.Max(1, b.Hardness) : 12;
        }

        /// <summary>方块正确工具类型(0 = 任意;M5)。</summary>
        public int get_block_tool_type(int block)
        {
            if (_engine == null) return 0;
            ushort gid = _engine.Content.GatherableOfTerrain((ushort)block);
            if (gid != 0 && _engine.Content.TryGetGatherable(gid, out GatherableDto g)) return g.ToolType;
            return _engine.Content.TryGetBlock((ushort)block, out BlockDto b) ? b.ToolType : 0;
        }

        /// <summary>方块工具等级门槛(0 = 徒手;M5)。</summary>
        public int get_block_tool_tier(int block)
        {
            if (_engine == null) return 0;
            ushort gid = _engine.Content.GatherableOfTerrain((ushort)block);
            if (gid != 0 && _engine.Content.TryGetGatherable(gid, out GatherableDto g)) return g.ToolTier;
            return _engine.Content.TryGetBlock((ushort)block, out BlockDto b) ? b.ToolTier : 0;
        }

        /// <summary>采集物句柄 → 地形 ID(任务面板显示中文名;0 = 未知)。</summary>
        public int gatherable_terrain(int gatherableId)
            => _engine != null && _engine.Content.TryGetGatherable((ushort)gatherableId, out GatherableDto dto)
                ? dto.TerrainId : 0;

        public bool is_entity_alive(int id) => _engine != null && _engine.Entities.IsAlive(new EntityId((uint)id));
        public bool is_tamed(int id) => _engine != null && _engine.World.Has<CompTaming>(new EntityId((uint)id));
        public int get_entity_race(int id) => _engine?.Entities.RaceOf(new EntityId((uint)id)) ?? 0;
        public int get_entity_max_hp_raw(int id) => _engine != null && _engine.Entities.IsAlive(new EntityId((uint)id))
            ? _engine.Entities.GetMaxHp(new EntityId((uint)id)).Raw : 65536;
        public int get_entity_stat_raw(int id, int statKey) => _engine != null && _engine.Entities.IsAlive(new EntityId((uint)id))
            ? _engine.Entities.GetStat(new EntityId((uint)id), (StatKey)statKey).Raw : 0;
        public int get_entity_hp_pct_raw(int id) => _engine != null && _engine.Entities.IsAlive(new EntityId((uint)id))
            ? _engine.Entities.HpPct(new EntityId((uint)id)).Raw : 0;

        public int get_player_hp_raw() => _engine == null || !_engine.Entities.IsAlive(_engine.Player)
            ? 0 : _engine.World.Get<CompStats>(_engine.Player).Hp.Raw;
        public int get_player_mp_raw() => _engine == null || !_engine.Entities.IsAlive(_engine.Player)
            ? 0 : _engine.World.Get<CompStats>(_engine.Player).Mp.Raw;
        public int get_player_max_hp_raw() => _engine != null && _engine.Entities.IsAlive(_engine.Player)
            ? _engine.Entities.GetMaxHp(_engine.Player).Raw : Gcd;
        public int get_player_max_mp_raw() => _engine != null && _engine.Entities.IsAlive(_engine.Player)
            ? _engine.Entities.GetStat(_engine.Player, StatKey.MaxMp).Raw : Gcd;
        public int get_player_stat_raw(int statKey) => _engine != null && _engine.Entities.IsAlive(_engine.Player)
            ? _engine.Entities.GetStat(_engine.Player, (StatKey)statKey).Raw : 0;

        /// <summary>
        /// B5-b 玩家当前变异:[{id,string_id,name,source}]，顺序 = 获得顺序；无变异 = "[]"。
        /// 名称由 data/mutations 的 name 提供，表现层不再维护中文名表。
        /// </summary>
        public string get_player_mutations_json()
        {
            if (_engine == null) return "[]";
            return MutationViewJson.BuildPlayer(_engine.Entities, _engine.Player);
        }

        /// <summary>B6-a 当前外观预设编号(0 = 默认/无换色;表现层据此取色)。</summary>
        public int get_player_appearance() => _engine?.Appearance.Preset ?? 0;

        /// <summary>B6-a 外观变更版本号(每次轮换 +1;预览层可据此即时刷新)。</summary>
        public int get_player_appearance_version() => _engine?.Appearance.Version ?? 0;

        /// <summary>B6-a 外观预设总数(数据表驱动)。</summary>
        public int get_player_appearance_count() => _engine?.Appearance.PresetCount ?? 0;

        /// <summary>B6-a 轮换到下一套外观;返回新预设编号(无引擎 = 0)。</summary>
        public int cycle_player_appearance() => _engine?.Appearance.Next() ?? 0;

        /// <summary>主动快捷槽数量(S-09:固定 2 个;HUD 只显示可用槽)。</summary>
        public int get_player_skill_count()
        {
            if (_engine == null || !_engine.World.Has<CompActiveSlots>(_engine.Player)) return 0;
            return _engine.World.Get<CompActiveSlots>(_engine.Player).Count;
        }

        /// <summary>技能书条目数(面板显示用)。</summary>
        public int get_player_skill_book_count()
        {
            if (_engine == null || !_engine.World.Has<CompSkills>(_engine.Player)) return 0;
            return _engine.World.Get<CompSkills>(_engine.Player).Count;
        }

        /// <summary>职业技能槽数量(武器技能从该下标开始)。</summary>
        public int get_player_class_skill_count()
        {
            if (_engine == null || !_engine.World.Has<CompSkills>(_engine.Player)) return 0;
            return _engine.World.Get<CompSkills>(_engine.Player).ClassCount;
        }

        public int get_player_skill_ref(int slot)
        {
            return _engine == null ? 0 : _engine.ActiveSkillAt(slot);
        }

        public long get_player_skill_ready_tick(int slot)
        {
            if (_engine == null) return 0;
            ushort skillRef = _engine.ActiveSkillAt(slot);
            if (skillRef == 0 || !_engine.World.Has<CompSkills>(_engine.Player)) return 0;
            ref CompSkills skills = ref _engine.World.Get<CompSkills>(_engine.Player);
            for (int i = 0; i < skills.Count; i++)
                if (skills.Slots[i].SkillRef == skillRef) return (long)skills.Slots[i].ReadyTick;
            return 0;
        }

        /// <summary>主动槽技能等级(0 = 空)。</summary>
        public int get_player_skill_level(int slot)
        {
            if (_engine == null) return 0;
            ushort skillRef = _engine.ActiveSkillAt(slot);
            return skillRef == 0 ? 0 : _engine.SkillLevelOf(_engine.Player, skillRef);
        }

        private const int Gcd = 65536;

        public int get_equipped(int slot) => _engine == null ? 0 : _engine.Items.GetEquipped(_engine.Player, (byte)slot);
        public bool has_knowledge_id(int knowledgeId) => _engine != null && _engine.Items.HasKnowledge(_engine.Player, (ushort)knowledgeId);
        public bool has_knowledge_id_for(int entity, int knowledgeId)
            => _engine != null && _engine.Items.HasKnowledge(new EntityId((uint)entity), (ushort)knowledgeId);
        public int count_item(int entity, int item) => _engine?.Items.Count(new EntityId((uint)entity), (ushort)item) ?? 0;
        public int max_tool_tier(int entity) => _engine?.Items.MaxToolTier(new EntityId((uint)entity)) ?? 0;
        public int warmth_of(int entity) => _engine?.Items.WarmthOf(new EntityId((uint)entity)) ?? 0;

        public int get_entity_at_cell(int x, int y)
        {
            for (int i = 0; i < _cur.Count; i++)
            {
                int id = _cur.Ids[i];
                if (id == get_player_id()) continue;
                if (_cur.Pos[i * 2] == x && _cur.Pos[i * 2 + 1] == y) return id;
            }
            return 0;
        }

        /// <summary>最近 NPC(role=0 任意;range 格)。</summary>
        public int find_nearest_npc(int x, int y, int range, int role)
        {
            int best = 0;
            int bestDist = range + 1;
            for (int i = 0; i < _cur.Count; i++)
            {
                int id = _cur.Ids[i];
                if (!is_npc(id)) continue;
                if (role != 0 && get_npc_role(id) != role) continue;
                int d = Math.Max(Math.Abs(_cur.Pos[i * 2] - x), Math.Abs(_cur.Pos[i * 2 + 1] - y));
                if (d < bestDist) { bestDist = d; best = id; }
            }
            return best;
        }

        public int find_nearest_attackable(int x, int y, int range)
        {
            int best = 0;
            int bestDist = range + 1;
            int player = get_player_id();
            for (int i = 0; i < _cur.Count; i++)
            {
                int id = _cur.Ids[i];
                if (id == player) continue;
                if (is_tamed(id)) continue;
                int d = Math.Max(Math.Abs(_cur.Pos[i * 2] - x), Math.Abs(_cur.Pos[i * 2 + 1] - y));
                if (d < bestDist) { bestDist = d; best = id; }
            }
            return best;
        }

        public int best_tool(int entity)
        {
            if (_engine == null) return 0;
            var stacks = new ItemStackView[ItemCore.MaxSlots];
            int n = _engine.Items.CopyInventory(new EntityId((uint)entity), stacks);
            ushort best = 0;
            int bestTier = 0;
            for (int i = 0; i < n; i++)
            {
                if (!_engine.Content.TryGetItem(stacks[i].ItemId, out ItemDto dto)) continue;
                if (dto.ToolTier > bestTier) { bestTier = dto.ToolTier; best = stacks[i].ItemId; }
            }
            return best;
        }

        public string get_inventory_json(int entity)
        {
            if (_engine == null) return "[]";
            var stacks = new ItemStackView[ItemCore.MaxSlots];
            int n = _engine.Items.CopyInventory(new EntityId((uint)entity), stacks);
            var arr = new JsonArray();
            for (int i = 0; i < n; i++)
            {
                var row = new JsonObject
                {
                    ["item"] = (int)stacks[i].ItemId,
                    ["count"] = stacks[i].Count,
                    ["slot"] = stacks[i].Slot,
                    ["q"] = (int)stacks[i].Quality,
                };
                if (stacks[i].Durability > 0) row["dur"] = stacks[i].Durability;
                if (stacks[i].GenomeHash != 0)
                {
                    byte[]? genome = _engine.Items.GetStackGenome(new EntityId((uint)entity), stacks[i].Slot);
                    if (genome is { Length: > 0 })
                        row["genome"] = Convert.ToBase64String(genome);
                }
                arr.Add(row);
            }
            return arr.ToJsonString();
        }

        public string get_equipped_json()
        {
            var obj = new JsonObject();
            if (_engine != null)
                for (byte slot = 1; slot <= 3; slot++)
                    obj[slot.ToString(CultureInfo.InvariantCulture)] = _engine.Items.GetEquipped(_engine.Player, slot);
            return obj.ToJsonString();
        }

        public string get_item_json(int itemId)
        {
            if (_engine == null || !_engine.Content.TryGetItem((ushort)itemId, out ItemDto dto)) return "{}";
            var obj = new JsonObject
            {
                ["id"] = (int)dto.Id,
                ["string_id"] = _engine.Content.ItemStringId(dto.Id),
                ["main_category"] = (int)dto.MainCategory,
                ["tags"] = (int)dto.Tags,
                ["tool_tier"] = (int)dto.ToolTier,
                ["tool_type"] = (int)dto.ToolType,
                ["equip_slot"] = (int)dto.EquipSlot,
                ["block_id"] = (int)dto.BlockId,
                ["knowledge_req"] = (int)dto.KnowledgeReq,
                ["warmth"] = dto.Warmth,
                ["capture_power"] = dto.CapturePower,
                ["price_base_raw"] = dto.PriceBase.Raw,
                ["durability"] = dto.Durability,
                ["material"] = dto.Material,
                ["crop"] = (int)_engine.Content.CropOfSeed(dto.Id),
                ["attack_range"] = dto.AttackRange,
                ["ammo_item"] = (int)dto.AmmoItem,
            };
            return obj.ToJsonString();
        }

        // ==================== M2 只读查询 ====================

        /// <summary>全部农业地块(表现层作物渲染)。</summary>
        public string get_plots_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.FarmPlots.PlotCount; i++)
            {
                PlotView p = _engine.FarmPlots.GetPlotAt(i);
                if (p.CropId == 0) continue;
                _engine.Content.TryGetCrop(p.CropId, out CropDto crop);
                arr.Add(new JsonObject
                {
                    ["id"] = p.PlotId, ["x"] = p.Cell.X, ["y"] = p.Cell.Y,
                    ["crop"] = (int)p.CropId, ["stage"] = (int)p.Stage,
                    ["stages"] = crop.Stages.Length,
                    ["growth"] = p.Growth.Raw, ["progress"] = p.StageProgress.Raw,
                    ["moisture"] = p.Moisture.Raw, ["pest"] = p.Pest.Raw,
                    ["mature"] = p.Mature, ["owner"] = p.Owner.Value,
                    ["fertility"] = p.Fertility.Raw, ["farmland"] = p.IsFarmland,
                    ["near_water"] = _engine.WorldCore.NearWater(p.Cell, 3),
                    ["watered_today"] = p.WateredToday,
                    ["regrow_left"] = p.RegrowDaysLeft,
                    ["harvest_count"] = p.HarvestCount,
                    ["dead"] = p.Dead, ["death_reason"] = (int)p.DeathReason,
                    ["fert_id"] = (int)p.FertilizerId, ["fert_days"] = p.FertilizerDaysLeft,
                    ["fert_item"] = _engine.Content.TryGetFertilizer(p.FertilizerId, out FertilizerDto fd)
                        ? (int)fd.ItemId : 0,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>农事汇总(待浇水/可收/虫害/枯死;种田 v2)。</summary>
        public string get_farm_summary_json()
        {
            if (_engine == null) return "{}";
            int needWater = 0, mature = 0, pest = 0, dead = 0;
            for (int i = 0; i < _engine.FarmPlots.PlotCount; i++)
            {
                PlotView p = _engine.FarmPlots.GetPlotAt(i);
                if (p.CropId == 0) continue;
                if (p.Dead) dead++;
                else
                {
                    if (!p.WateredToday) needWater++;
                    if (p.Mature) mature++;
                    if (p.Pest.Raw > 0) pest++;
                }
            }
            return new JsonObject
            {
                ["plots"] = _engine.FarmPlots.PlotCount,
                ["need_water"] = needWater,
                ["mature"] = mature,
                ["pest"] = pest,
                ["dead"] = dead,
            }.ToJsonString();
        }

        /// <summary>行情摘要(当前节气 + 需求倍率;商店/经济面板显示)。</summary>
        public string get_market_summary_json()
        {
            if (_engine == null) return "{}";
            int day = SimCore.Infra.Calendar.DayOfYear(_engine.TickCount);
            byte term = SimCore.Infra.Calendar.TermOfDay(day);
            return new JsonObject
            {
                ["term"] = (int)term,
                ["day_of_year"] = day,
                ["demand_pct"] = _engine.Economy.CurrentDemandPercent,
            }.ToJsonString();
        }

        public string get_plot_at_json(int x, int y)
        {
            if (_engine == null) return "{}";
            int plotId = _engine.FarmPlots.PlotIdAtCell(new Cell(x, y));
            if (plotId == 0) return "{}";
            PlotView p = _engine.FarmPlots.GetPlot(plotId);
            _engine.Content.TryGetCrop(p.CropId, out CropDto crop);
            return new JsonObject
            {
                ["id"] = p.PlotId, ["crop"] = (int)p.CropId, ["stage"] = (int)p.Stage,
                ["stages"] = crop.Stages.Length, ["growth"] = p.Growth.Raw,
                ["moisture"] = p.Moisture.Raw, ["pest"] = p.Pest.Raw,
                ["mature"] = p.Mature, ["owner"] = p.Owner.Value,
                ["fertility"] = p.Fertility.Raw, ["farmland"] = p.IsFarmland,
                ["near_water"] = _engine.WorldCore.NearWater(p.Cell, 3),
                ["watered_today"] = p.WateredToday,
                ["regrow_left"] = p.RegrowDaysLeft,
                ["harvest_count"] = p.HarvestCount,
                ["dead"] = p.Dead, ["death_reason"] = (int)p.DeathReason,
                ["fert_id"] = (int)p.FertilizerId, ["fert_days"] = p.FertilizerDaysLeft,
                ["fert_item"] = _engine.Content.TryGetFertilizer(p.FertilizerId, out FertilizerDto fd2)
                    ? (int)fd2.ItemId : 0,
                ["suitability"] = CropGrowth.Suitability(crop,
                    SimCore.Infra.Calendar.DayOfYear(_engine.TickCount)).Raw,
            }.ToJsonString();
        }

        /// <summary>作物静态信息(名称由客户端按种子/产物物品名显示)。</summary>
        public string get_crop_json(int cropId)
        {
            if (_engine == null || !_engine.Content.TryGetCrop((ushort)cropId, out CropDto crop)) return "{}";
            return new JsonObject
            {
                ["id"] = (int)crop.Id,
                ["seed"] = (int)crop.SeedItemId,
                ["yield_item"] = crop.Yields.Length > 0 ? (int)crop.Yields[0].ItemId : 0,
                ["stages"] = crop.Stages.Length,
            }.ToJsonString();
        }

        /// <summary>品种库基因组性状(增量口径 raw;无品种 = 空对象)。</summary>
        public string get_cultivar_json(int cropId)
        {
            if (_engine == null || !_engine.Content.TryGetCrop((ushort)cropId, out CropDto crop)) return "{}";
            System.ReadOnlySpan<byte> genome = _engine.FarmPlots.GetCultivar((ushort)cropId);
            if (genome.Length == 0 || !_engine.Content.TryGetGene(crop.GeneTableId, out GeneDto gene)) return "{}";
            Span<StatModifier> mods = stackalloc StatModifier[64];
            int n = GeneticsEngine.Phenotype(genome, gene, mods);
            int growth = 0, yield = 0, resist = 0, hardy = 0;
            for (int i = 0; i < n; i++)
            {
                int v = mods[i].Mode == StatMode.Mult ? mods[i].Value.Raw - 65536 : mods[i].Value.Raw;
                switch ((StatKey)(ushort)mods[i].StatKey)
                {
                    case StatKey.CropGrowth: growth += v; break;
                    case StatKey.CropYield: yield += v; break;
                    case StatKey.CropPestResist: resist += v; break;
                    case StatKey.CropHardiness: hardy += v; break;
                }
            }
            return new JsonObject
            {
                ["crop"] = (int)cropId, ["growth"] = growth, ["yield"] = yield,
                ["resist"] = resist, ["hardiness"] = hardy,
            }.ToJsonString();
        }

        public string get_eggs_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.Breeds.EggCount; i++)
            {
                EggView e = _engine.Breeds.EggAt(i);
                arr.Add(new JsonObject
                {
                    ["id"] = e.Egg.Value, ["race"] = (int)e.RaceRef,
                    ["x"] = e.Cell.X, ["y"] = e.Cell.Y,
                    ["due"] = (long)e.HatchDueTick, ["owner"] = e.Owner.Value,
                });
            }
            return arr.ToJsonString();
        }

        public string get_morality_json()
        {
            if (_engine == null) return "{}";
            var id = _engine.Player;
            return new JsonObject
            {
                ["value"] = _engine.Morality.Morality(id),
                ["state"] = (int)_engine.Morality.State(id),
            }.ToJsonString();
        }

        /// <summary>M4 派系声望列表(玩家视角;无 factions 数据 = [])。</summary>
        public string get_factions_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (ushort h = 1; h <= _engine.Content.FactionCount; h++)
            {
                if (!_engine.Content.TryGetFaction(h, out FactionDto f)) continue;
                arr.Add(new JsonObject
                {
                    ["id"] = (int)f.Id,
                    ["name_key"] = f.NameKey,
                    ["rep"] = _engine.Morality.FactionReputation(_engine.Player, h),
                    ["hostile"] = _engine.Morality.IsFactionHostile(_engine.Player, h),
                    ["threshold"] = f.HostileThreshold,
                });
            }
            return arr.ToJsonString();
        }

        public bool is_npc(int id)
            => _engine != null && _engine.World.Has<CompNpc>(new EntityId((uint)id))
               && _engine.World.Get<CompNpc>(new EntityId((uint)id)).Role != NpcRoles.None;

        public int get_npc_count() => _engine?.NpcCount ?? 0;

        public int get_npc_role(int id)
            => _engine != null && _engine.World.Has<CompNpc>(new EntityId((uint)id))
                ? _engine.World.Get<CompNpc>(new EntityId((uint)id)).Role : 0;

        public int get_npc_name_index(int id)
            => _engine != null && _engine.World.Has<CompNpc>(new EntityId((uint)id))
                ? _engine.World.Get<CompNpc>(new EntityId((uint)id)).NameIndex : 0;

        /// <summary>默认城镇:首个内容城镇;无 towns 数据 = 旧 townId 1。</summary>
        private uint DefaultTownId()
        {
            if (_engine == null) return 1;
            for (ushort h = 1; h <= _engine.Content.TownCount; h++)
                if (_engine.Content.TryGetTown(h, out TownDto d) && d.Id != 0) return d.Id;
            return 1;
        }

        public bool can_trade()
            => can_trade_at((int)DefaultTownId());

        public bool can_trade_at(int townId)
            => _engine != null && _engine.Economy.CanTrade(_engine.Player, (uint)townId);

        public string get_shop_json() => get_shop_json_at((int)DefaultTownId());

        public string get_shop_json_at(int townId)
        {
            if (_engine == null) return "[]";
            Span<ShopEntry> entries = stackalloc ShopEntry[EconomyCore.MaxShopEntries];
            int n = _engine.Economy.CopyShop(_engine.Player, (uint)townId, entries);
            var arr = new JsonArray();
            for (int i = 0; i < n; i++)
            {
                arr.Add(new JsonObject
                {
                    ["item"] = (int)entries[i].ItemId, ["stock"] = entries[i].Stock,
                    ["buy"] = entries[i].BuyPrice.Raw, ["sell"] = entries[i].SellPrice.Raw,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>M4 多城镇:内容城镇列表(坐标/派系/名称键;无数据 = [])。</summary>
        public string get_towns_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (ushort h = 1; h <= _engine.Content.TownCount; h++)
            {
                if (!_engine.Content.TryGetTown(h, out TownDto t) || t.Id == 0) continue;
                arr.Add(new JsonObject
                {
                    ["id"] = (int)t.Id, ["name_key"] = t.NameKey,
                    ["x"] = t.X, ["y"] = t.Y, ["faction"] = (int)t.FactionRef,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>M5:主线 Boss 巢穴中心(未生成 = {})。</summary>
        public string get_boss_lair_json()
        {
            if (_engine == null) return "{}";
            Cell c = _engine.BossLairCell;
            if (c.X == int.MaxValue) return "{}";
            return new JsonObject { ["x"] = c.X, ["y"] = c.Y }.ToJsonString();
        }

        /// <summary>最近城镇 ID(数据优先;无数据 = 1)。</summary>
        public int get_nearest_town_id(int x, int y)
        {
            if (_engine == null || _engine.Content.TownCount == 0) return 1;
            int best = 0;
            long bestDist = long.MaxValue;
            for (ushort h = 1; h <= _engine.Content.TownCount; h++)
            {
                if (!_engine.Content.TryGetTown(h, out TownDto t) || t.Id == 0) continue;
                long dx = t.X - x, dy = t.Y - y;
                long dist = dx * dx + dy * dy;
                if (dist < bestDist) { bestDist = dist; best = t.Id; }
            }
            return best == 0 ? 1 : best;
        }

        public string get_town_name(int townId)
        {
            if (_engine != null && _engine.Content.TryGetTown((ushort)townId, out TownDto t))
                return t.NameKey;
            return "";
        }

    }
}
