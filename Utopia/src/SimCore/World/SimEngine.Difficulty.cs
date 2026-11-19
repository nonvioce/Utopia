using SimCore.Content;
using SimCore.Infra;

namespace SimCore.World
{
    public sealed partial class SimEngine
    {
        /// <summary>当前难度句柄(0 = 尚未开档;开档时由 ApplyDifficulty 解析)。</summary>
        public ushort DifficultyId { get; private set; }

        /// <summary>当前难度 DTO(运行期只读;开档/读档均持久化难度)。</summary>
        public DifficultyDto CurrentDifficulty => _difficultyDto;

        /// <summary>当前难度规则(运行期数值形态;构造后由内容表 default 覆盖)。</summary>
        private DifficultyRules _difficulty = DifficultyRules.Hard;

        /// <summary>当前难度 DTO 缓存(构造后由内容表 default 覆盖)。</summary>
        private DifficultyDto _difficultyDto = default;

        /// <summary>应用难度(0 = 默认档):解析 DTO → 写 DifficultyId/_difficultyDto/_difficulty 与死亡规则。</summary>
        private void ApplyDifficulty(ushort difficultyRef)
        {
            DifficultyDto dto = ResolveDifficulty(difficultyRef);
            _difficultyDto = dto;
            DifficultyId = dto.Id;
            _difficulty = DifficultyRules.From(in dto);
            _itemCore.SetDeathKeepsItems(dto.DeathKeepsItems);
            _itemCore.SetGoldLoss(dto.GoldLossPct);
            int nodePct = _difficulty.NodeDensityMult.Raw == Fp32.OneRaw
                ? 100
                : (Fp32.FromInt(100) * _difficulty.NodeDensityMult).ToIntRounded();
            _worldCore.SetNodeDensityPct(nodePct);
            _gatheringCore.SetRespawnMultiplier(_difficulty.NodeRespawnMult);
        }

        /// <summary>按 ID 字符串应用难度(读档用);未知 ID 回退困难档并警告。</summary>
        private void ApplyDifficulty(string id)
        {
            ushort handle = _content.DifficultyIdOf(id);
            if (handle == 0)
            {
                SimLog.Warn($"读档:难度 ID {id} 未知,回退困难档");
                ApplyDifficulty((ushort)0);
                return;
            }
            ApplyDifficulty(handle);
        }

        /// <summary>开档时把当前难度注入生存/战斗/实体域(须在玩家生成后调用,怪物生成前)。</summary>
        private void InjectDifficulty(EntityId player)
        {
            _survivalCore.SetDifficulty(in _difficulty, player);
            _combatCore.SetDifficulty(in _difficulty, player);
            _entityCore.SetDifficulty(in _difficulty);
        }

        /// <summary>开档玩家接线:各域 SetPlayer + 难度注入 + 难度开局掉落/经验加成与物资/被动。</summary>
        private void FinishPlayerSetup(EntityId player)
        {
            _worldCore.SetPlayer(player);
            _aiCore.SetPlayer(player);
            _itemCore.SetPlayer(player);
            _entityCore.SetPlayer(player);
            _achievementCore.SetPlayer(player);

            InjectDifficulty(player);
            _entityCore.ApplyPlayerDifficulty(player, in _difficulty);
            foreach (StartingItem it in _difficulty.StartingItems)
                GrantItem(player, it.ItemId, it.Count);
            foreach (uint p in _difficulty.PlayerPassives)
                GrantPassive(player, p);
        }

        /// <summary>解析难度句柄:0 = 默认档;未知句柄 = 回退困难档并警告。</summary>
        private DifficultyDto ResolveDifficulty(ushort difficultyRef)
        {
            ushort id = difficultyRef != 0 ? difficultyRef : _content.DefaultDifficultyId;
            if (_content.TryGetDifficulty(id, out DifficultyDto dto))
                return dto;

            ushort hardId = _content.DifficultyIdOf("difficulty:hard");
            if (hardId != 0 && _content.TryGetDifficulty(hardId, out DifficultyDto hard))
            {
                SimLog.Warn($"难度句柄 {difficultyRef} 未知,回退困难档");
                return hard;
            }
            throw new SimException($"难度解析失败:句柄 {difficultyRef} 未知且 difficulty:hard 缺失");
        }
    }
}
