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

    public string Save() => DevSaveCodec.Write(BuildSaveBody());

    /// <summary>把当前世界编码成 dev 存档结构；正式模拟层交付后由他们自己实现 Save。</summary>
    internal DevSaveBody BuildSaveBody()
    {
        var body = new DevSaveBody
        {
            Tick = _tick,
            Seq = _seq,
            Gold = _gold,
            Speed = _speed,
            NextVisitorIndex = _nextVisitorIndex,
            NextVisitorSpawnTick = _nextVisitorSpawnTick,
        };

        if (_world.TryGet(new EntityId(_weatherId), out WeatherState weather))
        {
            body.Weather = new DevWeatherSave
            {
                LastWeekIndex = weather.LastWeekIndex,
                WeatherId = WeatherIdOf(weather.WeatherHandle),
                DisasterWeatherId = weather.DisasterHandle >= 0 ? WeatherIdOf(weather.DisasterHandle) : null,
                LastDisasterWeek = weather.LastDisasterWeek,
                LastDisasterKills = weather.LastDisasterKills,
            };
        }

        foreach (EntityId entity in _world.EntitiesWith<Tile, GridPosition>())
        {
            Tile tile = _world.Get<Tile>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            body.Tiles.Add(new DevTileSave
            {
                X = at.X,
                Y = at.Y,
                Kind = (int)tile.Kind,
                Blocked = tile.Blocked,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Building, GridPosition>())
        {
            Building building = _world.Get<Building>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            if (!_content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            body.Buildings.Add(new DevBuildingSave
            {
                BuildingId = _content.Buildings[building.BuildingHandle].Id,
                X = at.X,
                Y = at.Y,
            });
        }

        for (int handle = 0; handle < _content.LandParcels.Count; handle++)
        {
            body.Lands.Add(new DevLandSave
            {
                Id = _content.LandParcels[handle].Id,
                Purchased = IsLandPurchased(handle),
                ObstacleCleared = IsObstacleCleared(handle),
            });
        }

        foreach (int plotId in _plotIds)
        {
            var entity = new EntityId(plotId);
            if (!_world.TryGet(entity, out Soil soil) || !_world.TryGet(entity, out GridPosition at))
            {
                continue;
            }

            var plot = new DevPlotSave
            {
                X = at.X,
                Y = at.Y,
                Fallowed = soil.Fallowed,
                FertilityBp = soil.FertilityBp,
                LargeBlockPercent = soil.LargeBlockPercent,
                TilledTick = soil.TilledTick,
            };

            if (_world.TryGet(entity, out PlotPlan plan))
            {
                if (plan.Enabled && plan.CropHandle >= 0 && _content.Crops.Contains(plan.CropHandle))
                {
                    plot.PlanCropId = _content.Crops[plan.CropHandle].Id;
                    plot.PlanEnabled = true;
                }

                for (int i = 0; i < _workers.Count; i++)
                {
                    if (_workers[i].Entity == plan.PreferredWorker)
                    {
                        plot.PreferredWorkerIndex = i;
                        break;
                    }
                }
            }

            if (_world.TryGet(entity, out Crop crop))
            {
                plot.Crop = new DevCropSave
                {
                    CropId = CropIdOf(crop.CropHandle),
                    PlantedTick = crop.PlantedTick,
                    Stage = crop.Stage,
                    StageProgress = crop.StageProgress,
                    Mature = crop.Mature,
                    Harvests = crop.Harvests,
                    Water = crop.Water,
                    DryTicks = crop.DryTicks,
                    FloodTicks = crop.FloodTicks,
                    WateredFromTick = crop.WateredFromTick,
                    WateredUntilTick = crop.WateredUntilTick,
                    BonusPrice = crop.BonusPrice,
                    BonusPriceAge = crop.BonusPriceAge,
                    BonusQuantity = crop.BonusQuantity,
                    BonusQuantityAge = crop.BonusQuantityAge,
                };
            }

            body.Plots.Add(plot);
        }

        foreach (EntityId entity in _world.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = _world.Get<Animal>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            if (!_content.Animals.Contains(animal.AnimalHandle))
            {
                continue;
            }

            body.Animals.Add(new DevAnimalSave
            {
                AnimalId = _content.Animals[animal.AnimalHandle].Id,
                X = at.X,
                Y = at.Y,
                FeedCycles = animal.FeedCycles,
                MatureTick = animal.MatureTick,
                NextProduceTick = animal.NextProduceTick,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<BarnSlot>())
        {
            BarnSlot slot = _world.Get<BarnSlot>(entity);
            if (!_content.Crops.Contains(slot.CropHandle))
            {
                continue;
            }

            body.Barn.Add(new DevBarnSave
            {
                CropId = _content.Crops[slot.CropHandle].Id,
                Units = slot.Units,
                Quality = slot.Quality,
                PriceBonus = slot.PriceBonus,
            });
        }

        // 道具只写持有数 > 0 的条目；句柄按内容表顺序稳定，读档按 id 重建。
        for (int handle = 0; handle < _content.Items.Count; handle++)
        {
            if (!_itemUnits.TryGetValue(handle, out int units) || units <= 0)
            {
                continue;
            }

            body.Items.Add(new DevItemSave
            {
                Id = _content.Items[handle].Id,
                Units = units,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Worker>())
        {
            Worker worker = _world.Get<Worker>(entity);
            WorkerAgent agent = null;
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i].Entity == entity)
                {
                    agent = _workers[i];
                    break;
                }
            }

            if (agent is null)
            {
                continue;
            }

            var saved = new DevWorkerSave
            {
                WorkerHandle = worker.WorkerHandle,
                Power = worker.Power,
                Brain = worker.Brain,
                Satisfaction = worker.Satisfaction,
                Stamina = worker.Stamina,
                StaminaMax = worker.StaminaMax,
                Activity = (int)worker.Activity,
                Task = (int)worker.Task,
                WorkDone = worker.WorkDone,
                WorkRequired = worker.WorkRequired,
                StaminaCounter = worker.StaminaCounter,
                GridX = worker.GridX,
                GridY = worker.GridY,
                LastLunchDay = worker.LastLunchDay,
                LunchHandle = worker.LunchHandle,
                EquipmentHandle = worker.EquipmentHandle,
                WorkBonusBp = worker.WorkBonusBp,
                PathIndex = agent.PathIndex,
                TicksInPhase = agent.TicksInPhase,
                Phase = agent.Phase,
                NextMoveTick = agent.NextMoveTick,
                LunchDay = agent.LunchDay,
                LastCellX = agent.LastCell.X,
                LastCellY = agent.LastCell.Y,
            };

            if (worker.Plot != EntityId.None && _world.TryGet(worker.Plot, out GridPosition plotAt))
            {
                saved.PlotX = plotAt.X;
                saved.PlotY = plotAt.Y;
            }

            for (int i = 0; i < agent.Path.Length; i++)
            {
                saved.Path.Add(new DevCellSave(agent.Path[i].X, agent.Path[i].Y));
            }

            body.Workers.Add(saved);
        }

        for (int i = 0; i < _visitors.Count; i++)
        {
            VisitorAgent agent = _visitors[i];
            if (!_world.TryGet(agent.Entity, out Visitor visitor))
            {
                continue;
            }

            var saved = new DevVisitorSave
            {
                VisitorIndex = visitor.VisitorIndex,
                ArrivedTick = visitor.ArrivedTick,
                LeaveTick = visitor.LeaveTick,
                SpentGold = visitor.SpentGold,
                GoodsCropId = visitor.GoodsCropHandle >= 0 ? CropIdOf(visitor.GoodsCropHandle) : null,
                GoodsUnits = visitor.GoodsUnits,
                GridX = visitor.GridX,
                GridY = visitor.GridY,
                QueueIndex = visitor.QueueIndex,
                Satisfaction = visitor.Satisfaction,
                PathIndex = agent.PathIndex,
                NextMoveTick = agent.NextMoveTick,
            };

            for (int p = 0; p < agent.Path.Length; p++)
            {
                saved.Path.Add(new DevCellSave(agent.Path[p].X, agent.Path[p].Y));
            }

            body.Visitors.Add(saved);
        }

        for (int i = 0; i < _jobs.Count; i++)
        {
            EntityId jobEntity = _jobs[i];
            if (!_world.TryGet(jobEntity, out FactoryJob job) || !_world.TryGet(jobEntity, out GridPosition at)
                || !_content.FactoryRecipes.Contains(job.RecipeHandle))
            {
                continue;
            }

            body.Jobs.Add(new DevJobSave
            {
                RecipeId = _content.FactoryRecipes[job.RecipeHandle].Id,
                X = at.X,
                Y = at.Y,
                StartTick = job.StartTick,
                EndTick = job.EndTick,
                Done = job.Done,
                Quality = job.Quality,
            });
        }

        for (int handle = 0; handle < _content.GatheringNodes.Count; handle++)
        {
            if (!_world.TryFind<GatherNode>(handle, out EntityId nodeEntity)
                || !_world.TryGet(nodeEntity, out GatherNode node))
            {
                continue;
            }

            body.Gathering.Add(new DevGatherNodeSave
            {
                NodeId = _content.GatheringNodes[handle].Id,
                Remaining = node.Remaining,
                RegrowTick = node.RegrowTick,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Vehicle>())
        {
            Vehicle vehicle = _world.Get<Vehicle>(entity);
            if (!_content.Vehicles.Contains(vehicle.VehicleHandle))
            {
                continue;
            }

            body.Vehicles.Add(new DevVehicleSave
            {
                VehicleId = _content.Vehicles[vehicle.VehicleHandle].Id,
                Level = vehicle.Level,
                Phase = (int)vehicle.Phase,
                GridX = vehicle.GridX,
                GridY = vehicle.GridY,
                HomeX = vehicle.HomeX,
                HomeY = vehicle.HomeY,
                TargetX = vehicle.TargetX,
                TargetY = vehicle.TargetY,
                CargoCropId = vehicle.CargoCropHandle >= 0
                    ? CropIdOf(vehicle.CargoCropHandle)
                    : string.Empty,
                CargoUnits = vehicle.CargoUnits,
                CargoQuality = vehicle.CargoQuality,
                CargoPriceBonus = vehicle.CargoPriceBonus,
                MoveCreditBp = vehicle.MoveCreditBp,
            });
        }

        // 只存非初始阶段的委托：Available/Hidden 可由内容表与日历重新推导。
        for (int i = 0; i < _requests.Count; i++)
        {
            RequestRuntime runtime = _requests[i];
            if (runtime.Phase is RequestPhase.Available or RequestPhase.Hidden)
            {
                continue;
            }

            var saved = new DevRequestSave
            {
                Id = _content.Requests[i].Id,
                Phase = (int)runtime.Phase,
                AcceptedTick = runtime.AcceptedTick,
                DeadlineTick = runtime.DeadlineTick,
            };
            foreach (KeyValuePair<int, int> pair in runtime.Delivered)
            {
                if (_content.Crops.Contains(pair.Key))
                {
                    saved.Requirements.Add(new DevRequestRequirementSave
                    {
                        CropId = _content.Crops[pair.Key].Id,
                        Delivered = pair.Value,
                    });
                }
            }

            body.Requests.Add(saved);
        }

        for (int handle = 0; handle < _content.Licenses.Count; handle++)
        {
            if (IsLicenseStateUnlocked(handle))
            {
                body.Licenses.Add(_content.Licenses[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Research.Count; handle++)
        {
            if (IsResearchStateUnlocked(handle))
            {
                body.Research.Add(_content.Research[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Places.Count; handle++)
        {
            if (PlacePhaseOf(handle) == PlacePhase.Opened)
            {
                body.Places.Add(_content.Places[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Investments.Count; handle++)
        {
            int shares = InvestmentShares(handle);
            if (shares > 0)
            {
                body.Investments.Add(new DevInvestmentSave
                {
                    Id = _content.Investments[handle].Id,
                    Shares = shares,
                    LastPaidMonth = _investmentStateIds.TryGetValue(handle, out int entity)
                        && _world.TryGet(new EntityId(entity), out InvestmentState state)
                            ? state.LastPaidMonth
                            : -1,
                });
            }
        }

        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            TourState state = TourStateOf(handle);
            if (state.Phase == TourPhase.Unfound)
            {
                continue;
            }

            body.Tours.Add(new DevTourSave
            {
                Id = _content.Tours[handle].Id,
                Phase = (int)state.Phase,
                ExecNum = state.ExecNum,
                BestScore = state.BestScore,
                LastExecMonth = state.LastExecMonth,
            });
        }

        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            ContestState state = ContestStateOf(handle);
            body.Contests.Add(new DevContestSave
            {
                Id = _content.Contests[handle].Id,
                Phase = (int)state.Phase,
                LastMonthIndex = state.LastMonthIndex,
                EnteredTick = state.EnteredTick,
                Score = state.Score,
                Quality = state.Quality,
                PrizeGold = state.PrizeGold,
                Rank = state.Rank,
                RivalCount = state.RivalCount,
                Won = state.Won,
            });
        }

        for (int handle = 0; handle < _content.Stories.Count; handle++)
        {
            if (!_storyStateIds.TryGetValue(handle, out int storyEntity)
                || !_world.TryGet(new EntityId(storyEntity), out StoryState story))
            {
                continue;
            }

            body.Stories.Add(new DevStorySave
            {
                Id = _content.Stories[handle].Id,
                Resolved = story.Resolved,
                NodeIndex = story.NodeIndex,
                ChoiceIndex = story.ChoiceIndex,
            });
        }

        if (_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder delivery)
            && delivery.CustomerHandle >= 0
            && _content.Customers.Contains(delivery.CustomerHandle))
        {
            body.Delivery = new DevDeliverySave
            {
                CustomerId = _content.Customers[delivery.CustomerHandle].Id,
                DayIndex = delivery.DayIndex,
                Phase = (int)delivery.Phase,
                Required = delivery.Required,
                PaidGold = delivery.PaidGold,
            };
        }

        SkillShopState shop = ShopStateTyped;
        body.SkillShop = new DevSkillShopSave
        {
            NextRefreshTick = shop.NextRefreshTick,
            RefreshCount = shop.RefreshCount,
        };

        for (int i = 0; i < _grantOrder.Count; i++)
        {
            int handle = _grantOrder[i];
            if (_content.Skills.Contains(handle))
            {
                body.Skills.Add(new DevSkillSave
                {
                    Id = _content.Skills[handle].Id,
                    AcquiredTick = _grantedTicks.TryGetValue(handle, out long acquired) ? acquired : 0,
                });
            }
        }

        for (int slot = 0; slot < _skillOfferIds.Count; slot++)
        {
            SkillOffer offer = SkillOfferAt(slot);
            body.SkillOffers.Add(new DevSkillOfferSave
            {
                Slot = offer.Slot,
                SkillId = offer.SkillHandle >= 0 && _content.Skills.Contains(offer.SkillHandle)
                    ? _content.Skills[offer.SkillHandle].Id
                    : string.Empty,
                Price = offer.Price,
                Sold = offer.Sold,
            });
        }

        // 图鉴只写已发现条目；未发现条目读档时按内容表重建为 Count=0。
        foreach (int entity in _bibleIds)
        {
            if (!_world.TryGet(new EntityId(entity), out BibleEntry entry)
                || !entry.Discovered
                || !_content.Bibles.Contains(entry.BibleHandle))
            {
                continue;
            }

            body.Bibles.Add(new DevBibleSave
            {
                Id = _content.Bibles[entry.BibleHandle].Id,
                Count = entry.Count,
            });
        }

        // 事件日志：按 Seq 升序写出，读档后按同一顺序恢复。
        foreach (EntityId logEntity in _world.EntitiesWith<EventLogEntry>()
            .OrderBy(id => _world.Get<EventLogEntry>(id).Seq))
        {
            EventLogEntry entry = _world.Get<EventLogEntry>(logEntity);
            body.Logs.Add(new DevLogSave
            {
                LogHandle = entry.LogHandle,
                DayIndex = entry.DayIndex,
                Seq = entry.Seq,
                Value = entry.Value,
            });
        }

        body.NextLogSeq = _logSeq;
        return body;
    }
}
