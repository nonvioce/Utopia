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

    /// <summary>
    /// 把 dev 存档套到当前实例上。先校验内容引用，再清空可变实体并重建；
    /// 返回 <see cref="SaveError.None"/> 表示成功。调用方负责把异常挡在工厂外。
    /// </summary>
    internal SaveError ApplySave(DevSaveBody body, long realNowUnixMs, out string message)
    {
        message = string.Empty;
        SaveError validation = ValidateSaveBody(body, out message);
        if (validation != SaveError.None)
        {
            return validation;
        }

        _tick = body.Tick;
        _seq = body.Seq;
        _logSeq = 0;
        _gold = body.Gold;
        _speed = body.Speed > 0 ? body.Speed : 1;
        _nextVisitorIndex = body.NextVisitorIndex;
        _nextVisitorSpawnTick = body.NextVisitorSpawnTick;
        _paused = false;
        _lastUpdateMs = realNowUnixMs;
        _pendingMs = 0;

        DestroyAll<Tile>();
        DestroyAll<Building>();
        DestroyAll<Animal>();
        DestroyAll<BarnSlot>();
        DestroyAll<ItemStack>();
        DestroyAll<FactoryJob>();
        DestroyAll<Worker>();
        DestroyAll<Visitor>();
        DestroyAll<SkillGrant>();
        DestroyAll<SkillOffer>();
        DestroyAll<BibleEntry>();
        DestroyAll<EventLogEntry>();
        DestroyAll<LandParcelState>();
        DestroyAll<ObstacleState>();
        DestroyAll<GatherNode>();
        DestroyAll<Vehicle>();
        DestroyAll<LicenseState>();
        DestroyAll<ResearchState>();
        DestroyAll<PlaceState>();
        DestroyAll<InvestmentState>();
        DestroyAll<TourState>();
        DestroyAll<ContestState>();
        DestroyAll<StoryState>();
        DestroyAll<DeliveryOrder>();

        _barn.Clear();
        _barnSlotIds.Clear();
        _itemUnits.Clear();
        _itemStackIds.Clear();
        _jobs.Clear();
        _workers.Clear();
        _visitors.Clear();
        _skillOfferIds.Clear();
        _grantOrder.Clear();
        _grantedTicks.Clear();
        _bibleIds.Clear();
        _licenseStateIds.Clear();
        _researchStateIds.Clear();
        _placeStateIds.Clear();
        _investmentStateIds.Clear();
        _tourStateIds.Clear();
        _contestStateIds.Clear();
        _storyStateIds.Clear();

        // 订单单例：旧档缺 Delivery 字段时恢复为「没有订单」，等下一个日边界再补单。
        _deliveryId = _world.Create();
        var deliveryOrder = new DeliveryOrder
        {
            CustomerHandle = -1,
            DayIndex = -1,
            Phase = DeliveryPhase.None,
            Required = 0,
            PaidGold = 0,
        };
        if (body.Delivery is not null
            && _content.Customers.TryGetHandle(body.Delivery.CustomerId, out int deliveryCustomer))
        {
            deliveryOrder.CustomerHandle = deliveryCustomer;
            deliveryOrder.DayIndex = body.Delivery.DayIndex;
            deliveryOrder.Phase = (DeliveryPhase)body.Delivery.Phase;
            deliveryOrder.Required = Math.Max(0, body.Delivery.Required);
            deliveryOrder.PaidGold = Math.Max(0, body.Delivery.PaidGold);
        }

        _world.Add(_deliveryId, deliveryOrder);

        BuildBibles();
        // 土地状态先重建，再按存档恢复；已购土地要在恢复 Plots 之前回到 _plotIdByCell。
        BuildLandStates();
        BuildProgressStates();
        foreach (string licenseId in body.Licenses ?? new List<string>())
        {
            if (_content.Licenses.TryGetHandle(licenseId, out int licenseHandle)
                && _licenseStateIds.TryGetValue(licenseHandle, out int licenseEntity))
            {
                _world.Set(licenseEntity, new LicenseState
                {
                    LicenseHandle = licenseHandle,
                    Unlocked = true,
                });
            }
        }

        foreach (string researchId in body.Research ?? new List<string>())
        {
            if (_content.Research.TryGetHandle(researchId, out int researchHandle)
                && _researchStateIds.TryGetValue(researchHandle, out int researchEntity))
            {
                _world.Set(researchEntity, new ResearchState
                {
                    ResearchHandle = researchHandle,
                    Unlocked = true,
                });
            }
        }

        foreach (string placeId in body.Places ?? new List<string>())
        {
            if (_content.Places.TryGetHandle(placeId, out int placeHandle)
                && _placeStateIds.TryGetValue(placeHandle, out int placeEntity))
            {
                _world.Set(placeEntity, new PlaceState
                {
                    PlaceHandle = placeHandle,
                    Phase = PlacePhase.Opened,
                });
            }
        }

        foreach (DevInvestmentSave save in body.Investments ?? new List<DevInvestmentSave>())
        {
            if (save.Shares <= 0
                || !_content.Investments.TryGetHandle(save.Id, out int investmentHandle)
                || !_investmentStateIds.TryGetValue(investmentHandle, out int investmentEntity))
            {
                continue;
            }

            _world.Set(investmentEntity, new InvestmentState
            {
                InvestmentHandle = investmentHandle,
                Invested = true,
                ExecCount = save.Shares,
                LastPaidMonth = save.LastPaidMonth,
            });
        }

        foreach (DevTourSave save in body.Tours ?? new List<DevTourSave>())
        {
            if (!_content.Tours.TryGetHandle(save.Id, out int tourHandle)
                || !_tourStateIds.TryGetValue(tourHandle, out int tourEntity))
            {
                continue;
            }

            _world.Set(tourEntity, new TourState
            {
                TourHandle = tourHandle,
                Phase = save.Phase == (int)TourPhase.Finished
                    ? TourPhase.Finished
                    : TourPhase.Found,
                ExecNum = Math.Max(0, save.ExecNum),
                BestScore = Math.Max(0, save.BestScore),
                LastExecMonth = save.LastExecMonth,
            });
        }

        foreach (DevContestSave save in body.Contests ?? new List<DevContestSave>())
        {
            if (!_content.Contests.TryGetHandle(save.Id, out int contestHandle)
                || !_contestStateIds.TryGetValue(contestHandle, out int contestEntity))
            {
                continue;
            }

            _world.Set(contestEntity, new ContestState
            {
                ContestHandle = contestHandle,
                Phase = save.Phase is >= (int)ContestPhase.Open and <= (int)ContestPhase.Judged
                    ? (ContestPhase)save.Phase
                    : ContestPhase.Open,
                LastMonthIndex = save.LastMonthIndex,
                EnteredTick = Math.Max(0, save.EnteredTick),
                Score = Math.Max(0, save.Score),
                Quality = Math.Max(0, save.Quality),
                PrizeGold = Math.Max(0, save.PrizeGold),
                Rank = Math.Max(0, save.Rank),
                RivalCount = Math.Max(0, save.RivalCount),
                Won = save.Won,
            });
        }

        foreach (DevStorySave save in body.Stories ?? new List<DevStorySave>())
        {
            if (!_content.Stories.TryGetHandle(save.Id, out int storyHandle))
            {
                continue;
            }

            int nodeIndex = Math.Max(0, Math.Min(save.NodeIndex, _content.Stories[storyHandle].Nodes.Count));
            int storyEntity = _world.Create();
            _world.Add(storyEntity, new StoryState
            {
                StoryHandle = storyHandle,
                Resolved = save.Resolved,
                NodeIndex = nodeIndex,
                ChoiceIndex = Math.Max(-1, save.ChoiceIndex),
            });
            _storyStateIds[storyHandle] = storyEntity;
        }

        // 旧档没有 Stories 字段：按当前月份补上已到期的剧情，不重播上架事件。
        ActivateDueStories(announce: false);

        foreach (DevBibleSave save in body.Bibles ?? new List<DevBibleSave>())
        {
            if (save.Count <= 0 || !_content.Bibles.TryGetHandle(save.Id, out int bibleHandle))
            {
                continue;
            }

            var entity = new EntityId(_bibleIds[bibleHandle]);
            _world.Set(entity, new BibleEntry
            {
                BibleHandle = bibleHandle,
                Discovered = true,
                Count = save.Count,
            });
        }

        InitializeRequests();
        foreach (DevRequestSave save in body.Requests)
        {
            if (!_content.Requests.TryGetHandle(save.Id, out int requestHandle))
            {
                continue;
            }

            RequestRuntime runtime = _requests[requestHandle];
            runtime.Phase = (RequestPhase)save.Phase;
            runtime.AcceptedTick = save.AcceptedTick;
            runtime.DeadlineTick = save.DeadlineTick;
            runtime.Delivered.Clear();
            for (int i = 0; i < save.Requirements.Count; i++)
            {
                DevRequestRequirementSave requirement = save.Requirements[i];
                if (_content.Crops.TryGetHandle(requirement.CropId, out int cropHandle))
                {
                    runtime.Delivered[cropHandle] = requirement.Delivered;
                }
            }
        }

        // 技能：先恢复商店状态与已拥有技能，再按槽位重建货架。
        long skillRefreshCount = body.SkillShop is not null ? body.SkillShop.RefreshCount : 0;
        long skillNextRefresh = body.SkillShop is not null
            ? body.SkillShop.NextRefreshTick
            : Math.Max(1, _content.SkillShop.RefreshTicks);
        SetSkillShopState(skillRefreshCount, skillNextRefresh);
        foreach (DevSkillSave save in body.Skills)
        {
            if (!_content.Skills.TryGetHandle(save.Id, out int handle)
                || _grantedTicks.ContainsKey(handle))
            {
                continue;
            }

            _grantedTicks[handle] = save.AcquiredTick;
            _grantOrder.Add(handle);
            int grant = _world.Create();
            _world.Add(grant, new SkillGrant
            {
                SkillHandle = handle,
                AcquiredTick = save.AcquiredTick,
            });
        }

        int skillSlots = Math.Max(1, _content.SkillShop.SlotCount);
        var savedOffers = new DevSkillOfferSave[skillSlots];
        foreach (DevSkillOfferSave save in body.SkillOffers)
        {
            if (save.Slot >= 0 && save.Slot < skillSlots)
            {
                savedOffers[save.Slot] = save;
            }
        }

        for (int slot = 0; slot < skillSlots; slot++)
        {
            DevSkillOfferSave saved = savedOffers[slot];
            int handle = -1;
            long price = 0;
            bool sold = false;
            if (saved is not null)
            {
                if (!string.IsNullOrEmpty(saved.SkillId))
                {
                    _content.Skills.TryGetHandle(saved.SkillId, out handle);
                }

                price = saved.Price;
                sold = saved.Sold;
            }

            int entity = _world.Create();
            _world.Add(entity, new SkillOffer
            {
                Slot = slot,
                SkillHandle = handle,
                Price = price,
                Sold = sold,
            });
            _skillOfferIds.Add(entity);
        }

        // 已购土地先补回 Soil 实体，后面按 Plots 覆盖作物/肥力时才能找到格子。
        foreach (DevLandSave land in body.Lands ?? new List<DevLandSave>())
        {
            if (!_content.LandParcels.TryGetHandle(land.Id, out int handle))
            {
                continue;
            }

            LandParcelDef definition = _content.LandParcels[handle];
            if (land.Purchased)
            {
                if (TryGetPlotSlot(definition, out PlotSlotDef slot)
                    && !_plotIdByCell.ContainsKey((slot.X, slot.Y)))
                {
                    CreatePlotAt(slot.X, slot.Y, definition.LargeBlockPercent);
                }

                SetLandPurchased(handle);
            }

            if (land.ObstacleCleared)
            {
                SetObstacleCleared(handle);
            }
        }

        // 地块实体保持稳定 id：先全部回到空地，再按存档覆盖。
        for (int i = 0; i < _plotIds.Count; i++)
        {
            int plotId = _plotIds[i];
            _world.Remove<Crop>(plotId);
            _world.Set(plotId, new Soil
            {
                Fallowed = false,
                FertilityBp = 10000,
                LargeBlockPercent = 0,
                TilledTick = 0,
            });
        }

        foreach (DevPlotSave plot in body.Plots)
        {
            int plotId = _plotIdByCell[(plot.X, plot.Y)];
            _world.Set(plotId, new Soil
            {
                Fallowed = plot.Fallowed,
                FertilityBp = plot.FertilityBp,
                LargeBlockPercent = plot.LargeBlockPercent,
                TilledTick = plot.TilledTick,
            });

            int planCrop = -1;
            if (plot.PlanEnabled)
            {
                _content.Crops.TryGetHandle(plot.PlanCropId, out planCrop);
            }

            bool planValid = plot.PlanEnabled && planCrop >= 0;
            if (planValid || plot.PreferredWorkerIndex >= 0)
            {
                _world.Set(plotId, new PlotPlan
                {
                    CropHandle = planValid ? planCrop : -1,
                    Enabled = planValid,
                    PreferredWorker = EntityId.None,
                });
            }

            if (plot.Crop is null)
            {
                continue;
            }

            _content.Crops.TryGetHandle(plot.Crop.CropId, out int cropHandle);
            _world.Add(plotId, new Crop
            {
                CropHandle = cropHandle,
                PlantedTick = plot.Crop.PlantedTick,
                Stage = plot.Crop.Stage,
                StageProgress = plot.Crop.StageProgress,
                Mature = plot.Crop.Mature,
                Harvests = plot.Crop.Harvests,
                Water = plot.Crop.Water,
                DryTicks = plot.Crop.DryTicks,
                FloodTicks = plot.Crop.FloodTicks,
                WateredFromTick = plot.Crop.WateredFromTick,
                WateredUntilTick = plot.Crop.WateredUntilTick,
                BonusPrice = plot.Crop.BonusPrice,
                BonusPriceAge = plot.Crop.BonusPriceAge,
                BonusQuantity = plot.Crop.BonusQuantity,
                BonusQuantityAge = plot.Crop.BonusQuantityAge,
            });
        }

        foreach (DevTileSave tile in body.Tiles)
        {
            int entity = _world.Create();
            _world.Add(entity, new Tile { Kind = (TileKind)tile.Kind, Blocked = tile.Blocked });
            _world.Add(entity, new GridPosition { X = tile.X, Y = tile.Y });
        }

        foreach (DevBuildingSave building in body.Buildings)
        {
            _content.Buildings.TryGetHandle(building.BuildingId, out int handle);
            int entity = _world.Create();
            _world.Add(entity, new Building { BuildingHandle = handle });
            _world.Add(entity, new GridPosition { X = building.X, Y = building.Y });
        }

        foreach (DevAnimalSave animal in body.Animals)
        {
            _content.Animals.TryGetHandle(animal.AnimalId, out int handle);
            int entity = _world.Create();
            _world.Add(entity, new Animal
            {
                AnimalHandle = handle,
                FeedCycles = animal.FeedCycles,
                MatureTick = animal.MatureTick,
                NextProduceTick = animal.NextProduceTick,
            });
            _world.Add(entity, new GridPosition { X = animal.X, Y = animal.Y });
        }

        foreach (DevBarnSave slot in body.Barn)
        {
            _content.Crops.TryGetHandle(slot.CropId, out int cropHandle);
            int entity = _world.Create();
            _world.Add(entity, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = slot.Units,
                Quality = slot.Quality,
                PriceBonus = slot.PriceBonus,
            });
            _barn[slot.CropId] = slot.Units;
            _barnSlotIds[slot.CropId] = entity;
        }

        // 旧档缺 Items 字段时按空列表处理；新档按 id 重建 ItemStack 实体。
        foreach (DevItemSave item in body.Items ?? new List<DevItemSave>())
        {
            if (!_content.Items.TryGetHandle(item.Id, out int itemHandle))
            {
                continue;
            }

            SetItemUnits(itemHandle, item.Units);
        }

        foreach (DevJobSave job in body.Jobs)
        {
            _content.FactoryRecipes.TryGetHandle(job.RecipeId, out int recipeHandle);
            int entity = _world.Create();
            _world.Add(entity, new GridPosition { X = job.X, Y = job.Y });
            _world.Add(entity, new FactoryJob
            {
                RecipeHandle = recipeHandle,
                StartTick = job.StartTick,
                EndTick = job.EndTick,
                Done = job.Done,
                Quality = job.Quality,
            });
            _jobs.Add(new EntityId(entity));
        }

        // 采集点先按内容表重建满次数，再用存档覆盖；旧档缺字段时保持满次数。
        BuildGatherNodes();
        foreach (DevGatherNodeSave save in body.Gathering ?? new List<DevGatherNodeSave>())
        {
            if (!_content.GatheringNodes.TryGetHandle(save.NodeId, out int nodeHandle)
                || !_world.TryFind<GatherNode>(nodeHandle, out EntityId nodeEntity))
            {
                continue;
            }

            _world.Set(nodeEntity, new GatherNode
            {
                NodeHandle = nodeHandle,
                Remaining = Math.Max(0, save.Remaining),
                RegrowTick = save.RegrowTick,
            });
        }

        foreach (DevVehicleSave save in body.Vehicles ?? new List<DevVehicleSave>())
        {
            if (!_content.Vehicles.TryGetHandle(save.VehicleId, out int vehicleHandle))
            {
                continue;
            }

            int cargoHandle = -1;
            if (!string.IsNullOrEmpty(save.CargoCropId))
            {
                _content.Crops.TryGetHandle(save.CargoCropId, out cargoHandle);
            }

            int entity = _world.Create();
            _world.Add(entity, new Vehicle
            {
                VehicleHandle = vehicleHandle,
                Level = Math.Max(1, save.Level),
                Phase = (VehiclePhase)save.Phase,
                GridX = save.GridX,
                GridY = save.GridY,
                HomeX = save.HomeX,
                HomeY = save.HomeY,
                TargetX = save.TargetX,
                TargetY = save.TargetY,
                CargoCropHandle = cargoHandle,
                CargoUnits = save.CargoUnits,
                CargoQuality = save.CargoQuality,
                CargoPriceBonus = save.CargoPriceBonus,
                MoveCreditBp = save.MoveCreditBp,
            });
        }

        foreach (DevWorkerSave worker in body.Workers)
        {
            EntityId plot = EntityId.None;
            if (worker.PlotX.HasValue && worker.PlotY.HasValue)
            {
                plot = new EntityId(_plotIdByCell[(worker.PlotX.Value, worker.PlotY.Value)]);
            }

            int entity = _world.Create();
            _world.Add(entity, new Worker
            {
                WorkerHandle = worker.WorkerHandle,
                Power = worker.Power,
                Brain = worker.Brain,
                Satisfaction = worker.Satisfaction,
                Stamina = worker.Stamina,
                StaminaMax = worker.StaminaMax,
                Activity = (WorkerActivity)worker.Activity,
                Plot = plot,
                Task = (WorkKind)worker.Task,
                WorkDone = worker.WorkDone,
                WorkRequired = worker.WorkRequired,
                StaminaCounter = worker.StaminaCounter,
                GridX = worker.GridX,
                GridY = worker.GridY,
                LastLunchDay = worker.LastLunchDay,
                LunchHandle = worker.LunchHandle,
                EquipmentHandle = worker.EquipmentHandle,
                WorkBonusBp = worker.WorkBonusBp,
            });

            var agent = new WorkerAgent
            {
                Entity = new EntityId(entity),
                Path = ToPath(worker.Path),
                PathIndex = worker.PathIndex,
                TicksInPhase = worker.TicksInPhase,
                Phase = worker.Phase,
                NextMoveTick = (int)worker.NextMoveTick,
                LunchDay = worker.LunchDay,
                LastCell = new GridPoint(worker.LastCellX, worker.LastCellY),
            };
            _workers.Add(agent);
        }

        // 地块的指定工人按 Workers 列表下标存档；工人实体在本次读档里重建，这里再回填。
        for (int i = 0; i < body.Plots.Count; i++)
        {
            DevPlotSave savedPlot = body.Plots[i];
            if (savedPlot.PreferredWorkerIndex < 0 || savedPlot.PreferredWorkerIndex >= _workers.Count)
            {
                continue;
            }

            if (!_plotIdByCell.TryGetValue((savedPlot.X, savedPlot.Y), out int plotId))
            {
                continue;
            }

            var plotEntity = new EntityId(plotId);
            if (!_world.TryGet(plotEntity, out PlotPlan plan))
            {
                plan = default;
            }

            plan.PreferredWorker = _workers[savedPlot.PreferredWorkerIndex].Entity;
            _world.Set(plotEntity, plan);
        }

        foreach (DevVisitorSave visitor in body.Visitors)
        {
            int goodsHandle = -1;
            if (!string.IsNullOrEmpty(visitor.GoodsCropId))
            {
                _content.Crops.TryGetHandle(visitor.GoodsCropId, out goodsHandle);
            }

            int entity = _world.Create();
            _world.Add(entity, new Visitor
            {
                VisitorIndex = visitor.VisitorIndex,
                ArrivedTick = visitor.ArrivedTick,
                LeaveTick = visitor.LeaveTick,
                SpentGold = visitor.SpentGold,
                GoodsCropHandle = goodsHandle,
                GoodsUnits = visitor.GoodsUnits,
                GridX = visitor.GridX,
                GridY = visitor.GridY,
                QueueIndex = visitor.QueueIndex,
                Satisfaction = visitor.Satisfaction,
            });
            _world.Add(entity, new GridPosition { X = visitor.GridX, Y = visitor.GridY });

            _visitors.Add(new VisitorAgent
            {
                Entity = new EntityId(entity),
                Path = ToPath(visitor.Path),
                PathIndex = visitor.PathIndex,
                NextMoveTick = (int)visitor.NextMoveTick,
                LeaveTick = visitor.LeaveTick,
                Index = visitor.VisitorIndex,
            });
        }

        if (body.Weather is not null)
        {
            _content.Weathers.TryGetHandle(body.Weather.WeatherId, out _weatherHandle);
            int disasterHandle = -1;
            if (!string.IsNullOrEmpty(body.Weather.DisasterWeatherId))
            {
                _content.Weathers.TryGetHandle(body.Weather.DisasterWeatherId, out disasterHandle);
            }

            _world.Set(_weatherId, new WeatherState
            {
                LastWeekIndex = body.Weather.LastWeekIndex,
                WeatherHandle = _weatherHandle,
                DisasterHandle = disasterHandle,
                LastDisasterWeek = body.Weather.LastDisasterWeek,
                LastDisasterKills = body.Weather.LastDisasterKills,
            });
        }

        // 事件日志：按 Seq 升序恢复，超过上限只保留最新 MaxLogEntries 条。
        body.Logs ??= new List<DevLogSave>();
        body.Logs.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        _logSeq = body.NextLogSeq;
        foreach (DevLogSave save in body.Logs.Skip(Math.Max(0, body.Logs.Count - MaxLogEntries)))
        {
            _world.Add(_world.Create(), new EventLogEntry
            {
                LogHandle = save.LogHandle,
                DayIndex = save.DayIndex,
                Seq = save.Seq,
                Value = save.Value,
            });
            _logSeq = Math.Max(_logSeq, save.Seq);
        }

        _world.Set(_walletId, new Wallet { Gold = _gold });
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });

        // 新实例构造时产生的首帧事件不属于存档，读档后从干净队列开始。
        _events.Clear();
        return SaveError.None;
    }
}
