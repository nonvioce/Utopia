using System;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Save;
using DomainEconomy = SimCore.Domain.EconomyCore;

namespace SimCore.World
{
    /// <summary>
    /// SimEngine 组合根辅助(REV-6):从 <see cref="SimEngine.Create"/> 等价提取的装配片段,
    /// 只做「按原顺序调用」,不改变任何注册顺序(顺序即 ABI)。
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>原 Create 第 1 步:加载数据表并做引用完整性校验(失败 = 拒绝启动)。</summary>
        private static ContentDB LoadValidatedContent(string dataDir)
        {
            ContentDB content = ContentDB.Load(dataDir);
            if (content.Errors.Count > 0)
            {
                string all = string.Join("\n  ", content.Errors);
                throw new SimException($"ContentDB 校验失败({content.Errors.Count} 项):\n  {all}");
            }
            return content;
        }

        /// <summary>原 Create 第 6a 步:建存档系统并按固定注册序接入各域存档源。</summary>
        private void InitializeSaveSystem(string dataDir, string? saveRoot, ISaveBackend? saveBackend)
        {
            string root = saveRoot ?? Path.Combine(dataDir, "..", "saves");
            var saveSystem = new SaveSystem(
                saveBackend ?? new JsonFileBackend(root), new DirectoryBackupStore(root));
            saveSystem.Register(this);          // meta(tick/seed/player/RNG)最先
            saveSystem.Register(_worldCore);
            saveSystem.Register(_entityCore);
            saveSystem.Register(_itemCore);
            saveSystem.Register(_combatCore);    // 暴击/掉落随机流
            saveSystem.Register(_survivalCore);  // 需求/疾病在实体重建后覆盖
            saveSystem.Register(_gatheringCore);
            saveSystem.Register(_farmCore);
            saveSystem.Register(_breedCore);
            saveSystem.Register(_autoCore);
            saveSystem.Register(_economyCore);
            saveSystem.Register(_moralityCore);
            saveSystem.Register(_questCore);
            saveSystem.Register(_achievementCore);
            saveSystem.Register(_appearanceCore); // B6-a:外观预设(独立分节,旧档缺失 = 默认)
            _saveSystem = saveSystem;
        }

        /// <summary>原 Create 第 6 步:定向请求处理器静态绑定到所属域(01 §1.7)。</summary>
        private void SubscribeRequestHandlers()
        {
            _bus.SubscribeDirected(EventIds.SpawnRequest, _entityCore.OnSpawnRequest);
            _bus.SubscribeDirected(EventIds.DamageRequest, _entityCore.OnDamageRequest);
            _bus.SubscribeDirected(EventIds.AttributeChangeRequest, _entityCore.OnAttrChangeRequest);
            _bus.SubscribeDirected(EventIds.StatusApplyRequest, _entityCore.OnStatusApplyRequest);
            _bus.SubscribeDirected(EventIds.PassiveChangeRequest, _entityCore.OnPassiveChangeRequest);
            _bus.SubscribeDirected(EventIds.SkillGrantRequest, _entityCore.OnSkillGrantRequest);
            _bus.SubscribeDirected(EventIds.ExpGrantRequest, _entityCore.OnExpGrantRequest);
            _bus.SubscribeDirected(EventIds.MutationChangeRequest, _entityCore.OnMutationChangeRequest);
            _bus.SubscribeDirected(EventIds.BlockChangeRequest, _worldCore.OnBlockChangeRequest);
            _bus.SubscribeDirected(EventIds.DecorPlaceRequest, _worldCore.OnDecorPlaceRequest);
            _bus.SubscribeDirected(EventIds.DecorRotateRequest, _worldCore.OnDecorRotateRequest);
            _bus.SubscribeDirected(EventIds.DecorRemoveRequest, _worldCore.OnDecorRemoveRequest);
            _bus.SubscribeDirected(EventIds.SkillEffectRequest, _combatCore.OnSkillEffectRequest);
            _bus.SubscribeDirected(EventIds.ProjectileSpawnRequest, _combatCore.OnProjectileSpawnRequest);
            _bus.SubscribeDirected(EventIds.ConsumeRequest, _survivalCore.OnConsumeRequest);
            _bus.SubscribeDirected(EventIds.GatherRequest, _gatheringCore.OnGatherRequest);
            _bus.SubscribeDirected(EventIds.PlantRequest, _farmCore.OnPlantRequest);
            _bus.SubscribeDirected(EventIds.WaterRequest, _farmCore.OnWaterRequest);
            _bus.SubscribeDirected(EventIds.HarvestRequest, _farmCore.OnHarvestRequest);
            _bus.SubscribeDirected(EventIds.CropCrossRequest, _farmCore.OnCropCrossRequest);
            _bus.SubscribeDirected(EventIds.FertilizeRequest, _farmCore.OnFertilizeRequest);
            _bus.SubscribeDirected(EventIds.PesticideRequest, _farmCore.OnPesticideRequest);
            _bus.SubscribeDirected(EventIds.BreedRequest, _breedCore.OnBreedRequest);
            _bus.SubscribeDirected(EventIds.TameAttemptRequest, _breedCore.OnTameAttemptRequest);
            _bus.SubscribeDirected(EventIds.HatchRequest, _breedCore.OnHatchRequest);
            _bus.SubscribeDirected(EventIds.TransferRequest, _itemCore.OnTransferRequest);
            _bus.SubscribeDirected(EventIds.CraftRequest, _itemCore.OnCraftRequest);
            _bus.SubscribeDirected(EventIds.EquipRequest, _itemCore.OnEquipRequest);
            _bus.SubscribeDirected(EventIds.DurabilityWearRequest, _itemCore.OnDurabilityWearRequest);
            _bus.SubscribeDirected(EventIds.ToolRefillRequest, _itemCore.OnToolRefillRequest);
            _bus.SubscribeDirected(EventIds.KnowledgeGrantRequest, _itemCore.OnKnowledgeGrantRequest);
            _bus.SubscribeDirected(EventIds.TradeRequest, _economyCore.OnTradeRequest);
            _bus.SubscribeDirected(EventIds.OrderPlaceRequest, _economyCore.OnOrderPlaceRequest);
            _bus.SubscribeDirected(EventIds.ActReportRequest, _moralityCore.OnActReportRequest);
            _bus.SubscribeDirected(EventIds.TaskAssignRequest, _aiCore.OnTaskAssignRequest);
            _bus.SubscribeDirected(EventIds.SquadOrderRequest, _aiCore.OnSquadOrderRequest);
            _bus.SubscribeDirected(EventIds.MachinePlaceRequest, _autoCore.OnMachinePlaceRequest);
            _bus.SubscribeDirected(EventIds.NetworkConnectRequest, _autoCore.OnNetworkConnectRequest);
            _bus.SubscribeDirected(EventIds.MachineInsertRequest, _autoCore.OnMachineInsertRequest);
            _bus.SubscribeDirected(EventIds.MachineExtractRequest, _autoCore.OnMachineExtractRequest);
            _bus.SubscribeDirected(EventIds.MachineRemoveRequest, _autoCore.OnMachineRemoveRequest);
            _bus.SubscribeDirected(EventIds.MachineToggleRequest, _autoCore.OnMachineToggleRequest);
            _bus.SubscribeDirected(EventIds.QuestAcceptRequest, _questCore.OnQuestAcceptRequest);
            _bus.SubscribeDirected(EventIds.QuestProgressRequest, _questCore.OnQuestProgressRequest);
        }

        /// <summary>原 Create 第 7 步:事实订阅(跨域协作,04 §4.x 各域订阅表)。</summary>
        private void SubscribeFactHandlers()
        {
            _bus.Subscribe(EventIds.EntityDied, OnEntityDied);
            _bus.Subscribe(EventIds.EntityDied, _combatCore.OnEntityDied);
            _bus.Subscribe(EventIds.PassiveChanged, _entityCore.OnPassiveChanged);
            _bus.Subscribe(EventIds.TickEnd, _entityCore.OnTickEnd);
            _bus.Subscribe(EventIds.TickEnd, _itemCore.OnTickEnd);
            _bus.Subscribe(EventIds.EntityDamaged, _entityCore.OnEntityDamagedForMutation);
            _bus.Subscribe(EventIds.EntityDamaged, _combatCore.OnEntityDamagedInterruptCast); // M4 读条打断
            _bus.Subscribe(EventIds.NeedChanged, _breedCore.OnConsumeForTame);
            _bus.Subscribe(EventIds.OffspringBorn, _breedCore.OnOffspringBorn);
            _bus.Subscribe(EventIds.EntitySpawned, _breedCore.OnEntitySpawned);
            _bus.Subscribe(EventIds.BlockChanged, _gatheringCore.OnBlockChanged);
            _bus.Subscribe(EventIds.BlockChanged, _worldCore.OnBlockChanged); // S2 拆仓廪清除投放点引用
            _bus.Subscribe(EventIds.BlockChanged, _itemCore.OnBlockChanged); // M1 建造材料消耗/返还
            _bus.Subscribe(EventIds.BlockChanged, _questCore.OnBlockChanged);
            _bus.Subscribe(EventIds.BlockChanged, OnBlockChangedForNeighborUpdate); // B3b:登记下一 tick 邻居更新
            _bus.Subscribe(EventIds.BlockChanged, OnBlockChangedForDoorIndex); // B3c:维护门格索引
            _bus.Subscribe(EventIds.Kill, _questCore.OnKill);
            _bus.Subscribe(EventIds.Equipped, _entityCore.OnEquippedSyncWeaponSkills); // M4 武器技能轨
            _bus.Subscribe(EventIds.LootDropped, _itemCore.OnLootDropped); // M4 地面掉落物
            _bus.Subscribe(EventIds.ItemTransferred, _questCore.OnItemTransferred);
            _bus.Subscribe(EventIds.Gathered, _questCore.OnGathered);
            _bus.Subscribe(EventIds.DialogueStarted, _questCore.OnDialogueStarted);
            _bus.Subscribe(EventIds.CropHarvested, _questCore.OnCropHarvested);
            _bus.Subscribe(EventIds.TradeCompleted, _questCore.OnTradeCompleted);
            _bus.Subscribe(EventIds.FactionHostilityChanged, DomainEconomy.EconomyCore.OnFactionHostilityChanged);
            _bus.Subscribe(EventIds.EntityDied, _moralityCore.OnEntityDied);
            _bus.Subscribe(EventIds.EntityDied, _itemCore.OnEntityDied); // 玩家死亡掉落背包
            _bus.Subscribe(EventIds.EntitySpawned, _autoCore.OnEntitySpawned);
            _bus.Subscribe(EventIds.EntityDied, _autoCore.OnEntityDied);
            _bus.Subscribe(EventIds.WorkFailed, _aiCore.OnWorkFailed); // B2b:失败冷却/换目标
        }

        /// <summary>原 Create 第 8 步:触发点订阅(TriggerDispatcher 订阅全部触发点映射的事实事件)。</summary>
        private void SubscribeTriggerHandlers()
        {
            _bus.Subscribe(EventIds.EntityDamaged, OnTriggerDispatch);
            _bus.Subscribe(EventIds.Hit, OnTriggerDispatch);
            _bus.Subscribe(EventIds.Kill, OnTriggerDispatch);
            _bus.Subscribe(EventIds.EntityDied, OnTriggerDispatch);
            _bus.Subscribe(EventIds.SkillCast, OnTriggerDispatch);
            _bus.Subscribe(EventIds.EntitySpawned, OnTriggerDispatch);
            _bus.Subscribe(EventIds.StatusApplied, OnTriggerDispatch);
            _bus.Subscribe(EventIds.StatusRemoved, OnTriggerDispatch);
            _bus.Subscribe(EventIds.NeedChanged, OnTriggerDispatch);
            _bus.Subscribe(EventIds.OffspringBorn, OnTriggerDispatch);
            _bus.Subscribe(EventIds.CropHarvested, OnTriggerDispatch);
            _bus.Subscribe(EventIds.TradeCompleted, OnTriggerDispatch);
            _bus.Subscribe(EventIds.LevelUp, OnTriggerDispatch);
        }
    }
}
