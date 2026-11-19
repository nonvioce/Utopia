using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using DomainAi = SimCore.Domain.AICore;
using DomainAuto = SimCore.Domain.AutoCore;
using DomainBreed = SimCore.Domain.BreedCore;
using DomainCombat = SimCore.Domain.CombatCore;
using DomainEconomy = SimCore.Domain.EconomyCore;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainGather = SimCore.Domain.GatheringCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using DomainQuest = SimCore.Domain.QuestCore;
using DomainSurvival = SimCore.Domain.SurvivalCore;
using DomainWorld = SimCore.Domain.WorldCore;
using SimCore.Save;


namespace SimCore.World
{
    /// <summary>装配期 archetype 集合(创建逻辑拆出 Create,保持函数可读)。</summary>
    internal readonly struct EngineArchetypes
    {
        public readonly ArchetypeId Character;
        public readonly ArchetypeId Projectile;
        public readonly ArchetypeId Egg;
        public readonly ArchetypeId GroundItem;

        public EngineArchetypes(ArchetypeId character, ArchetypeId projectile, ArchetypeId egg,
            ArchetypeId groundItem)
        {
            Character = character;
            Projectile = projectile;
            Egg = egg;
            GroundItem = groundItem;
        }
    }

    public sealed partial class SimEngine : ISaveSource
    {

        /// <summary>M5:按 towns 数据生成 NPC(开档调用;读档缺失时由 SimHost 补)。</summary>
        public int SpawnTownContent()
        {
            int spawned = 0;
            List<(Cell Cell, byte Role, byte NameIndex)> list = _worldCore.TownNpcSpawns();
            for (int i = 0; i < list.Count; i++)
            {
                (Cell cell, byte role, byte nameIndex) = list[i];
                if (SpawnNpc(cell, role, nameIndex).IsValid) spawned++;
            }
            return spawned;
        }

        /// <summary>M5:旧档没有城镇 NPC 时补生成(读档后调用;已有则不动)。</summary>
        public int EnsureTownNpcs() => _entityCore.NpcCount() > 0 ? 0 : SpawnTownContent();

        /// <summary>M5:主线 Boss 巢穴 = 距原点最近的遗迹群系格(找不到返回 MaxValue)。</summary>
        private Cell LocateBossLair()
        {
            ushort ruins = _content.BiomeIdOf("biome:ruins");
            return _worldCore.FindBiomeCell(ruins, new Cell(0, 0), 512);
        }

        /// <summary>M5:当前 Boss 巢穴中心(调试/测试用)。</summary>
        public Cell BossLairCell => _worldCore.BossLair;

        /// <summary>注册 archetype(装配期一次;组件集合见技术设计 02 §2.7)。</summary>
        private static EngineArchetypes CreateArchetypes(World world)
        {
            ArchetypeId character = world.CreateArchetype(
                typeof(CompPosition), typeof(CompMovement), typeof(CompStats), typeof(CompStatBlock),
                typeof(CompPassives), typeof(CompStatuses), typeof(CompTimers), typeof(CompSkills),
                typeof(CompActiveSlots),
                typeof(CompNeeds), typeof(CompMorality), typeof(CompNpc), typeof(CompSquad),
                typeof(CompUtility)); // v0.3 生存/道德 + M2 NPC + M3 小队 + M4 效用权重 + S 主动槽
            ArchetypeId projectile = world.CreateArchetype(typeof(CompProjectile), typeof(CompPosition));
            // M2 卵生:蛋实体(非角色,不参与战斗/属性)
            ArchetypeId egg = world.CreateArchetype(typeof(CompPosition), typeof(CompEgg));
            // M4 地面掉落物:位置 + 物品(非角色,不参与战斗/属性/存档)
            ArchetypeId groundItem = world.CreateArchetype(typeof(CompPosition), typeof(CompGroundItem));
            return new EngineArchetypes(character, projectile, egg, groundItem);
        }

        private void RouteQuestAccept(in SimCommand cmd)
        {
            byte boardIndex = cmd.B >= 0 && cmd.B <= 254 ? (byte)cmd.B : (byte)0xFF;
            ushort questRef = (ushort)cmd.A;
            var payload = new DomainQuest.QuestAcceptPayload(questRef, default, boardIndex);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.QuestAcceptRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteQuestChoice(in SimCommand cmd)
        {
            var payload = new DomainQuest.QuestProgressPayload((ushort)cmd.A, (byte)cmd.B, 1);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.QuestProgressRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteEatDrink(in SimCommand cmd)
        {
            ushort itemId = (ushort)cmd.A;
            if (!_content.TryGetItem(itemId, out ItemDto item)) return;
            byte kind = (item.Tags & ItemTags.Edible) != 0 ? DomainSurvival.ConsumeKinds.Food
                : (item.Tags & ItemTags.Drinkable) != 0 ? DomainSurvival.ConsumeKinds.Drink
                : DomainSurvival.ConsumeKinds.Medicine;
            var payload = new DomainSurvival.ConsumePayload(itemId, kind);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.ConsumeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        /// <summary>C1 TalkTo(M4):对 NPC 发起对话 → 0x199 DialogueStarted 事实(V=角色,Source=玩家)。</summary>
        private void RouteTalkTo(in SimCommand cmd)
        {
            EntityId npc = new EntityId((uint)cmd.A);
            if (!npc.IsValid || !_world.Exists(npc)) return;
            byte role = 0;
            if (_world.Has<CompNpc>(npc)) role = _world.Get<CompNpc>(npc).Role;
            if (role == 0) return;
            _bus.Publish(SimEvent.Broadcast(EventIds.DialogueStarted, npc, cmd.Actor,
                Fp32.FromInt(role), 0));
        }

        /// <summary>C1 DodgeRoll:存活且未被控制 → WorldCore 翻滚(位移 + 无敌帧)。</summary>
        private void RouteDodge(in SimCommand cmd)
        {
            if (!_entityCore.IsAlive(cmd.Actor) || _entityCore.HasControlStatus(cmd.Actor)) return;
            _worldCore.OnDodgeCommand(cmd.Actor, cmd.A, cmd.B);
        }

        private void RouteUnequip(in SimCommand cmd)
        {
            byte slot = (byte)cmd.A;
            if (slot is < 1 or > 3) return;
            var payload = new DomainItem.EquipPayload(0, slot);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.EquipRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteGather(in SimCommand cmd)
        {
            var payload = new GatherPayload(new Cell(cmd.A, cmd.B), (ushort)cmd.Payload);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.GatherRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RoutePlant(in SimCommand cmd)
        {
            var payload = new DomainFarm.PlantPayload(new Cell(cmd.A, cmd.B), (ushort)cmd.Payload);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.PlantRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteHarvest(in SimCommand cmd)
        {
            int plotId = _farmCore.PlotIdAtCell(new Cell(cmd.A, cmd.B));
            if (plotId == 0) return;
            var payload = new DomainFarm.HarvestPayload(plotId);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteFertilize(in SimCommand cmd)
        {
            int plotId = _farmCore.PlotIdAtCell(new Cell(cmd.A, cmd.B));
            if (plotId == 0) return;
            var payload = new DomainFarm.FertilizePayload(plotId);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.FertilizeRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RoutePesticide(in SimCommand cmd)
        {
            int plotId = _farmCore.PlotIdAtCell(new Cell(cmd.A, cmd.B));
            if (plotId == 0) return;
            var payload = new DomainFarm.PesticidePayload(plotId);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.PesticideRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteWater(in SimCommand cmd)
        {
            var cell = new Cell(cmd.A, cmd.B);
            int plotId = _farmCore.PlotIdAtCell(cell);
            var payload = new DomainFarm.WaterPayload(plotId, Fp32.One, 0, cell);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.WaterRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        private void RouteCropCross(in SimCommand cmd)
        {
            var payload = new DomainFarm.CropCrossPayload(cmd.A, cmd.B);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.CropCrossRequest, cmd.Actor, cmd.Actor, Fp32.Zero, h));
        }

        /// <summary>C2 快照(01 §1.6):M0 全量重建,行序 = 存储行序。</summary>
        private void BuildSnapshot()
        {
            int count = _world.Count<CompPosition, CompStats>();
            SimSnapshot snap = Snapshot;
            EnsureCapacity(snap, count);

            if (count == 0)
            {
                snap.SetCount(0);
                return;
            }
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompPosition, CompStats>(entities);

            for (int i = 0; i < count; i++)
            {
                EntityId id = entities[i];
                ref CompPosition pos = ref _world.Get<CompPosition>(id);
                ref CompStats stats = ref _world.Get<CompStats>(id);
                snap.Ids[i] = (int)id.Value;
                snap.Pos[i * 2] = pos.Cell.X;
                snap.Pos[i * 2 + 1] = pos.Cell.Y;
                snap.HpMp[i * 2] = stats.Hp.Raw;
                snap.HpMp[i * 2 + 1] = stats.Mp.Raw;
                snap.StatHash[i] = stats.StatHash;
                snap.Flags[i] = pos.Facing;
                snap.Anim[i] = 0;
            }
            snap.SetCount(count);
        }

        private static void EnsureCapacity(SimSnapshot snap, int count)
        {
            if (snap.Ids.Length < count)
            {
                int next = Math.Max(count, snap.Ids.Length * 2);
                snap.Ids = new int[next];
                snap.Pos = new int[next * 2];
                snap.HpMp = new int[next * 2];
                snap.StatHash = new int[next];
                snap.Flags = new int[next];
                snap.Anim = new int[next];
            }
        }
    }
}
