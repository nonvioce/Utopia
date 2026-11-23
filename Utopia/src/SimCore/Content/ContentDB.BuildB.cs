using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Content
{
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        /// <summary>任务目标引用解析:按目标类型查对应表(只查不迭代)。</summary>
        private ushort ResolveQuestTarget(QuestObjectiveType type, string target, string questId, List<string> errors)
        {
            if (target.Length == 0) return 0; // 无目标(如 build 任意/reach 任意)——合法
            ushort h = 0;
            switch (type)
            {
                case QuestObjectiveType.Kill:
                    _raceIdByName.TryGetValue(target, out h);
                    break;
                case QuestObjectiveType.Collect:
                    _itemIdByName.TryGetValue(target, out h);
                    break;
                case QuestObjectiveType.Build:
                    _blockIdByName.TryGetValue(target, out h);
                    break;
                case QuestObjectiveType.Reach:
                    _biomeIdByName.TryGetValue(target, out h);
                    break;
                case QuestObjectiveType.Gather:
                    _gatherableIdByName.TryGetValue(target, out h);
                    break;
                case QuestObjectiveType.Talk:
                    break; // talk 目标为空 = 任意 NPC;非空无对应表
            }
            if (h == 0) errors.Add($"任务 {questId} 目标引用不存在:{target}(类型 {type})");
            return h;
        }

        /// <summary>目标引用解析(无错误输出):race/item/gatherable/knowledge/biome/block。</summary>
        private ushort ResolveQuestTargetRef(string target)
        {
            ushort h;
            if (_raceIdByName.TryGetValue(target, out h)) return h;
            if (_itemIdByName.TryGetValue(target, out h)) return h;
            if (_gatherableIdByName.TryGetValue(target, out h)) return h;
            if (_knowledgeIdByName.TryGetValue(target, out h)) return h;
            if (_biomeIdByName.TryGetValue(target, out h)) return h; // M5:成就 reach 用群系句柄
            if (_blockIdByName.TryGetValue(target, out h)) return h; // M5:任务/成就 build 用方块 ID
            return 0;
        }

        /// <summary>变异构建:cure_item 与 passives 引用解析。</summary>
        private void BuildMutations(Dictionary<string, RawMutation> raw, ContentDB db, List<string> errors)
        {
            List<MutationDto> list = new List<MutationDto>();
            foreach (KeyValuePair<string, RawMutation> kv in OrderById(raw))
            {
                RawMutation r = kv.Value;
                ushort cure = r.CureItem.Length > 0
                    ? (_itemIdByName.TryGetValue(r.CureItem, out ushort ch) ? ch : (ushort)0)
                    : (ushort)0;
                if (r.CureItem.Length > 0 && cure == 0) errors.Add($"变异 {kv.Key} 引用未知治疗道具 {r.CureItem}");
                string name = r.Name.Length > 0 ? r.Name : kv.Key;
                uint[] passives = ResolvePassiveRefs(r.Passives, _passiveIdByName, errors, kv.Key);
                list.Add(new MutationDto(_mutationIdByName[kv.Key], kv.Key, name, r.Category, r.Weight,
                    r.HeredityProb, r.StatEffects, passives, cure, r.Direction, r.HpBelowPercent,
                    r.ReachBonus));
            }
            _mutations = ToHandleArray(list, x => x.Id);
        }

        /// <summary>
        /// 融合规则构建(05 knowledge/fusions.json):规范化 DirA ≤ DirB,方向对去重;
        /// 建立按方向分组的索引(每方向参与规则按(另一方向, ID)升序)——KnowledgeGate.CheckFusion 只查不迭代。
        /// </summary>
        private void BuildFusions(List<string> fusionFiles, ContentDB db, List<string> errors)
        {
            var rules = new List<(string Id, byte DirA, byte DirB, int MinA, int MinB, string Knowledge)>();
            foreach (string file in fusionFiles)
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement r in doc.RootElement.EnumerateArray())
                        {
                            string id = OptString(r, "id");
                            byte dirA = ParseDirField(r, "dir_a", errors, file);
                            byte dirB = ParseDirField(r, "dir_b", errors, file);
                            rules.Add((id, dirA, dirB, OptInt(r, "min_a", 0), OptInt(r, "min_b", 0), OptString(r, "unlock_knowledge")));
                        }
                    }
                    else
                    {
                        errors.Add($"{file}:fusions.json 根节点须为数组");
                    }
                }
                catch (JsonException ex)
                {
                    errors.Add($"JSON 语法错误:{file}:{ex.Message}");
                }
            }

            // ID 字典序分配句柄(确定性),构建索引
            rules.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            var seen = new System.Collections.Generic.HashSet<(byte, byte)>();
            var built = new List<FusionRuleDto>();
            ushort handle = 1;
            foreach ((string Id, byte DirA, byte DirB, int MinA, int MinB, string Knowledge) r in rules)
            {
                if (!r.Id.StartsWith("fusion:", StringComparison.Ordinal))
                    errors.Add($"融合规则 ID 前缀非法:{r.Id}(应为 fusion:*)");
                byte a = r.DirA, b = r.DirB;
                int minA = r.MinA, minB = r.MinB;
                if (a > b)
                {
                    // 规范化:方向对无序,阈值必须跟着方向一起交换
                    (a, b) = (b, a);
                    (minA, minB) = (minB, minA);
                }
                if (!seen.Add((a, b)))
                {
                    errors.Add($"融合规则方向对重复:({a},{b})");
                    continue;
                }
                ushort knowledge = _knowledgeIdByName.TryGetValue(r.Knowledge, out ushort kh) ? kh : (ushort)0;
                if (knowledge == 0) errors.Add($"融合规则 {r.Id} 引用未知知识 {r.Knowledge}");
                if (r.MinA < 0 || r.MinB < 0) errors.Add($"融合规则 {r.Id} 阈值为负");
                built.Add(new FusionRuleDto(handle++, a, b, minA, minB, knowledge));
            }
            _fusions = built.ToArray();

            // 索引:每方向收集参与规则,按(另一方向, ID)升序
            for (int d = 0; d < (int)Direction.Count; d++)
            {
                var dirRules = new List<(int Row, byte Other, ushort Id)>();
                for (int i = 0; i < _fusions.Length; i++)
                {
                    FusionRuleDto f = _fusions[i];
                    byte other = 0xFF;
                    if (f.DirA == d) other = f.DirB;
                    else if (f.DirB == d) other = f.DirA;
                    else continue;
                    dirRules.Add((i, other, f.Id));
                }
                dirRules.Sort((x, y) =>
                {
                    int c = x.Other.CompareTo(y.Other);
                    return c != 0 ? c : x.Id.CompareTo(y.Id);
                });
                foreach ((int Row, byte Other, ushort Id) item in dirRules)
                    _fusionIndex[d].Add(item.Row);
            }
        }

        private static byte ParseDirField(JsonElement e, string prop, List<string> errors, string file)
        {
            string dir = OptString(e, prop);
            byte d = dir switch
            {
                "gather" => (byte)Direction.Gather,
                "farm" => (byte)Direction.Farm,
                "herd" => (byte)Direction.Herd,
                "combat" => (byte)Direction.Combat,
                "economy" => (byte)Direction.Economy,
                "tech" => (byte)Direction.Tech,
                _ => (byte)0xFF,
            };
            if (d == 0xFF) errors.Add($"{file}:融合规则方向非法:{dir}");
            return d;
        }

        /// <summary>经济表构建:item_id → PriceParams。</summary>
        private void BuildEconomy(Dictionary<string, RawEconomyRow> raw, ContentDB db, List<string> errors)
        {
            foreach (KeyValuePair<string, RawEconomyRow> kv in OrderById(raw))
            {
                if (!_itemIdByName.TryGetValue(kv.Value.ItemId, out ushort itemId))
                {
                    errors.Add($"经济表 {kv.Key} 引用未知物品 {kv.Value.ItemId}");
                    continue;
                }
                _economyByItem[itemId] = new EconomyParams(kv.Value.Base, kv.Value.K, kv.Value.Min, kv.Value.Max);
            }
        }

        /// <summary>道德行为表构建:act_type → delta(重复 act_type = 错误)。</summary>
        private void BuildMoralityActs(Dictionary<string, RawMoralityAct> raw, List<string> errors)
        {
            foreach (KeyValuePair<string, RawMoralityAct> kv in OrderById(raw))
            {
                if (_moralityActs.ContainsKey(kv.Value.ActType))
                    errors.Add($"道德行为表 act_type 重复:{kv.Value.ActType}");
                else
                    _moralityActs[kv.Value.ActType] = kv.Value.Delta;
            }
        }

        /// <summary>派系构建(M4):句柄 + 行为声望增量;act_type 必须存在于 morality 表。</summary>
        private void BuildFactions(Dictionary<string, RawFaction> raw, Dictionary<string, ushort> factionByName,
            List<string> errors)
        {
            var list = new List<FactionDto>();
            foreach (KeyValuePair<string, RawFaction> kv in OrderById(raw))
            {
                RawFaction r = kv.Value;
                var deltas = new List<FactionActDelta>();
                for (int i = 0; i < r.ActDeltas.Length; i++)
                {
                    (ushort actType, int delta) = r.ActDeltas[i];
                    if (!_moralityActs.ContainsKey(actType))
                    {
                        errors.Add($"派系 {kv.Key} 引用未知行为类型 {actType}(见 data/morality)");
                        continue;
                    }
                    deltas.Add(new FactionActDelta(actType, delta));
                }
                list.Add(new FactionDto(factionByName[kv.Key], r.NameKey, r.DefaultReputation,
                    r.HostileThreshold, deltas.ToArray()));
            }
            _factions = ToHandleArray(list, x => x.Id);
        }

        /// <summary>城镇构建(M4 多城镇):库存/交易清单/派系引用解析;缺省 = 空表(旧单城镇行为)。</summary>
        private void BuildTowns(Dictionary<string, RawTown> raw, Dictionary<string, ushort> townByName,
            List<string> errors)
        {
            var list = new List<TownDto>();
            foreach (KeyValuePair<string, RawTown> kv in OrderById(raw))
            {
                RawTown r = kv.Value;
                ushort id = townByName[kv.Key];
                var stock = new List<TownStockEntry>();
                for (int i = 0; i < r.Stock.Length; i++)
                {
                    (string itemId, int count) = r.Stock[i];
                    if (!_itemIdByName.TryGetValue(itemId, out ushort item) || item == 0)
                    {
                        errors.Add($"城镇 {kv.Key} stock 引用未知物品 {itemId}");
                        continue;
                    }
                    if (count > 0) stock.Add(new TownStockEntry(item, count));
                }
                ushort faction = 0;
                if (r.Faction.Length > 0 && !_factionIdByName.TryGetValue(r.Faction, out faction))
                    errors.Add($"城镇 {kv.Key} 引用未知派系 {r.Faction}");
                var buildings = new List<TownBuildingDto>();
                for (int i = 0; i < r.Buildings.Length; i++)
                {
                    (int blockId, int bx, int by, int bw, int bh) = r.Buildings[i];
                    if (!TryGetBlock((ushort)blockId, out _))
                    {
                        errors.Add($"城镇 {kv.Key} buildings 引用未登记方块 {blockId}");
                        continue;
                    }
                    buildings.Add(new TownBuildingDto((ushort)blockId, bx, by, bw, bh));
                }
                var npcs = new List<TownNpcDto>();
                for (int i = 0; i < r.Npcs.Length; i++)
                {
                    (int role, int nx, int ny, int nameIndex) = r.Npcs[i];
                    npcs.Add(new TownNpcDto((byte)role, nx, ny, (byte)nameIndex));
                }
                list.Add(new TownDto(id, r.NameKey, r.X, r.Y, faction, stock.ToArray(),
                    ResolveItems(r.Produce, kv.Key, "produce", errors),
                    ResolveItems(r.Seeds, kv.Key, "seeds", errors),
                    ResolveItems(r.Supplies, kv.Key, "supplies", errors),
                    buildings.ToArray(), npcs.ToArray()));
            }
            _towns = ToHandleArray(list, x => x.Id);
        }


        /// <summary>成就构建(M5):目标引用复用任务解析(含群系),奖励解析为 QuestRewardSpec。</summary>
        private void BuildAchievements(Dictionary<string, RawAchievement> raw,
            Dictionary<string, ushort> achievementByName, List<string> errors)
        {
            var list = new List<AchievementDto>();
            foreach (KeyValuePair<string, RawAchievement> kv in OrderById(raw))
            {
                RawAchievement r = kv.Value;
                ushort id = achievementByName[kv.Key];
                var objectives = new List<QuestObjectiveSpec>();
                for (int i = 0; i < r.Objectives.Length; i++)
                {
                    RawQuestObjective ro = r.Objectives[i];
                    ushort targetRef = ResolveQuestTarget(ro.Type, ro.Target, kv.Key, errors);
                    int count = ro.Count <= 0 ? 1 : ro.Count;
                    objectives.Add(new QuestObjectiveSpec(ro.Type, targetRef, count));
                }
                ushort[] items = ResolveItems(r.RewardItems, kv.Key, "reward.items", errors);
                uint passive = 0;
                if (r.RewardPassive.Length > 0
                    && (!_passiveIdByName.TryGetValue(r.RewardPassive, out passive) || passive == 0))
                {
                    errors.Add($"成就 {kv.Key} 引用未知被动 {r.RewardPassive}");
                }
                list.Add(new AchievementDto(id, r.Name, r.Description, r.Category, r.Hidden,
                    objectives.ToArray(), new QuestRewardSpec(items, r.RewardExp, passive)));
            }
            _achievements = ToHandleArray(list, x => x.Id);
        }

        /// <summary>效用 AI 大脑构建(M4):角色/种族绑定 + 6 权重;低句柄优先绑定。</summary>
        private void BuildBrains(Dictionary<string, RawBrain> raw, Dictionary<string, ushort> brainByName,
            List<string> errors)
        {
            var list = new List<BrainDto>();
            foreach (KeyValuePair<string, RawBrain> kv in OrderById(raw))
            {
                RawBrain r = kv.Value;
                ushort raceRef = 0;
                if (r.Race.Length > 0 && (!_raceIdByName.TryGetValue(r.Race, out raceRef) || raceRef == 0))
                    errors.Add($"大脑 {kv.Key} 引用未知种族 {r.Race}");
                var dto = new BrainDto(brainByName[kv.Key], r.NameKey,
                    r.NpcRole < 0 ? (byte)0 : (byte)r.NpcRole, raceRef,
                    Math.Clamp(r.VisionRadius, 0, 64), (int[])r.Weights.Clone());
                list.Add(dto);
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            _brains = ToHandleArray(list, x => x.Id);

            _brainByRole.Clear();
            _brainByRace.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                BrainDto b = list[i];
                if (b.NpcRole != 0 && !_brainByRole.ContainsKey(b.NpcRole))
                    _brainByRole[b.NpcRole] = b.Id;
                if (b.RaceRef != 0 && !_brainByRace.ContainsKey(b.RaceRef))
                    _brainByRace[b.RaceRef] = b.Id;
            }
        }

        /// <summary>NPC 作息构建(M4):角色绑定 + 日内工作时段;低句柄优先。</summary>
        private void BuildSchedules(Dictionary<string, RawSchedule> raw, Dictionary<string, ushort> scheduleByName,
            List<string> errors)
        {
            var list = new List<ScheduleDto>();
            foreach (KeyValuePair<string, RawSchedule> kv in OrderById(raw))
            {
                RawSchedule r = kv.Value;
                int start = Math.Clamp(r.WorkStart, 0, SimClock.TicksPerDay - 1);
                int end = Math.Clamp(r.WorkEnd, 0, SimClock.TicksPerDay - 1);
                list.Add(new ScheduleDto(scheduleByName[kv.Key],
                    r.NpcRole < 0 ? (byte)0 : (byte)r.NpcRole, start, end, r.HomeWhenOffDuty));
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            _schedules = ToHandleArray(list, x => x.Id);
            _scheduleByRole.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                ScheduleDto s = list[i];
                if (s.NpcRole != 0 && !_scheduleByRole.ContainsKey(s.NpcRole))
                    _scheduleByRole[s.NpcRole] = s.Id;
            }
        }

        private ushort[] ResolveItems(string[] ids, string owner, string field, List<string> errors)
        {
            var result = new List<ushort>();
            for (int i = 0; i < ids.Length; i++)
            {
                if (_itemIdByName.TryGetValue(ids[i], out ushort item) && item != 0)
                    result.Add(item);
                else
                    errors.Add($"城镇 {owner} {field} 引用未知物品 {ids[i]}");
            }
            return result.ToArray();
        }

        /// <summary>
        /// 经验曲线构建:curves 表(exp 类)预计算累计经验表 ExpTable[1..MaxLevel];
        /// 职业经 exp_curve 引用绑定(无引用 = 默认标准曲线)。
        /// 计算:ExpTable[l] = Σ_{k=2..l} round(a·k^b + c),b 取整指数(第一版契约),全程 Fp32 后取整。
        /// </summary>
        private void BuildExpCurves(Dictionary<string, RawCurve> raw, Dictionary<string, RawClass> classes, ContentDB db, List<string> errors)
        {
            var byId = new Dictionary<string, (long[] Table, int MaxLevel)>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, RawCurve> kv in OrderById(raw))
            {
                RawCurve c = kv.Value;
                if (c.Type != "exp") continue;
                int maxLevel = Math.Clamp(c.MaxLevel, 1, 1000);
                long[] table = new long[maxLevel + 1];
                table[0] = 0;
                table[1] = 0;
                // 整数计算(经验值可超 Fp32 量程 ±32767;b 取整指数,RoundHalfUp;负指数按 0)
                int a = c.A.ToIntRounded();
                int exponent = c.B.ToIntRounded();
                int cc = c.C.ToIntRounded();
                long cumulative = 0;
                for (int l = 2; l <= maxLevel; l++)
                {
                    // a·l^b + c:长整型幂循环乘(确定性;溢出防护:上限 1e12/级,超出 clamp)
                    long power = 1;
                    for (int e = 0; e < exponent; e++)
                        power = Math.Min(power * l, 1_000_000_000_000L);
                    long per = Math.Min((long)a * power + cc, 1_000_000_000_000L);
                    cumulative += per;
                    table[l] = cumulative;
                }
                byId[kv.Key] = (table, maxLevel);
            }

            // 职业绑定(无 exp_curve 或引用缺失 = 默认曲线 curve:exp_standard;皆无 = 线性兜底表)
            foreach (KeyValuePair<string, RawClass> kv in OrderById(classes))
            {
                ushort classId = _classIdByName[kv.Key];
                if (kv.Value.ExpCurve.Length > 0 && byId.TryGetValue(kv.Value.ExpCurve, out (long[] Table, int MaxLevel) curve))
                {
                    _expCurves[classId] = curve;
                    continue;
                }
                if (kv.Value.ExpCurve.Length > 0)
                    errors.Add($"职业 {kv.Key} 引用未知经验曲线 {kv.Value.ExpCurve}");
                if (byId.TryGetValue("curve:exp_standard", out curve))
                {
                    _expCurves[classId] = curve;
                }
                else
                {
                    // 线性兜底:每级 100 经验(仅开发期;正式数据必须带标准曲线)
                    long[] table = new long[51];
                    for (int l = 1; l <= 50; l++) table[l] = (l - 1) * 100L;
                    _expCurves[classId] = (table, 50);
                }
            }
        }

        private static IEnumerable<KeyValuePair<string, T>> OrderById<T>(Dictionary<string, T> map)
        {
            List<KeyValuePair<string, T>> sorted = new List<KeyValuePair<string, T>>(map);
            sorted.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return sorted;
        }

        private static uint[] ResolvePassiveRefs(string[] ids, Dictionary<string, uint> passiveByName, List<string> errors, string ownerId)
        {
            uint[] result = new uint[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                if (!passiveByName.TryGetValue(ids[i], out result[i]))
                {
                    result[i] = 0;
                    errors.Add($"{ownerId} 引用未知被动 {ids[i]}");
                }
            }
            return result;
        }

        private static bool TryString(JsonElement e, string prop, out string value, List<string> errors, string file)
        {
            if (e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String)
            {
                value = el.GetString()!;
                return value.Length > 0;
            }
            errors.Add($"{file}:字段 {prop} 缺失或非字符串");
            value = string.Empty;
            return false;
        }

        private static string ReqString(JsonElement e, string prop, List<string> errors, string file)
        {
            TryString(e, prop, out string v, errors, file);
            return v;
        }

        private static int ReqInt(JsonElement e, string prop, List<string> errors, string file)
        {
            if (e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v))
                return v;
            errors.Add($"{file}:字段 {prop} 缺失或非整数");
            return 0;
        }

        private static int OptInt(JsonElement e, string prop, int fallback)
        {
            return e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)
                ? v : fallback;
        }

        private static bool OptBool(JsonElement e, string prop)
        {
            return e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.True;
        }

        private static string OptString(JsonElement e, string prop)
        {
            return e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()! : string.Empty;
        }

        private static string[] OptStringArray(JsonElement e, string prop)
        {
            if (!e.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array)
                return Array.Empty<string>();
            var list = new List<string>();
            foreach (JsonElement item in el.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString()!);
            return list.ToArray();
        }

        private static string[] ReqStringArray(JsonElement e, string prop, List<string> errors, string file)
        {
            if (e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Array)
            {
                var list = new List<string>();
                foreach (JsonElement item in el.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString()!);
                return list.ToArray();
            }
            if (!e.TryGetProperty(prop, out _))
                errors.Add($"{file}:字段 {prop} 缺失");
            return Array.Empty<string>();
        }

        /// <summary>数值解析:数字或字符串小数,decimal 精确路径(02 §2.1)。</summary>
        private static Fp32 ReqFp(JsonElement e, string prop, List<string> errors, string file)
        {
            if (e.TryGetProperty(prop, out JsonElement el))
            {
                if (el.ValueKind == JsonValueKind.Number
                    && decimal.TryParse(el.GetRawText(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d))
                    return Fp32.FromDecimal(d);
                if (el.ValueKind == JsonValueKind.String) return Fp32.Parse(el.GetString()!);
            }
            errors.Add($"{file}:字段 {prop} 缺失或非法数值");
            return Fp32.Zero;
        }

        private static Fp32 OptFp(JsonElement e, string prop, Fp32 fallback, List<string> errors, string file)
        {
            if (!e.TryGetProperty(prop, out JsonElement el)) return fallback;
            if (el.ValueKind == JsonValueKind.Number
                && decimal.TryParse(el.GetRawText(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d))
                return Fp32.FromDecimal(d);
            if (el.ValueKind == JsonValueKind.String) return Fp32.Parse(el.GetString()!);
            errors.Add($"{file}:字段 {prop} 非法数值");
            return fallback;
        }

        /// <summary>
        /// 枚举解析:字段缺失 → 静默回退(可选字段);字段存在但非法 → 记错 + 回退。
        /// 必填枚举字段由调用方在解析后另行校验(见 Validator)。
        /// </summary>
        private static TEnum ParseEnum<TEnum>(JsonElement e, string prop, TEnum fallback, List<string> errors, string file)
            where TEnum : struct, Enum
        {
            if (!e.TryGetProperty(prop, out JsonElement el)) return fallback;
            if (el.ValueKind == JsonValueKind.String && Enum.TryParse(el.GetString(), true, out TEnum v))
                return v;
            errors.Add($"{file}:字段 {prop} 非法枚举值");
            return fallback;
        }

        private static EffectPrimitive PrimitiveByName(string name)
        {
            for (int i = 0; i < EffectRegistry.PrimitiveNames.Length; i++)
                if (EffectRegistry.PrimitiveNames[i] == name) return (EffectPrimitive)i;
            return EffectPrimitive.StatAdd; // 不可达(调用方已校验)
        }

        /// <summary>触发点名 → 枚举(05 passives.trigger)。</summary>
        private static readonly Dictionary<string, TriggerPoint> TriggerNames = new Dictionary<string, TriggerPoint>(StringComparer.Ordinal)
        {
            ["stat_mod"] = TriggerPoint.StatMod,
            ["on_damaged"] = TriggerPoint.OnDamaged,
            ["on_hit"] = TriggerPoint.OnHit,
            ["on_kill"] = TriggerPoint.OnKill,
            ["on_death"] = TriggerPoint.OnDeath,
            ["on_cast"] = TriggerPoint.OnCast,
            ["on_spawn"] = TriggerPoint.OnSpawn,
            ["on_status_applied"] = TriggerPoint.OnStatusApplied,
            ["on_status_removed"] = TriggerPoint.OnStatusRemoved,
            ["on_eat"] = TriggerPoint.OnEat,
            ["on_breed"] = TriggerPoint.OnBreed,
            ["on_harvest"] = TriggerPoint.OnHarvest,
            ["on_trade"] = TriggerPoint.OnTrade,
            ["on_level_up"] = TriggerPoint.OnLevelUp,
            ["on_tick"] = TriggerPoint.OnTick,
            ["on_move"] = TriggerPoint.OnMove,
        };

        /// <summary>条件 op 名 → 枚举(05 passives.conditions)。</summary>
        private static readonly Dictionary<string, ConditionOp> ConditionOps = new Dictionary<string, ConditionOp>(StringComparer.Ordinal)
        {
            ["hp_pct_lt"] = ConditionOp.HpPctLt,
            ["hp_pct_gt"] = ConditionOp.HpPctGt,
            ["mp_pct_lt"] = ConditionOp.MpPctLt,
            ["mp_pct_gt"] = ConditionOp.MpPctGt,
            ["distance_lt"] = ConditionOp.DistanceLt,
            ["random_p"] = ConditionOp.RandomP,
            ["has_status"] = ConditionOp.HasStatus,
            ["status_stacks"] = ConditionOp.StatusStacks,
            ["is_race"] = ConditionOp.IsRace,
            ["is_class"] = ConditionOp.IsClass,
            ["is_faction"] = ConditionOp.IsFaction,
            ["cooldown_ready"] = ConditionOp.CooldownReady,
            ["time_of_day"] = ConditionOp.TimeOfDay,
            ["season"] = ConditionOp.Season,
        };

        /// <summary>属性键名 → StatKey(05 代码级枚举表;hp_max 等派生键 M0 映射)。</summary>
        private static class StatKeys
        {
            private static readonly Dictionary<string, ushort> Map = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["strength"] = (ushort)StatKey.Str,
                ["agility"] = (ushort)StatKey.Agi,
                ["intellect"] = (ushort)StatKey.Int,
                ["constitution"] = (ushort)StatKey.Vit,
                ["hp_max"] = (ushort)StatKey.MaxHp,
                ["mp_max"] = (ushort)StatKey.MaxMp,
                ["hp_regen"] = (ushort)StatKey.HpRegen,
                ["mp_regen"] = (ushort)StatKey.MpRegen,
                ["attack"] = (ushort)StatKey.Attack,
                ["armor"] = (ushort)StatKey.Armor,
                ["defense"] = (ushort)StatKey.Armor,
                ["resist"] = (ushort)StatKey.Resist,
                ["movement_speed"] = (ushort)StatKey.MoveSpeed,
                ["attack_speed"] = (ushort)StatKey.AttackSpeed,
                ["crit"] = (ushort)StatKey.CritChance,
                ["crit_mult"] = (ushort)StatKey.CritMult,
                ["lifesteal"] = (ushort)StatKey.Lifesteal,
                ["reflect"] = (ushort)StatKey.Reflect,
                ["damage_out"] = (ushort)StatKey.DamageOut,
                ["cooldown_mult"] = (ushort)StatKey.CooldownMult,
                ["cost_mult"] = (ushort)StatKey.CostMult,
                ["drop_rate"] = (ushort)StatKey.DropRate,
                ["exp_rate"] = (ushort)StatKey.ExpRate,
                ["shield_pool"] = (ushort)StatKey.ShieldPool,
                ["luck"] = (ushort)StatKey.Luck,
                ["crop_growth"] = (ushort)StatKey.CropGrowth,
                ["crop_yield"] = (ushort)StatKey.CropYield,
                ["crop_pest_resist"] = (ushort)StatKey.CropPestResist,
                ["crop_hardiness"] = (ushort)StatKey.CropHardiness,
                ["skill_max_level_bonus"] = (ushort)StatKey.SkillMaxLevelBonus,
                ["gather_speed_mult"] = (ushort)StatKey.GatherSpeedMult,
                ["gather_drop_mult"] = (ushort)StatKey.GatherDropMult,
                ["gather_area_radius"] = (ushort)StatKey.GatherAreaRadius,
                ["auto_harvest_radius"] = (ushort)StatKey.AutoHarvestRadius,
                ["livestock_product_mult"] = (ushort)StatKey.LivestockProductMult,
                ["breed_chance_add"] = (ushort)StatKey.BreedChanceAdd,
                ["pipe_throughput_mult"] = (ushort)StatKey.PipeThroughputMult,
                ["storage_capacity_mult"] = (ushort)StatKey.StorageCapacityMult,
                ["auto_burn_radius"] = (ushort)StatKey.AutoBurnRadius,
                ["auto_burn_damage"] = (ushort)StatKey.AutoBurnDamage,
                ["loot_mult"] = (ushort)StatKey.LootMult,
                ["survival_decay_mult"] = (ushort)StatKey.SurvivalDecayMult,
                ["bank_interest_add"] = (ushort)StatKey.BankInterestAdd,
                ["shop_price_mult"] = (ushort)StatKey.ShopPriceMult,
                ["shop_sell_mult"] = (ushort)StatKey.ShopSellMult,
                ["trade_fee_mult"] = (ushort)StatKey.TradeFeeMult,
                ["craft_cost_mult"] = (ushort)StatKey.CraftCostMult,
                ["craft_extra_output_chance"] = (ushort)StatKey.CraftExtraOutputChance,
                ["extra_equip_slot"] = (ushort)StatKey.ExtraEquipSlot,
                ["hunger_immunity"] = (ushort)StatKey.HungerImmunity,
                ["thirst_immunity"] = (ushort)StatKey.ThirstImmunity,
                ["disease_immunity"] = (ushort)StatKey.DiseaseImmunity,
                ["cold_immunity"] = (ushort)StatKey.ColdImmunity,
                ["heat_immunity"] = (ushort)StatKey.HeatImmunity,
            };

            public static bool TryGet(string name, out ushort key) => Map.TryGetValue(name, out key);
        }

    }
}
