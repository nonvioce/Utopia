using System;
using System.Collections.Generic;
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
        // ==================== M3 自动化/小队查询 ====================

        public int machine_id(string id) => _engine?.Content.MachineIdOf(id) ?? 0;

        public string get_machine_error() => _engine?.Auto.LastPlaceError ?? string.Empty;

        public string get_machine_json(int machineId)
        {
            if (_engine == null || !_engine.Auto.TryGetMachine((uint)machineId, out MachineView v)) return "{}";
            _engine.Content.TryGetMachine(v.MachineRef, out MachineDto dto);
            var inputs = new JsonArray();
            for (int i = 0; i < _engine.Auto.InputCount(v.MachineId); i++)
                if (_engine.Auto.TryGetInput(v.MachineId, i, out ushort item, out int qty))
                    inputs.Add(new JsonObject { ["item"] = (int)item, ["qty"] = qty });
            var outputs = new JsonArray();
            for (int i = 0; i < _engine.Auto.OutputCount(v.MachineId); i++)
                if (_engine.Auto.TryGetOutput(v.MachineId, i, out ushort item, out int qty))
                    outputs.Add(new JsonObject { ["item"] = (int)item, ["qty"] = qty });
            var procIn = new JsonArray();
            var procOut = new JsonArray();
            if (dto.Process != null)
            {
                for (int i = 0; i < dto.Process.Value.Inputs.Length; i++) procIn.Add((int)dto.Process.Value.Inputs[i]);
                for (int i = 0; i < dto.Process.Value.Outputs.Length; i++) procOut.Add((int)dto.Process.Value.Outputs[i]);
            }
            return new JsonObject
            {
                ["id"] = (int)v.MachineId, ["ref"] = (int)v.MachineRef,
                ["x"] = v.Cell.X, ["y"] = v.Cell.Y, ["state"] = (int)v.State,
                ["reason"] = (int)v.Reason, ["rot"] = (int)v.Rot, ["signal"] = v.Signal,
                ["clock_period"] = v.ClockPeriod, ["piston"] = v.PistonExtended,
                ["busy"] = v.Busy, ["logic"] = v.LogicOn,
                ["category"] = (int)dto.Category,
                ["farm_actions"] = (int)dto.FarmActions, ["farm_radius"] = dto.FarmRadius,
                ["spawn_race"] = (int)dto.SpawnRaceRef, ["logic_role"] = (int)dto.LogicRole,
                ["process_inputs"] = procIn, ["process_outputs"] = procOut,
                ["inputs"] = inputs, ["outputs"] = outputs,
            }.ToJsonString();
        }

        private static JsonObject MachineListRow(in MachineView v)
        {
            return new JsonObject
            {
                ["id"] = (int)v.MachineId, ["ref"] = (int)v.MachineRef,
                ["x"] = v.Cell.X, ["y"] = v.Cell.Y, ["state"] = (int)v.State,
                ["rot"] = (int)v.Rot, ["signal"] = v.Signal, ["reason"] = (int)v.Reason,
                ["busy"] = v.Busy, ["logic"] = v.LogicOn,
                ["wire_color"] = (int)v.WireColor,
                ["in"] = v.InputCount, ["out"] = v.OutputCount,
            };
        }

        public string get_machines_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.Auto.MachineCount; i++)
            {
                MachineView v = _engine.Auto.MachineAt(i);
                arr.Add(MachineListRow(v));
            }
            return arr.ToJsonString();
        }

        public string get_machines_near_json(int x, int y, int range)
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.Auto.MachineCount; i++)
            {
                MachineView v = _engine.Auto.MachineAt(i);
                if (Math.Max(Math.Abs(v.Cell.X - x), Math.Abs(v.Cell.Y - y)) > range) continue;
                arr.Add(MachineListRow(v));
            }
            return arr.ToJsonString();
        }

        public int machine_at_cell(int x, int y)
            => (int)(_engine?.Auto.MachineIdAtCell(new Cell(x, y)) ?? 0);

        public int machine_at(int x, int y) => machine_at_cell(x, y);

        /// <summary>旋转机器(P3:0=N/1=E/2=S/3=W)。</summary>
        public bool set_machine_rotation(int machineId, int rot)
            => _engine != null && rot >= 0 && rot <= 3 && _engine.Auto.SetMachineRotation((uint)machineId, (byte)rot);

        /// <summary>设置时钟周期(tick)。</summary>
        public bool set_clock_period(int machineId, int ticks)
            => _engine != null && _engine.Auto.SetClockPeriod((uint)machineId, ticks);

        /// <summary>信号覆盖层:机器 id/格/信号/朝向。</summary>
        public string get_signal_overlay_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.Auto.MachineCount; i++)
            {
                MachineView v = _engine.Auto.MachineAt(i);
                if (!_engine.Auto.TryGetMachine(v.MachineId, out MachineView full)) continue;
                arr.Add(new JsonObject
                {
                    ["id"] = (int)full.MachineId, ["x"] = full.Cell.X, ["y"] = full.Cell.Y,
                    ["signal"] = full.Signal, ["rot"] = (int)full.Rot,
                    ["clock"] = full.ClockPeriod,
                });
            }
            return arr.ToJsonString();
        }

        public string get_network_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _engine.Auto.EdgeCount; i++)
            {
                if (!_engine.Auto.TryGetEdge(i, out uint from, out uint to, out byte kind)) continue;
                if (!_engine.Auto.TryGetMachine(from, out MachineView a)
                    || !_engine.Auto.TryGetMachine(to, out MachineView b)) continue;
                arr.Add(new JsonObject
                {
                    ["kind"] = (int)kind,
                    ["ax"] = a.Cell.X, ["ay"] = a.Cell.Y,
                    ["bx"] = b.Cell.X, ["by"] = b.Cell.Y,
                });
            }
            return arr.ToJsonString();
        }

        public string get_machine_catalog_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (ushort h = 1; _engine.Content.TryGetMachine(h, out MachineDto dto); h++)
            {
                arr.Add(new JsonObject
                {
                    ["handle"] = (int)h, ["category"] = (int)dto.Category,
                    ["role"] = MachineRoleName(dto),
                    ["logic_role"] = (int)dto.LogicRole, ["ports"] = (int)dto.Ports,
                    ["default_rot"] = (int)dto.DefaultRot, ["interval"] = dto.Interval,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>B4-f 表现层配色键:逻辑机用逻辑角色,其余用类别名(与 machine_tint.json 的 role 对齐)。</summary>
        private static string MachineRoleName(MachineDto dto) => dto.Category switch
        {
            MachineCategory.Logic => dto.LogicRole switch
            {
                LogicRole.Switch => "switch",
                LogicRole.Lamp => "lamp",
                LogicRole.And => "and",
                LogicRole.Or => "or",
                LogicRole.Not => "not",
                LogicRole.Mos => "mos",
                LogicRole.Clock => "clock",
                LogicRole.Detector => "detector",
                LogicRole.Counter => "counter",
                _ => "logic",
            },
            MachineCategory.Wire => "wire",
            MachineCategory.Pipe => "pipe",
            MachineCategory.Crafter => "crafter",
            MachineCategory.Farm => "farm",
            MachineCategory.Spawner => "spawner",
            MachineCategory.Movement => "movement",
            _ => "unknown",
        };

        /// <summary>B4-f 线缆颜色表(id → key,表现层按 key 取 machine_tint.json 的基色)。</summary>
        public string get_wire_colors_json()
        {
            var arr = new JsonArray();
            if (_engine == null) return "[]";
            WireColorDto[] colors = _engine.Content.Automation.WireColors;
            for (int i = 0; i < colors.Length; i++)
                arr.Add(new JsonObject
                {
                    ["id"] = (int)colors[i].Id, ["key"] = colors[i].Key,
                    ["name_key"] = colors[i].NameKey,
                });
            return arr.ToJsonString();
        }

        public string get_player_pets_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (int i = 0; i < _cur.Count; i++)
            {
                int id = _cur.Ids[i];
                if (!is_tamed(id)) continue;
                arr.Add(new JsonObject
                {
                    ["id"] = id, ["x"] = _cur.Pos[i * 2], ["y"] = _cur.Pos[i * 2 + 1],
                    ["race"] = get_entity_race(id),
                    ["task"] = _engine.AI.FirstTask(new EntityId((uint)id)),
                    ["order"] = _engine.AI.SquadOrder(new EntityId((uint)id)),
                });
            }
            return arr.ToJsonString();
        }

        public int get_pet_task(int id)
            => _engine?.AI.FirstTask(new EntityId((uint)id)) ?? 0;

        public int find_nearest_tamed(int x, int y, int range)
        {
            int best = 0;
            int bestDist = range + 1;
            for (int i = 0; i < _cur.Count; i++)
            {
                int id = _cur.Ids[i];
                if (!is_tamed(id)) continue;
                int d = Math.Max(Math.Abs(_cur.Pos[i * 2] - x), Math.Abs(_cur.Pos[i * 2 + 1] - y));
                if (d < bestDist) { bestDist = d; best = id; }
            }
            return best;
        }

        public string get_quests_json()
        {
            if (_engine == null) return "{\"active\":[],\"board\":[]}";
            var active = new JsonArray();
            var player = _engine.Player;
            int count = _engine.Quests.InstanceCount(player);
            for (int i = 0; i < count; i++)
            {
                ushort questRef = _engine.Quests.InstanceQuestAt(player, i);
                if (questRef == 0 || !_engine.Quests.TryGetInstance(player, questRef, out QuestInstanceView v))
                    continue;
                active.Add(new JsonObject
                {
                    ["ref"] = (int)v.QuestRef, ["stage"] = (int)v.Stage, ["done"] = v.Completed,
                    ["type"] = (int)v.Type, ["target"] = (int)v.TargetRef,
                    ["current"] = v.Current, ["need"] = v.Target,
                });
            }
            var board = new JsonArray();
            for (int i = 0; i < _engine.Quests.BoardCount; i++)
            {
                QuestBoardView b = _engine.Quests.BoardAt(i);
                board.Add(new JsonObject
                {
                    ["index"] = b.Index, ["ref"] = (int)b.QuestRef, ["type"] = (int)b.Type,
                    ["target"] = (int)b.TargetRef, ["count"] = b.Count,
                    ["reward"] = (int)b.RewardItem, ["exp"] = b.RewardExp, ["taken"] = b.Taken,
                });
            }
            return new JsonObject { ["active"] = active, ["board"] = board }.ToJsonString();
        }

        public string get_recipes_json()
        {
            if (_engine == null) return "[]";
            var arr = new JsonArray();
            for (ushort id = 1; _engine.Content.TryGetRecipe(id, out RecipeDto r); id++)
            {
                var inputs = new JsonArray();
                for (int i = 0; i < r.Inputs.Length; i++)
                    inputs.Add(new JsonObject { ["item"] = (int)r.Inputs[i].ItemId, ["count"] = r.Inputs[i].Count });
                arr.Add(new JsonObject
                {
                    ["id"] = (int)id,
                    ["inputs"] = inputs,
                    ["output_item"] = (int)r.Output.ItemId,
                    ["output_count"] = r.Output.Count,
                    ["station"] = (int)r.StationItemId,
                    ["station_block"] = (int)r.StationBlockId,
                    ["station_ok"] = NearBlockForUi(r.StationBlockId),
                    ["knowledge_req"] = (int)r.KnowledgeReq,
                    ["time_ticks"] = r.TimeTicks,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>配方 UI 用:玩家 2 格内是否有指定工作站方块(0 = 不要求)。</summary>
        private bool NearBlockForUi(ushort block)
        {
            if (block == 0) return true;
            if (_engine == null || !_engine.World.Has<CompPosition>(_engine.Player)) return false;
            ref CompPosition pos = ref _engine.World.Get<CompPosition>(_engine.Player);
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (_engine.WorldCore.GetBlock(new Cell(pos.Cell.X + dx, pos.Cell.Y + dy)) == block)
                        return true;
            return false;
        }

        public string get_needs_json()
        {
            if (_engine == null || !_engine.World.Has<CompNeeds>(_engine.Player)) return "{}";
            ref CompNeeds n = ref _engine.World.Get<CompNeeds>(_engine.Player);
            var obj = new JsonObject
            {
                ["hunger"] = n.Hunger.Raw / 65536.0,
                ["thirst"] = n.Thirst.Raw / 65536.0,
                ["body_temp"] = n.BodyTemp.Raw / 65536.0,
                ["disease"] = n.Disease.Raw / 65536.0,
            };
            return obj.ToJsonString();
        }

        public double get_player_ambient_temp()
            => _engine == null ? 20.0 : _engine.Survival.AmbientTemperature(_engine.Player).Raw / 65536.0;

        public bool is_player_sick()
            => _engine != null && _engine.World.Has<CompNeeds>(_engine.Player)
               && _engine.World.Get<CompNeeds>(_engine.Player).Disease.Raw > 0;

        public int get_weather() => _engine?.WorldCore.Weather.Weather ?? 0;

        /// <summary>
        /// 降雨强度 0..1(表现层水面雨滴/地面积水):晴天/雪天为 0;雨按湿度 0.35–1,
        /// 风暴为 1。雨越小,shader 只让少数水面格出现雨环。
        /// </summary>
        public float get_rain_strength()
        {
            if (_engine == null) return 0f;
            WeatherSample w = _engine.WorldCore.Weather;
            if (w.Weather == WeatherKind.Storm) return 1f;
            if (w.Weather != WeatherKind.Rain) return 0f;
            float humidity = w.Humidity.Raw / 65536f;
            return Math.Clamp(0.35f + 0.65f * humidity, 0.35f, 1f);
        }
        public int get_season() => _engine == null ? 0 : Calendar.SeasonOfTick(_engine.TickCount);

        /// <summary>最近一期报纸(四版 + 节气行情预测)。</summary>
        public string get_newspaper_json() => _engine?.Economy.NewspaperJson ?? "{}";

        /// <summary>按 NPC 身份取一条情报(可能说谎;无配置返回 {})。</summary>
        public string get_npc_info_json(int npc)
        {
            if (_engine == null) return "{}";
            var id = new EntityId((uint)npc);
            if (!_engine.World.Has<CompNpc>(id)) return "{}";
            byte role = _engine.World.Get<CompNpc>(id).Role;
            if (!_engine.Content.TryGetNpcInfo(role, out NpcInfoDto dto)) return "{}";
            var rng = RngStream.Create(_engine.WorldSeed + id.Value).Fork(RngSalts.Economy);
            string text = NpcInfoService.GetLine(dto, ref rng);
            return new JsonObject { ["role"] = (int)role, ["text"] = text }.ToJsonString();
        }

        /// <summary>日历/节气 UI 数据:第几天、年内日、节气序号/名称键、季节、剩余天数。</summary>
        public string get_calendar_json()
        {
            if (_engine == null) return "{}";
            int dayOfYear = Calendar.DayOfYear(_engine.TickCount);
            byte term = Calendar.TermOfDay(dayOfYear);
            var root = new JsonObject
            {
                ["day"] = Calendar.DayOfTick(_engine.TickCount) + 1,
                ["year_day"] = dayOfYear + 1,
                ["term_index"] = (int)term,
                ["season"] = (int)Calendar.SeasonOfDay(dayOfYear),
            };
            if (_engine.Content.TryGetSolarTerm(term, out SolarTermDto dto))
            {
                root["term_id"] = dto.Id;
                root["term_name_key"] = dto.NameKey;
                root["term_days"] = (int)dto.Days;
                root["term_days_left"] = dto.StartDay + dto.Days - dayOfYear;
                root["term_hum"] = dto.HumBase.Raw / 65536.0;
                root["term_temp"] = dto.TempBase.Raw / 65536.0;
            }
            return root.ToJsonString();
        }

        /// <summary>表现层雨雪遮蔽:城镇木质建筑内部视为有屋顶。</summary>
        public bool is_sheltered(int x, int y)
            => _engine != null && _engine.WorldCore.IsSheltered(new Cell(x, y));

        /// <summary>群系句柄(表现层按群系选地面瓦片;WorldCore.BiomeAt 纯噪声)。</summary>
        public int get_biome(int x, int y)
            => _engine == null ? 0 : _engine.WorldCore.BiomeAt(new Cell(x, y));

        /// <summary>地面掉落物(M4):id/item/count/x/y,表现层绘制与拾取提示用。</summary>
        public string get_ground_items_json()
        {
            if (_engine == null) return "[]";
            int n = _engine.World.Count<CompPosition, CompGroundItem>();
            if (n == 0) return "[]";
            var ids = new EntityId[n];
            int count = _engine.World.QueryInto<CompPosition, CompGroundItem>(ids);
            var arr = new JsonArray();
            for (int i = 0; i < count; i++)
            {
                EntityId id = ids[i];
                if (!_engine.World.Exists(id)) continue;
                ref CompPosition pos = ref _engine.World.Get<CompPosition>(id);
                ref CompGroundItem item = ref _engine.World.Get<CompGroundItem>(id);
                arr.Add(new JsonObject
                {
                    ["id"] = (int)id.Value,
                    ["item"] = (int)item.ItemId,
                    ["count"] = item.Count,
                    ["x"] = pos.Cell.X,
                    ["y"] = pos.Cell.Y,
                });
            }
            return arr.ToJsonString();
        }

        /// <summary>群系目录(句柄 → 地面样式/名称/气候,表现层选地面瓦片用)。</summary>
        public string get_biome_catalog_json()
        {
            var arr = new JsonArray();
            if (_engine != null)
            {
                for (int h = 1; h <= _engine.Content.BiomeCount; h++)
                {
                    if (!_engine.Content.TryGetBiome((ushort)h, out SimCore.Content.BiomeDto biome)) continue;
                    arr.Add(new JsonObject
                    {
                        ["handle"] = h,
                        ["name_key"] = biome.NameKey,
                        ["category"] = (int)biome.Category,
                        ["ground"] = biome.Ground,
                        ["temp"] = (int)biome.TempBand,
                        ["humidity"] = (int)biome.HumBand,
                    });
                }
            }
            return arr.ToJsonString();
        }

        /// <summary>区块 32×32 群系字段(R8 字节,表现层地面选块纹理)。</summary>
        public byte[] get_biome_field(int chunkX, int chunkY)
        {
            var field = new byte[32 * 32];
            if (_engine == null) return field;
            int ox = chunkX * 32, oy = chunkY * 32;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                    field[y * 32 + x] = (byte)_engine.WorldCore.BiomeAt(new Cell(ox + x, oy + y));
            }
            return field;
        }

        /// <summary>
        /// 区块批处理地形数据(一次跨语言调用完成 1024 格查询;表现层建块/脏块重算用)。
        /// 返回 mask/edit/water/sand/blocks(各 1024)+ decor_idx/decor_block(稀疏对)
        /// + mixed/first_type。mask:1=草 2=石;edit:0=无 1=放置 2=石砖 3=挖空(草) 4=挖空(石) 5=耕地。
        /// </summary>
        public Godot.Collections.Dictionary get_chunk_cells(int chunkX, int chunkY)
        {
            const int n = ChunkPos.Size;
            var mask = new byte[n * n];
            var edit = new byte[n * n];
            var water = new byte[n * n];
            var sand = new byte[n * n];
            var blocks = new int[n * n];
            var decorIdx = new List<int>();
            var decorBlock = new List<int>();
            int firstType = 0;
            bool mixed = false;
            if (_engine != null)
            {
                var wc = _engine.WorldCore;
                int ox = chunkX * n, oy = chunkY * n;
                // 整块自然基底一次算完(内部缓存水域网格做沙滩判定)。
                var bases = new ushort[n * n];
                wc.FillNaturalBase(new ChunkPos(chunkX, chunkY), bases);
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        var cell = new Cell(ox + x, oy + y);
                        ushort baseBlock = bases[i];
                        ushort block = wc.GetBlockWithBase(cell, baseBlock);
                        byte cellType = baseBlock == BlockIds.Stone ? (byte)2 : (byte)1;
                        if (firstType == 0) firstType = cellType;
                        else if (cellType != firstType) mixed = true;
                        mask[i] = cellType;
                        blocks[i] = block;
                        water[i] = block == BlockIds.Water ? (byte)1 : (byte)0;
                        sand[i] = block == BlockIds.Sand ? (byte)1 : (byte)0;
                        edit[i] = EditCodeFor(cell, baseBlock);
                        if (_engine.Content.GatherableOfTerrain(block) != 0)
                        {
                            decorIdx.Add(i);
                            decorBlock.Add(block);
                        }
                    }
                }
            }
            return new Godot.Collections.Dictionary
            {
                ["mask"] = mask,
                ["edit"] = edit,
                ["water"] = water,
                ["sand"] = sand,
                ["blocks"] = blocks,
                ["decor_idx"] = decorIdx.ToArray(),
                ["decor_block"] = decorBlock.ToArray(),
                ["first_type"] = firstType == 0 ? 1 : firstType,
                ["mixed"] = mixed,
            };
        }

        /// <summary>单格批处理数据(只更新一个格时用,避免整块重算)。</summary>
        public Godot.Collections.Dictionary get_cell_data(int x, int y)
        {
            byte mask = 1, edit = 0, water = 0, sand = 0;
            int block = 0;
            if (_engine != null)
            {
                var cell = new Cell(x, y);
                var wc = _engine.WorldCore;
                ushort b = wc.GetBlock(cell, out ushort baseBlock);
                if (baseBlock == 0) baseBlock = wc.NaturalBase(cell);
                mask = baseBlock == BlockIds.Stone ? (byte)2 : (byte)1;
                edit = EditCodeFor(cell, baseBlock);
                block = b;
                water = b == BlockIds.Water ? (byte)1 : (byte)0;
                sand = b == BlockIds.Sand ? (byte)1 : (byte)0;
            }
            return new Godot.Collections.Dictionary
            {
                ["mask"] = mask,
                ["edit"] = edit,
                ["water"] = water,
                ["sand"] = sand,
                ["block"] = block,
            };
        }

        /// <summary>表现层 SDF 覆盖码:0 空/1 木地板/2 石砖/3 挖空草/4 挖空石/5 耕地/6 火把/7 床/8 栅栏。</summary>
        private byte EditCodeFor(Cell cell, ushort baseBlock)
        {
            if (_engine == null) return 0;
            if (_engine.WorldCore.TryGetOverride(cell, out ushort over))
            {
                if (over == BlockIds.Air) return baseBlock == BlockIds.Stone ? (byte)4 : (byte)3;
                if (over == BlockIds.Stone || over == BlockIds.PlacedStone) return 2;
                if (over == BlockIds.Farmland) return 5;
                if (over == BlockIds.Torch) return 6;
                if (over == BlockIds.Bed) return 7;
                if (over == BlockIds.Fence) return 8;
                if (over == BlockIds.Workbench) return 9;
                if (over == BlockIds.QuestBoard) return 10;
                return 1;
            }
            // M5:城镇建筑/Boss 巢穴写在自然基底(无覆盖)→ 复用同一套覆盖码绘制。
            return EditCodeForBlock(_engine.WorldCore.OverlayBlock(cell));
        }

        private static byte EditCodeForBlock(ushort block) => block switch
        {
            BlockIds.WoodFloor => 1,
            BlockIds.Stone or BlockIds.PlacedStone => 2,
            BlockIds.Farmland => 5,
            BlockIds.Torch => 6,
            BlockIds.Bed => 7,
            BlockIds.Fence => 8,
            BlockIds.Workbench => 9,
            BlockIds.QuestBoard => 10,
            BlockIds.Air => 0,
            _ => 1,
        };
        public int get_day() => _engine == null ? 0 : Calendar.DayOfTick(_engine.TickCount);
        public int get_phase() => _engine == null ? 0 : (int)Calendar.PhaseOfTick(_engine.TickCount);
        public long get_tick_count() => (long)(_engine?.TickCount ?? 0);

    }
}
