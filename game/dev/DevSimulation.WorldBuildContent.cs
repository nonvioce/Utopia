using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    /// <summary>压测档：64 块地全部种上，四种作物按行轮换，最后一排为成熟态。</summary>
    private void PlantStressCrops()
    {
        for (int i = 0; i < _plotIds.Count; i++)
        {
            int plotId = _plotIds[i];
            bool mature = i % 8 == 7;
            _world.Add(plotId, new Crop
            {
                CropHandle = i % 4,
                PlantedTick = _tick,
                Stage = mature ? 3 : i % 3,
                StageProgress = mature ? RuleUnits.ProgressPerTick : 0,
                Mature = mature,
                Harvests = 0,
                Water = 50,
                WateredFromTick = _tick,
                WateredUntilTick = _tick + StageTicks,
                BonusPrice = 0,
                BonusQuantity = 0,
            });
            AppendLog(LogTrigger.CropPlanted, 1);
        }
    }

    /// <summary>创建一块可耕地并登记到 id / 格坐标索引；初始地与买地共用。</summary>
    private EntityId CreatePlotAt(int x, int y, int largeBlockPercent)
    {
        int id = _world.Create();
        _world.Add(id, new Soil
        {
            Fallowed = false,
            FertilityBp = _content.Tuning.Land.FertilityBp,
            LargeBlockPercent = largeBlockPercent,
            TilledTick = 0,
        });
        _world.Add(id, new GridPosition { X = x, Y = y });
        _plotIds.Add(id);
        _plotIdByCell[(x, y)] = id;
        return new EntityId(id);
    }

    /// <summary>每块待售土地一个 LandParcelState；有山石的土地再挂一个 ObstacleState。</summary>
    private void BuildLandStates()
    {
        _landStateIds.Clear();
        _obstacleStateIds.Clear();
        for (int handle = 0; handle < _content.LandParcels.Count; handle++)
        {
            LandParcelDef definition = _content.LandParcels[handle];
            int state = _world.Create();
            _world.Add(state, new LandParcelState { LandHandle = handle, Purchased = false });
            _landStateIds[handle] = state;

            if (definition.Obstacle)
            {
                int obstacle = _world.Create();
                _world.Add(obstacle, new ObstacleState { LandHandle = handle, Cleared = false });
                _obstacleStateIds[handle] = obstacle;
            }
        }
    }

    /// <summary>
    /// 每张执照 / 每项研究一个状态实体。执照按内容表的默认解锁标记初始化，
    /// 研究一律从「未完成」开始；读档时先重建再覆盖。
    /// </summary>
    private void BuildProgressStates()
    {
        _licenseStateIds.Clear();
        _researchStateIds.Clear();
        _placeStateIds.Clear();
        _investmentStateIds.Clear();
        _tourStateIds.Clear();
        _contestStateIds.Clear();
        // 剧情没有「未上架」状态实体：存在即已上架，读档时按 DevStorySave 重建。
        _storyStateIds.Clear();
        for (int handle = 0; handle < _content.Licenses.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new LicenseState
            {
                LicenseHandle = handle,
                Unlocked = _content.Licenses[handle].UnlockedByDefault,
            });
            _licenseStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Research.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new ResearchState
            {
                ResearchHandle = handle,
                Unlocked = false,
            });
            _researchStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Places.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new PlaceState
            {
                PlaceHandle = handle,
                Phase = PlacePhase.Unopened,
            });
            _placeStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Investments.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new InvestmentState
            {
                InvestmentHandle = handle,
                Invested = false,
                ExecCount = 0,
                LastPaidMonth = -1,
            });
            _investmentStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Unfound,
                ExecNum = 0,
                BestScore = 0,
                LastExecMonth = -1,
            });
            _tourStateIds[handle] = entity;
        }

        // 新档本月赛事全部开放；读档时由 DevContestSave 覆盖本月进度。
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new ContestState
            {
                ContestHandle = handle,
                Phase = ContestPhase.Open,
                LastMonthIndex = monthIndex,
                EnteredTick = 0,
                Score = 0,
                Quality = 0,
                PrizeGold = 0,
                Rank = 0,
                RivalCount = 0,
                Won = false,
            });
            _contestStateIds[handle] = entity;
        }
    }

    private bool IsLandPurchased(int handle) =>
        _landStateIds.TryGetValue(handle, out int entity)
        && _world.TryGet(new EntityId(entity), out LandParcelState state)
        && state.Purchased;

    private bool IsObstacleCleared(int handle) =>
        _obstacleStateIds.TryGetValue(handle, out int entity)
        && _world.TryGet(new EntityId(entity), out ObstacleState state)
        && state.Cleared;

    private void SetLandPurchased(int handle)
    {
        if (_landStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, new LandParcelState { LandHandle = handle, Purchased = true });
        }
    }

    private void SetObstacleCleared(int handle)
    {
        if (_obstacleStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, new ObstacleState { LandHandle = handle, Cleared = true });
        }
    }

    private void AddTile(int x, int y, TileKind kind, bool blocked)
    {
        int id = _world.Create();
        _world.Add(id, new Tile { Kind = kind, Blocked = blocked });
        _world.Add(id, new GridPosition { X = x, Y = y });
    }

    private void BuildBuildings()
    {
        // 右侧三排：x 是占地左上角，y 是占地顶行；具体占地见 DevContent.BuildBuildings。
        (string Id, int X, int Y)[] layout = _content.IsStress
            ? StressBuildingLayout
            : new[]
            {
                ("house_a", 11, 1),
                ("house_b", 16, 1),
                ("granary", 24, 1),
                ("coop", 11, 10),
                ("barn", 15, 10),
                ("shop", 22, 10),
                ("warehouse", 11, 19),
                ("workshop", 16, 19),
            };

        foreach ((string id, int x, int y) in layout)
        {
            if (!_content.Buildings.TryGetHandle(id, out int handle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new Building { BuildingHandle = handle });
            _world.Add(entity, new GridPosition { X = x, Y = y });
        }

        // 加工作业不再在开局自动循环：由建筑面板的「开工」通过 StartFactoryJob 创建，
        // 这样进度条、原料扣除与完工事件都能从一条真实命令链观察。
    }

    private void BuildAnimals()
    {
        // 普通档畜栏在左下草地 x=1..5 / y=22..26，围栏由表现层按动物包围盒绘制。
        // 压测档 20 只动物全部放在顶部 3 行，验证动物节点的池化规模。
        (string Id, int X, int Y)[] layout = _content.IsStress
            ? StressAnimalLayout
            : new[]
            {
                ("chicken", 2, 23),
                ("chicken", 3, 23),
                ("chicken", 4, 23),
                ("cow", 2, 25),
                ("cow", 4, 25),
            };

        foreach ((string id, int x, int y) in layout)
        {
            if (!_content.Animals.TryGet(id, out AnimalDef def, out int handle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new Animal
            {
                AnimalHandle = handle,
                // 开局只给一次产出额度：约 600 tick 后动物进入饥饿态，面板与喂食命令可观察。
                FeedCycles = 1,
                MatureTick = _tick,
                NextProduceTick = _tick + def.ProduceTicks,
            });
            _world.Add(entity, new GridPosition { X = x, Y = y });
        }
    }

    /// <summary>每条图鉴内容一个实体，键 = 内容表句柄；新档全部未发现。</summary>
    private void BuildBibles()
    {
        _bibleIds.Clear();
        for (int handle = 0; handle < _content.Bibles.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new BibleEntry
            {
                BibleHandle = handle,
                Discovered = false,
                Count = 0,
            });
            _bibleIds.Add(entity);
        }
    }

    /// <summary>每个采集点内容一条实体，键 = 内容表句柄；开局按 MaxUnits 满次数。</summary>
    private void BuildGatherNodes()
    {
        for (int handle = 0; handle < _content.GatheringNodes.Count; handle++)
        {
            GatheringNodeDef definition = _content.GatheringNodes[handle];
            int entity = _world.Create();
            _world.Add(entity, new GatherNode
            {
                NodeHandle = handle,
                Remaining = Math.Max(0, definition.MaxUnits),
                RegrowTick = 0,
            });
        }
    }

    private void BuildInventory()
    {
        if (_content.EmptyLists)
        {
            return;
        }

        // 鸡蛋给 2 级品质：评鉴的品质加成与「高品质优先」取货在 smoke 里可观察；
        // 其余摞保持 0 级，避免影响组合/加工的品质透传断言。
        (string Id, int Units, int Quality)[] stock =
        {
            ("carrot", 12, 0),
            ("corn", 8, 0),
            ("pumpkin", 3, 0),
            ("tomato", 6, 0),
            ("egg", 4, 2),
            ("milk", 2, 0),
            ("flour", 1, 0),
        };

        foreach ((string id, int units, int quality) in stock)
        {
            if (!_content.Crops.TryGetHandle(id, out int cropHandle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = units,
                Quality = quality,
                PriceBonus = 0,
            });
            _barn[id] = units;
            _barnSlotIds[id] = entity;
        }

        // 道具库存：每条 ItemDef 按 Have 建 ItemStack 实体；Have == 0 的条目不建空摞。
        _itemUnits.Clear();
        _itemStackIds.Clear();
        for (int handle = 0; handle < _content.Items.Count; handle++)
        {
            ItemDef item = _content.Items[handle];
            if (item.Have <= 0)
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new ItemStack { ItemHandle = handle, Units = item.Have });
            _itemUnits[handle] = item.Have;
            _itemStackIds[handle] = entity;
        }
    }
}
