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
        // ==================== 内容 ID ====================

        public int item_id(string id) => _engine?.Content.ItemIdOf(id) ?? 0;
        public int block_id(string id) => _engine?.Content.BlockIdOf(id) ?? 0;
        public int recipe_id(string id) => _engine?.Content.RecipeIdOf(id) ?? 0;
        public int knowledge_id(string id) => _engine?.Content.KnowledgeIdOf(id) ?? 0;
        public int skill_id(string id) => _engine?.Content.SkillIdOf(id) ?? 0;
        public int status_id(string id) => _engine?.Content.StatusIdOf(id) ?? 0;
        public int race_id(string id) => _engine?.Content.RaceIdOf(id) ?? 0;
        public int class_id(string id) => _engine?.Content.ClassIdOf(id) ?? 0;
        public int get_entity_class_id(int entity) => _engine?.Entities.ClassOf(new EntityId((uint)entity)) ?? 0;
        public int get_entity_sprite(int entity) => _engine?.Entities.SpriteOf(new EntityId((uint)entity)) ?? 0;

        /// <summary>
        /// 主菜单新建存档可选种族/职业:只输出 data/*.json 中 player_selectable=true 的条目。
        /// 结构 {races:[{handle,id,name_key,str,agi,int,vit,egg_laying}], classes:[{handle,id,name_key,skills[]}]}
        /// </summary>
        public string get_player_choices_json()
        {
            var races = new JsonArray();
            var classes = new JsonArray();
            if (_engine != null)
            {
                for (ushort h = 1; _engine.Content.TryGetRace(h, out RaceDto race); h++)
                {
                    if (!race.PlayerSelectable) continue;
                    races.Add(new JsonObject
                    {
                        ["handle"] = h,
                        ["id"] = race.StringId,
                        ["name_key"] = race.NameKey,
                        ["description"] = race.Description,
                        ["power_tier"] = PowerTierName(race.Tier),
                        ["str"] = race.Str,
                        ["agi"] = race.Agi,
                        ["int"] = race.Int,
                        ["vit"] = race.Vit,
                        ["egg_laying"] = race.EggLaying,
                        ["passives"] = PassiveIdArray(race.Passives),
                        ["initial_skills"] = SkillIdArray(race.InitialSkills),
                        ["survival_immunity"] = DifficultyGate.HasSurvivalImmunity(_engine.Content, in race),
                    });
                }
                for (ushort h = 1; _engine.Content.TryGetClass(h, out ClassDto cls); h++)
                {
                    if (!cls.PlayerSelectable) continue;
                    var skills = new JsonArray();
                    for (int i = 0; i < cls.SkillSlots.Length; i++)
                        if (cls.SkillSlots[i] != 0) skills.Add((int)cls.SkillSlots[i]);
                    classes.Add(new JsonObject
                    {
                        ["handle"] = h,
                        ["id"] = cls.StringId,
                        ["name_key"] = cls.NameKey,
                        ["description"] = cls.Description,
                        ["power_tier"] = PowerTierName(cls.Tier),
                        ["skills"] = skills,
                        ["passives"] = PassiveIdArray(cls.Passives),
                    });
                }
            }
            var root = new JsonObject { ["races"] = races, ["classes"] = classes };
            return root.ToJsonString();
        }

        /// <summary>技能句柄数组 → ID 字符串数组(开档预览用)。</summary>
        private JsonArray SkillIdArray(ushort[] refs)
        {
            var arr = new JsonArray();
            for (int i = 0; i < refs.Length; i++)
                if (refs[i] != 0 && _engine != null && _engine.Content.TryGetSkill(refs[i], out SkillDto dto))
                    arr.Add(dto.StringId);
            return arr;
        }

        /// <summary>被动句柄数组 → ID 字符串数组(开档预览用)。</summary>
        private JsonArray PassiveIdArray(uint[] refs)
        {
            var arr = new JsonArray();
            for (int i = 0; i < refs.Length; i++)
                if (refs[i] != 0 && _engine != null && _engine.Content.TryGetPassive(refs[i], out PassiveDto dto))
                    arr.Add(dto.StringId);
            return arr;
        }

        /// <summary>
        /// 被动目录(开档预览 + 随机 10 选 2)。
        /// 结构 [{handle,id,description,direction,curse}]；curse = 纯负面(mutation:curse 来源)。
        /// </summary>
        public string get_passive_catalog_json()
        {
            var arr = new JsonArray();
            if (_engine != null)
            {
                int skillCount = _engine.Content.SkillCount;
                for (ushort h = 1; h <= skillCount; h++)
                {
                    if (!_engine.Content.TryGetPassive(h, out PassiveDto p)) continue;
                    arr.Add(new JsonObject
                    {
                        ["handle"] = (int)h,
                        ["id"] = p.StringId,
                        ["description"] = p.Description,
                        ["direction"] = DirectionName(p.Direction),
                        ["curse"] = p.SourceKind == PassiveSourceKind.Mutation,
                    });
                }
            }
            return arr.ToJsonString();
        }

        private static string DirectionName(byte d) => d switch
        {
            1 => "gather",
            2 => "farm",
            3 => "herd",
            4 => "combat",
            5 => "economy",
            6 => "tech",
            _ => "",
        };

        /// <summary>
        /// 玩家面板数据:种族/职业 + 等级经验 + 属性(raw Fp32)+ 被动(按来源分组)+ 主动技能。
        /// </summary>
        public string get_player_sheet_json()
        {
            if (_engine == null || !_engine.Player.IsValid) return "{}";
            EntityId p = _engine.Player;
            ushort raceRef = _engine.Entities.RaceOf(p);
            ushort classRef = _engine.Entities.ClassOf(p);
            // 过期/被删内容的句柄不能把 default DTO 带进 BuildPassiveRows(Passives 为 null 会 NRE)。
            if (!_engine.Content.TryGetRace(raceRef, out RaceDto race)) return "{}";
            if (!_engine.Content.TryGetClass(classRef, out ClassDto cls)) return "{}";

            var stats = new JsonObject();
            AddStat(stats, "strength", p, StatKey.Str);
            AddStat(stats, "agility", p, StatKey.Agi);
            AddStat(stats, "intellect", p, StatKey.Int);
            AddStat(stats, "constitution", p, StatKey.Vit);
            AddStat(stats, "hp_max", p, StatKey.MaxHp);
            AddStat(stats, "mp_max", p, StatKey.MaxMp);
            AddStat(stats, "attack", p, StatKey.Attack);
            AddStat(stats, "armor", p, StatKey.Armor);
            AddStat(stats, "resist", p, StatKey.Resist);
            AddStat(stats, "movement_speed", p, StatKey.MoveSpeed);
            AddStat(stats, "attack_speed", p, StatKey.AttackSpeed);
            AddStat(stats, "crit", p, StatKey.CritChance);
            AddStat(stats, "crit_mult", p, StatKey.CritMult);
            AddStat(stats, "lifesteal", p, StatKey.Lifesteal);
            AddStat(stats, "reflect", p, StatKey.Reflect);
            AddStat(stats, "damage_out", p, StatKey.DamageOut);
            AddStat(stats, "luck", p, StatKey.Luck);
            AddStat(stats, "hp_regen", p, StatKey.HpRegen);
            AddStat(stats, "mp_regen", p, StatKey.MpRegen);

            JsonArray passiveRows = BuildPassiveRows(p, race, cls);
            JsonArray skillRows = BuildSkillRows(p);

            var root = new JsonObject
            {
                ["race"] = raceRef,
                ["race_id"] = race.StringId ?? "",
                ["class"] = classRef,
                ["class_id"] = cls.StringId ?? "",
                ["level"] = _engine.Entities.LevelOf(p),
                ["exp"] = _engine.Entities.ExpOf(p),
                ["stats"] = stats,
                ["passives"] = passiveRows,
                ["skills"] = skillRows,
                ["talent_points"] = _engine.TalentPoints,
                ["talent_spent"] = _engine.TalentSpent,
                ["skill_max_level"] = _engine.SkillMaxLevel,
                ["pending_draft"] = _engine.PendingTalentDraft,
                ["respec_cost"] = _engine.RespecCost,
                ["active_slots"] = new JsonArray(_engine.ActiveSkillAt(0), _engine.ActiveSkillAt(1)),
            };
            return root.ToJsonString();
        }

        /// <summary>玩家被动行(统一技能表;origin 靠比对 race/class 列表判断)。</summary>
        private JsonArray BuildPassiveRows(EntityId p, in RaceDto race, in ClassDto cls)
        {
            var rows = new JsonArray();
            ReadOnlySpan<uint> owned = _engine!.Entities.GetPassives(p);
            for (int i = 0; i < owned.Length; i++)
            {
                if (!_engine.Content.TryGetPassive(owned[i], out PassiveDto dto)) continue;
                if (owned[i] > ushort.MaxValue
                    || !_engine.Content.TryGetSkill((ushort)owned[i], out SkillDto skill)) continue;
                string origin = Contains(race.Passives, owned[i]) ? "race"
                    : Contains(cls.Passives, owned[i]) ? "class" : "talent";
                rows.Add(new JsonObject
                {
                    ["handle"] = (int)owned[i],
                    ["id"] = dto.StringId,
                    ["description"] = dto.Description,
                    ["origin"] = origin,
                    ["level"] = (int)_engine.SkillLevelOf(p, (ushort)owned[i]),
                    ["max_level"] = Math.Min(skill.BaseMaxLevel, _engine.SkillMaxLevel),
                    ["tier"] = (int)skill.Tier,
                    ["kind"] = (int)skill.Kind,
                });
            }
            return rows;
        }

        /// <summary>玩家主动技能书行(含等级/来源/是否已入槽)。</summary>
        private JsonArray BuildSkillRows(EntityId p)
        {
            var rows = new JsonArray();
            if (!_engine!.World.Has<CompSkills>(p)) return rows;
            ref CompSkills skills = ref _engine.World.Get<CompSkills>(p);
            for (int i = 0; i < skills.Count; i++)
            {
                if (!_engine.Content.TryGetSkill(skills.Slots[i].SkillRef, out SkillDto sk)) continue;
                bool equipped = _engine.ActiveSkillAt(0) == skills.Slots[i].SkillRef
                    || _engine.ActiveSkillAt(1) == skills.Slots[i].SkillRef;
                rows.Add(new JsonObject
                {
                    ["handle"] = (int)skills.Slots[i].SkillRef,
                    ["id"] = sk.StringId,
                    ["description"] = sk.Description,
                    ["cooldown_ticks"] = sk.CooldownTicks,
                    ["mana_cost_raw"] = sk.ManaCost.Raw,
                    ["level"] = Math.Max(1, skills.Slots[i].Level),
                    ["max_level"] = Math.Min(sk.BaseMaxLevel, _engine.SkillMaxLevel),
                    ["src"] = (int)skills.Slots[i].Source,
                    ["equipped"] = equipped,
                    ["tier"] = (int)sk.Tier,
                });
            }
            return rows;
        }

        // ==================== 统一技能/天赋(S 批) ====================

        /// <summary>升级技能 1 级(扣天赋点)。</summary>
        public bool upgrade_skill(int skillRef) => _engine != null && _engine.UpgradeSkill((ushort)skillRef);

        /// <summary>选择三选一候选(0..2)。</summary>
        public bool choose_talent_draft(int index) => _engine != null && _engine.ChooseTalentDraft(index);

        /// <summary>跳过一次三选一换 1 天赋点。</summary>
        public bool skip_talent_draft() => _engine != null && _engine.SkipTalentDraft();

        /// <summary>金币洗点(噩梦返回 false)。</summary>
        public bool respec_skills() => _engine != null && _engine.RespecSkills();

        /// <summary>配置主动快捷槽(slot 0/1;0 = 清空)。</summary>
        public bool set_active_skill(int slot, int skillRef)
            => _engine != null && _engine.SetActiveSkill(slot, (ushort)skillRef);

        /// <summary>待选三选一面板数据(3 个候选 + 等级)。</summary>
        public string get_talent_draft_json()
        {
            if (_engine == null || !_engine.World.Has<CompPassives>(_engine.Player))
                return "{\"pending\":0,\"choices\":[]}";
            ref CompPassives passives = ref _engine.World.Get<CompPassives>(_engine.Player);
            _ = passives;
            int pending = _engine.PendingTalentDraft;
            var choices = new JsonArray();
            // 待选候选由 EntityCore 状态持有;桥通过 SimEngine 只读访问。
            var draft = _engine.TalentDraftChoices;
            for (int i = 0; i < draft.Count; i++)
            {
                uint refId = draft[i];
                if (refId == 0 || refId > ushort.MaxValue) continue;
                if (!_engine.Content.TryGetSkill((ushort)refId, out SkillDto dto)) continue;
                choices.Add(new JsonObject
                {
                    ["handle"] = (int)refId,
                    ["id"] = dto.StringId,
                    ["description"] = dto.Description,
                    ["level"] = 1,
                    ["tier"] = (int)dto.Tier,
                });
            }
            return new JsonObject { ["pending"] = pending, ["choices"] = choices }.ToJsonString();
        }

        private void AddStat(JsonObject obj, string key, EntityId id, StatKey stat)
            => obj[key] = _engine!.Entities.GetStat(id, stat).Raw;

        private static bool Contains(uint[] refs, uint value)
        {
            for (int i = 0; i < refs.Length; i++) if (refs[i] == value) return true;
            return false;
        }

        // ==================== 系统动作(表现层调试/开档) ====================

        public bool grant_item(int entity, int item, int count)
            => _engine?.GrantItem(new EntityId((uint)entity), (ushort)item, count) ?? false;

        /// <summary>睡觉到次日黎明;噩梦难度返回 false。</summary>
        public bool sleep_until_dawn() => _engine?.TrySleepUntilDawn() ?? false;

        /// <summary>开档/脚本:立即冲刷待处理物品转移。</summary>
        public void flush_items() => _engine?.FlushItemTransfers();

        /// <summary>开档/脚本:先冲刷待处理物品转移,再立即装备指定物品(绕过下一次 tick 的命令顺序)。</summary>
        public bool equip_now(int item)
        {
            if (_engine == null) return false;
            ushort itemRef = (ushort)item;
            if (!_engine.Content.TryGetItem(itemRef, out ItemDto dto)) return false;
            _engine.FlushItemTransfers();
            var payload = new EquipPayload(itemRef, dto.EquipSlot);
            uint h = _engine.Arena.Alloc(payload);
            _engine.Bus.Publish(SimEvent.Directed(EventIds.EquipRequest, _engine.Player, _engine.Player,
                Fp32.Zero, h));
            return true;
        }

        /// <summary>交换/移动玩家背包槽位(表现层 Shift+点击整理快捷栏)。</summary>
        public bool swap_inventory_slots(int slotA, int slotB)
            => _engine != null && _engine.Items.SwapSlots(_engine.Player, slotA, slotB);

        public string take_inventory_slot(int slot, int qty)
            => _engine?.Items.TakeSlotJson(_engine.Player, slot, qty) ?? "{}";

        public string place_inventory_slot(int slot, string stackJson, int qty)
            => _engine?.Items.PlaceSlotJson(_engine.Player, slot, stackJson, qty) ?? stackJson;

        public bool quick_move_inventory_slot(int slot)
            => _engine != null && _engine.Items.QuickMoveSlot(_engine.Player, slot);

        public string return_inventory_stack(string stackJson)
            => _engine?.Items.ReturnStackJson(_engine.Player, stackJson) ?? "{}";

        public bool drop_inventory_stack(string stackJson)
            => _engine != null && _engine.Items.DropStackJson(_engine.Player, stackJson);

        public int spawn_monster(int x, int y)
            => (int)(_engine?.SpawnMonster(new Cell(x, y)).Value ?? 0);

        /// <summary>B2a 自检:生成一个有角色 NPC(1 农民 / 2 商人 / 3 守卫),返回实体 id。</summary>
        public int debug_spawn_npc(int x, int y, int role)
            => (int)(_engine?.SpawnNpc(new Cell(x, y), (byte)role, 0).Value ?? 0);

        /// <summary>自检/演示:快进模拟(自动浇水/治疗),返回新的 tick。</summary>
        public bool debug_teleport(int x, int y)
            => _engine != null && _engine.DebugTeleportPlayer(new Cell(x, y));

        public long debug_farm_advance(int ticks)
        {
            _engine?.DebugFarmAdvance(Math.Max(0, ticks));
            return get_tick_count();
        }

        /// <summary>调试/内容授予变异(0x106 Grant;M4 药物/环境链尚未铺量时用于验证)。</summary>
        public void debug_grant_mutation(int mutationRef)
        {
            if (_engine == null) return;
            var payload = new MutationChangePayload((ushort)mutationRef, MutationModes.Grant, 0, 3);
            uint h = _engine.Arena.Alloc(payload);
            _engine.Bus.Publish(SimEvent.Directed(EventIds.MutationChangeRequest, _engine.Player, _engine.Player,
                Fp32.Zero, h));
        }

        public void debug_damage(int entity, int amount)
        {
            if (_engine == null) return;
            var dmg = new DamagePayload(DamageType.True, 0);
            uint h = _engine.Arena.Alloc(dmg);
            _engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, new EntityId((uint)entity), default,
                Fp32.FromInt(amount), h));
        }

        public void debug_set_hp(int entity, int raw)
        {
            if (_engine == null) return;
            var id = new EntityId((uint)entity);
            if (_engine.World.Exists(id) && _engine.World.Has<CompStats>(id))
                _engine.World.Get<CompStats>(id).Hp = Fp32.FromRaw(raw);
        }

        // ==================== SDF(C7 工作线程) ====================

        public long request_sdf(int chunkX, int chunkY, byte[] mask, byte[] edit)
            => _sdf?.Submit(new ChunkPos(chunkX, chunkY), mask, edit) ?? 0;

        public bool is_latest_sdf(int chunkX, int chunkY, long requestId)
            => _sdf?.IsLatest(new ChunkPos(chunkX, chunkY), requestId) ?? false;

        /// <summary>排空 SDF 结果(最多 max 条,已过滤旧请求)。</summary>
        public Godot.Collections.Array drain_sdf(int max)
        {
            var arr = new Godot.Collections.Array();
            if (_sdf == null) return arr;
            _sdf.Drain(max, result =>
            {
                if (!_sdf.IsLatest(result.Chunk, result.RequestId)) return;
                var d = new Godot.Collections.Dictionary
                {
                    ["chunk_x"] = result.Chunk.X,
                    ["chunk_y"] = result.Chunk.Y,
                    ["request_id"] = result.RequestId,
                    ["rgba"] = result.Rgba,
                    ["edit"] = result.EditMask,
                    ["error"] = result.Error ?? string.Empty,
                };
                arr.Add(d);
            });
            return arr;
        }

        public int sdf_pending() => _sdf?.Pending ?? 0;

    }
}
