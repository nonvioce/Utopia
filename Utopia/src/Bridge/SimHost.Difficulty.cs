using System;
using System.Text.Json.Nodes;
using Godot;
using SimCore.Content;
using SimCore.Infra;

namespace Utopia.Bridge
{
    public partial class SimHost : Node
    {
        /// <summary>当前档难度句柄(开档后有效;0 = 尚未开档)。</summary>
        public int get_difficulty_handle() => _difficultyRef;

        /// <summary>采集物剩余收获次数(非采集物 = 0)。</summary>
        public int get_block_charges(int x, int y)
            => _engine?.Gather.RemainingCharges(new Cell(x, y)) ?? 0;

        /// <summary>当前档完整难度行(含 handle;未开档返回空对象)。</summary>
        public string get_difficulty_json()
        {
            var obj = new JsonObject();
            if (_engine != null && _difficultyRef != 0
                && _engine.Content.TryGetDifficulty((ushort)_difficultyRef, out DifficultyDto dto))
            {
                AppendDifficultyRow(obj, (ushort)_difficultyRef, in dto);
            }
            return obj.ToJsonString();
        }

        /// <summary>全部难度表(主菜单选择用;按句柄升序)。</summary>
        public string get_difficulties_json()
        {
            var arr = new JsonArray();
            if (_engine != null)
            {
                for (ushort h = 1; _engine.Content.TryGetDifficulty(h, out DifficultyDto dto); h++)
                {
                    var obj = new JsonObject();
                    AppendDifficultyRow(obj, h, in dto);
                    arr.Add(obj);
                }
            }
            return arr.ToJsonString();
        }

        /// <summary>是否可复活(铁人档不可;镜像 SimEngine.RespawnPlayer 的铁人返回 false)。</summary>
        public bool can_respawn() => _engine != null && !_engine.CurrentDifficulty.Ironman;

        /// <summary>
        /// 解析并校验种族出身(开档):player_selectable 回退默认 → 难度门槛校验 →
        /// 默认出身被限制时改用第一个合法项。返回 false 表示显式出身被难度禁止(_fatalError 已写)。
        /// </summary>
        private bool ResolveRace(int raceRef, in DifficultyDto diff, out ushort race)
        {
            var content = _engine!.Content;
            race = (ushort)raceRef;
            if (race != 0)
            {
                if (!content.TryGetRace(race, out RaceDto raceDto))
                {
                    GD.PushWarning($"开档:种族句柄 {raceRef} 不存在,回退默认种族");
                    race = 0;
                }
                else if (!raceDto.PlayerSelectable)
                {
                    GD.PushWarning($"开档:种族 {raceDto.StringId} 未标记 player_selectable,回退默认种族");
                    race = 0;
                }
            }
            if (race != 0 && content.TryGetRace(race, out RaceDto r)
                && !DifficultyGate.AllowsRace(diff, r))
            {
                _fatalError = "噩梦难度只允许劣势种族/职业";
                return false;
            }
            // D.2:噩梦禁止带生存免疫特殊技能的种族(按技能效果判定,不写技能 ID)。
            if (diff.Ironman && race != 0 && content.TryGetRace(race, out RaceDto immunityRace)
                && DifficultyGate.HasSurvivalImmunity(content, in immunityRace))
            {
                _fatalError = "噩梦难度不能选择带生存免疫的种族";
                return false;
            }
            ushort human = content.RaceIdOf("race:human");
            if (race == 0 && human != 0 && content.TryGetRace(human, out RaceDto humanDto)
                && !DifficultyGate.AllowsRace(diff, humanDto))
                race = DifficultyGate.FirstAllowedRace(content, diff);
            return true;
        }

        /// <summary>解析并校验职业出身(开档);语义同 <see cref="ResolveRace"/>。</summary>
        private bool ResolveClass(int classRef, in DifficultyDto diff, out ushort cls)
        {
            var content = _engine!.Content;
            cls = (ushort)classRef;
            if (cls != 0)
            {
                if (!content.TryGetClass(cls, out ClassDto classDto))
                {
                    GD.PushWarning($"开档:职业句柄 {classRef} 不存在,回退默认职业");
                    cls = 0;
                }
                else if (!classDto.PlayerSelectable)
                {
                    GD.PushWarning($"开档:职业 {classDto.StringId} 未标记 player_selectable,回退默认职业");
                    cls = 0;
                }
            }
            if (cls != 0 && content.TryGetClass(cls, out ClassDto c)
                && !DifficultyGate.AllowsClass(diff, c))
            {
                _fatalError = "噩梦难度只允许劣势种族/职业";
                return false;
            }
            ushort farmer = content.ClassIdOf("class:farmer");
            if (cls == 0 && farmer != 0 && content.TryGetClass(farmer, out ClassDto farmerDto)
                && !DifficultyGate.AllowsClass(diff, farmerDto))
                cls = DifficultyGate.FirstAllowedClass(content, diff);
            return true;
        }

        /// <summary>难度 ID 字符串 → 中文名(空/未知回退默认档名;仅表现层展示用)。</summary>
        private string DifficultyNameOf(string stringId)
        {
            if (_engine == null) return "";
            ushort h = string.IsNullOrEmpty(stringId)
                ? _engine.Content.DefaultDifficultyId : _engine.Content.DifficultyIdOf(stringId);
            if (h != 0 && _engine.Content.TryGetDifficulty(h, out DifficultyDto dto)) return dto.Name;
            return stringId;
        }

        /// <summary>强度档 → 字符串(主菜单出身选择展示用)。</summary>
        private static string PowerTierName(PowerTier tier) => tier switch
        {
            PowerTier.Weak => "weak",
            PowerTier.Standard => "standard",
            PowerTier.Strong => "strong",
            _ => "",
        };

        private static void AppendDifficultyRow(JsonObject obj, ushort handle, in DifficultyDto dto)
        {
            obj["handle"] = handle;
            obj["id"] = dto.StringId;
            obj["name"] = dto.Name;
            obj["description"] = dto.Description;
            obj["order"] = dto.Order;
            obj["default"] = dto.IsDefault;
            obj["ironman"] = dto.Ironman;
            var features = new JsonArray();
            for (int i = 0; i < dto.Features.Length; i++) features.Add(dto.Features[i]);
            obj["features"] = features;
            var tiers = new JsonArray();
            if (dto.Allows(PowerTier.Weak)) tiers.Add("weak");
            if (dto.Allows(PowerTier.Standard)) tiers.Add("standard");
            if (dto.Allows(PowerTier.Strong)) tiers.Add("strong");
            obj["allowed_tiers"] = tiers;
        }
    }
}
