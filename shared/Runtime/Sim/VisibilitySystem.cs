using System;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>원형 시야와 군단 카메라 시야를 합치고 허용된 값만 재사용 버퍼에 담는다.</summary>
    internal static class VisibilitySystem
    {
        internal static void Refresh(WorldState world)
        {
            world.Grid.Rebuild(world.Units);
            RefreshFromCurrentGrid(world);
        }

        /// <summary>유닛 목록과 위치로 만든 격자가 여전히 유효한 틱 끝에서 호출한다.</summary>
        internal static void RefreshFromCurrentGrid(WorldState world)
        {
            Span<int> joined = stackalloc int[world.Rules.MaxPlayers * 4];
            Span<int> reinforcing = stackalloc int[joined.Length];
            Span<ulong> observedOwners = stackalloc ulong[world.Rules.MaxPlayers];
            SquadSystem.CountMembers(world, joined, reinforcing);
            foreach (PlayerState player in world.Players) player.VisionSources.Clear();
            Vector2 unitMinimum = new Vector2(float.PositiveInfinity), unitMaximum = new Vector2(float.NegativeInfinity);
            foreach (UnitState unit in world.Units)
            {
                unit.VisibleTo = 0;
                if (!(unit.Health > 0)) continue;
                if (world.CameraVisibility)
                {
                    unitMinimum = Vector2.Min(unitMinimum, unit.Position);
                    unitMaximum = Vector2.Max(unitMaximum, unit.Position);
                }
                if (unit.OwnerId >= 0) world.PlayerById[unit.OwnerId].VisionSources.Add(unit.Position);
            }
            foreach (BuildingState building in world.Buildings)
                if (!building.IsUnderConstruction && !building.Abandoned) world.PlayerById[building.OwnerId].VisionSources.Add(building.Position);
            world.Standings.Clear();
            foreach (PlayerState player in world.Players)
                if (player.GhostEndTick == 0 && player.Id > 0)
                    world.Standings.Add(new PlayerStanding(player.Id,
                        world.Rules.PlayerScore(player.BuildingCount, player.BaseLevel, player.Population, player.BattleWins), player.Nickname, player.ColorId));
            world.Standings.Sort((left, right) =>
            {
                int byScore = right.Score.CompareTo(left.Score);
                return byScore == 0 ? left.PlayerId.CompareTo(right.PlayerId) : byScore;
            });
            ulong standingOwners = 0;
            foreach (PlayerStanding standing in world.Standings) standingOwners |= 1UL << world.PlayerById[standing.PlayerId].Slot;
            ulong cameraAudience = 0, activeSlots = 0;
            CameraSight? commonCamera = world.CameraVisibility
                ? new CameraSight(Vector2.Zero, new Vector2(world.Rules.MapSize), world.Rules.MapSize)
                : (CameraSight?)null;
            foreach (PlayerState player in world.Players)
            {
                int squadOffset = player.Slot * 4;
                ulong mask = 1UL << player.Slot;
                activeSlots |= mask;
                player.Vision.Begin();
                CameraSight? cameraSight = null;
                bool cameraCoversUnits = false;
                if (world.CameraVisibility && player.GhostEndTick == 0)
                {
                    var sight = new CameraSight(SquadSystem.FocusPosition(player, joined[squadOffset + player.FocusAnchor - 1]), world.Rules.CameraVisionHalfSize, world.Rules.MapSize);
                    cameraSight = sight;
                    commonCamera = commonCamera?.Intersect(sight);
                    // 카메라가 유닛 전체를 포함하면 원형 시야는 지형 공개에만 더하면 된다.
                    cameraCoversUnits = sight.Contains(unitMinimum) && sight.Contains(unitMaximum);
                    if (cameraCoversUnits) cameraAudience |= mask;
                    else world.Grid.MarkVisible(sight, mask);
                    player.Vision.Reveal(sight);
                }
                else commonCamera = null;
                foreach (Vector2 source in player.VisionSources)
                {
                    if (cameraSight.HasValue && cameraSight.Value.ContainsCircle(source, world.Rules.VisionRadius)) continue;
                    if (!cameraCoversUnits) world.Grid.MarkVisible(source, world.Rules.VisionRadius, mask);
                    player.Vision.Reveal(source, world.Rules.VisionRadius);
                }
                player.Vision.Commit();
                WorldView view = player.View;
                view.MapLayout = world.MapLayout;
                view.ConfigureObservation(world.Rules, player.VisionSources, cameraSight);
                view.Vision = player.Vision;
                view.PlayerId = player.Id; view.Tick = world.Tick; view.LegionPosition = player.LegionPosition;
                view.Direction = player.Direction; view.AppliedSequence = player.AppliedSequence;
                view.FocusAnchor = player.FocusAnchor;
                view.MoveSpeedRank = player.MoveSpeedRank;
                view.Roster = player.Roster; view.SplitUnlocked = player.SplitUnlocked; view.SplitArmed = player.SplitArmed;
                view.SplitReadyTick = player.SplitReadyTick;
                view.RecallSquad = player.RecallSquad; view.RecallEndTick = player.RecallEndTick;
                view.RecallReadyTick = player.RecallReadyTick; view.RecallArrivalSlots = player.RecallArrivalSlots;
                view.Evacuation = new EvacuationView(player.RaidWarningEndTick, player.SiegeEndTick,
                    player.EvacuationEndTick, player.EvacuationUsed);
                foreach (SquadState squad in player.Squads)
                {
                    int waypointStart = (squad.Id - 1) * (SquadView.MaxRoutePoints - 1);
                    squad.Waypoints.CopyTo(view.WaypointBuffer, waypointStart);
                    view.SquadBuffer[squad.Id - 1] = new SquadView(squad.Id, squad.Position, squad.Direction, squad.Heading, squad.Destination,
                        squad.Order, squad.AppliedSequence, joined[squadOffset + squad.Id - 1], reinforcing[squadOffset + squad.Id - 1],
                        TrainingSystem.ReservedFor(player, squad.Id), squad.MovementRevision, squad.LastCombatTick,
                        new ReadOnlyMemory<Vector2>(view.WaypointBuffer, waypointStart, squad.Waypoints.Count));
                }
                view.BasePosition = player.BasePosition; view.Population = player.Population; view.PopulationCap = player.PopulationCap;
                view.OwnBuildingCount = player.BuildingCount; view.BattleWins = player.BattleWins; view.Standings = world.StandingView;
                view.MainElement = player.MainElement; view.CoreBalance = player.Cores; view.IsTraining = player.TrainingCount > 0;
                view.Journey = player.Journey;
                view.ReservedPopulation = player.ReservedPopulation; view.BaseLevel = player.BaseLevel;
                view.NatureForge = player.NatureForge; view.EnergyForge = player.EnergyForge;
                view.TrainingQueueBuffer.Clear();
                view.TrainingLaneBuffer.Clear();
                foreach (TrainingLane lane in player.TrainingLanes)
                {
                    int forgeId = lane.Forge.Id;
                    view.TrainingLaneBuffer.Add(lane.Queue.Count == 0 ? TrainingLaneView.Idle(forgeId, lane.Group) :
                        new TrainingLaneView(forgeId, lane.Group, lane.Element, lane.Queue[0].TargetSquad, lane.StartTick, lane.EndTick, lane.Queue.Count - 1));
                    for (int index = 1; index < lane.Queue.Count; index++)
                    {
                        var order = lane.Queue[index];
                        view.TrainingQueueBuffer.Add(new TrainingOrderView(order.Id, order.Element, order.TargetSquad, forgeId));
                    }
                }
                view.TrainedCount=player.TrainedCount;view.ConvertedCount=player.ConvertedCount;view.GarrisonCount=0;
                view.RallyingCount = 0;
                Array.Clear(view.ElementBuffer,0,view.ElementBuffer.Length);
                view.CandidateBuffer.Clear(); view.UnitBuffer.Clear(); view.CoreBuffer.Clear(); view.EventBuffer.Clear();view.BuildingBuffer.Clear();view.AreaBuffer.Clear();
                observedOwners[player.Slot] = standingOwners;
                view.GarrisonArrivals = player.GarrisonArrivals;
                foreach(AreaState area in world.Areas)
                    if(area.Expires>world.Time&&view.CanSeePoint(area.Position))view.AreaBuffer.Add(new AreaView(area,world.Rules.TickRate));
                foreach (ConversionCandidateState candidate in world.Candidates)
                    if (view.CanSeePoint(candidate.Position))
                    {
                        RecoveryRole role = candidate.SecureOwner == player.Id ? RecoveryRole.Secure : candidate.PreviousOwner == player.Id && !candidate.RescuedOnce ? RecoveryRole.Rescue : RecoveryRole.Observer;
                        view.CandidateBuffer.Add(new ConversionCandidateView(candidate.Id, candidate.Element, candidate.Position, candidate.EndTick, role,
                            role == RecoveryRole.Secure ? candidate.SecureProgress : role == RecoveryRole.Rescue ? candidate.RescueProgress : 0));
                    }
                foreach (CoreState core in world.Cores)
                    if (view.CanSeePoint(core.Position)) view.CoreBuffer.Add(new CoreView(core,world.Rules.TickRate));
            }
            ObserveEvents(world, cameraAudience, activeSlots, commonCamera);
            world.PreviousObservedUnits.Clear();
            world.PreviousObservedBuildings.Clear();
            world.PreviousObservationSlots = activeSlots;
            ObserveUnits(world, observedOwners, cameraAudience);
            ObserveBuildings(world, observedOwners);
            foreach (PlayerState player in world.Players)
            {
                player.View.OwnerColorBuffer.Clear();
                foreach (PlayerState owner in world.Players)
                    if ((observedOwners[player.Slot] & (1UL << owner.Slot)) != 0)
                        player.View.OwnerColorBuffer.Add(new OwnerColorView(owner.Id, owner.ColorId));
            }
            world.Metrics.ReservedUnitSlots = world.ReservedUnitSlots;
            world.Metrics.Candidates = world.Candidates.Count;
            world.Metrics.Ghosts = world.GhostCount;
            world.Metrics.Tick = world.Tick; world.Metrics.DroppedCores = world.Cores.Count;
        }

        private static void ObserveUnits(WorldState world, Span<ulong> observedOwners, ulong cameraAudience)
        {
            int playerUnits = 0, neutralUnits = 0, ecologyUnits = 0;
            double time = world.Time;
            foreach (UnitState unit in world.Units)
            {
                if (!(unit.Health > 0)) continue;
                PlayerState owner = null;
                ulong ownerMask = 0;
                if (unit.OwnerId >= 0)
                {
                    playerUnits++;
                    owner = world.PlayerById[unit.OwnerId];
                    ownerMask = 1UL << owner.Slot;
                    owner.View.ElementBuffer[unit.Element]++;
                    if (unit.Garrison || unit.IsReinforcing)
                    {
                        owner.View.GarrisonCount++;
                        if (owner.Rallies(unit)) owner.View.RallyingCount++;
                    }
                }
                else
                {
                    neutralUnits++;
                    if (unit.EcologyNeutral) ecologyUnits++;
                }
                unit.VisibleTo |= cameraAudience;
                ulong audience = unit.VisibleTo | ownerMask;
                if (audience == 0) continue;
                world.PreviousObservedUnits.Add(unit.Id, audience);
                float maxHealth = unit.MaxHealth;
                ushort statusMask = UnitView.ReadStatusMask(unit, time);
                // 시전 여부만 공개한다. 종료 틱·목적지·귀환 슬롯은 소유자 상태에만 있다.
                bool casting = owner != null && owner.RecallSquad != 0 && unit.SquadId == owner.RecallSquad && !unit.IsReinforcing;
                var observation = new UnitView(unit, maxHealth, statusMask, quantumCasting: casting);
                foreach (PlayerState player in world.Players)
                {
                    if ((audience & (1UL << player.Slot)) == 0) continue;
                    bool privateFields = player == owner && (unit.DestinationSquadId != 0 || unit.IsSquadTransfer);
                    player.View.UnitBuffer.Add(privateFields ? new UnitView(unit, maxHealth, statusMask, own: true, quantumCasting: casting) : observation);
                    observedOwners[player.Slot] |= ownerMask;
                }
            }
            world.Metrics.PlayerUnits = playerUnits;
            world.Metrics.NeutralUnits = neutralUnits;
            world.Metrics.EcologyNeutralUnits = ecologyUnits;
        }

        private static void ObserveBuildings(WorldState world, Span<ulong> observedOwners)
        {
            foreach (BuildingState building in world.Buildings)
            {
                PlayerState owner = world.PlayerById[building.OwnerId];
                ulong ownerMask = 1UL << owner.Slot, audience = 0;
                // 철수 시전자는 원시핵이다. 시야 안의 원시핵에만 시전 여부를 붙이고 남은 시간은 보내지 않는다.
                bool evacuating = owner.EvacuationEndTick != 0 && building.Kind == BuildingKind.Base && EvacuationSystem.Relocates(building, owner);
                foreach (PlayerState player in world.Players)
                {
                    bool own = player == owner;
                    if (!own && !player.View.CanSeePoint(building.Position)) continue;
                    player.View.BuildingBuffer.Add(new BuildingView(building, owner.GhostEndTick, own, evacuating));
                    observedOwners[player.Slot] |= ownerMask;
                    audience |= 1UL << player.Slot;
                }
                world.PreviousObservedBuildings.Add(building.Id, audience);
            }
        }

        private static void ObserveEvents(WorldState world, ulong cameraAudience, ulong activeSlots, CameraSight? commonCamera)
        {
            foreach (SimEvent item in world.Events)
            {
                // 위치 없는 핵 획득(접촉 전향이 인구 상한에 막혀 핵으로 바뀐 경우)은 소유자에게만 수량을 알린다.
                if (item.Kind == SimEventKind.CorePickedUp && item.EntityId == 0)
                {
                    if (world.PlayerById.TryGetValue(item.OwnerId, out PlayerState receiver)) receiver.View.EventBuffer.Add(item);
                    continue;
                }
                if (item.Kind == SimEventKind.CoresProduced || item.Kind == SimEventKind.BaseUnderAttack)
                {
                    if (!world.PlayerById.TryGetValue(item.OwnerId, out PlayerState owner)) continue;
                    if (item.Kind == SimEventKind.BaseUnderAttack) owner.View.EventBuffer.Add(item);
                    else
                    {
                        int collector = world.BuildingById.TryGetValue(item.EntityId, out BuildingState building) &&
                            (building.OwnerId == owner.Id || owner.View.CanSeePoint(building.Position)) ? item.EntityId : 0;
                        owner.View.EventBuffer.Add(new SimEvent(item.Kind, owner.Id, 0, 0, Vector2.Zero, item.Amount,
                            entityId: collector, entityKind: ObservedEntityKind.Building));
                    }
                    continue;
                }
                ulong sourceAudience = EntityAudience(world, item.SourceId, item.SourceKind, cameraAudience);
                ulong targetAudience = EntityAudience(world, item.TargetId, item.TargetKind, cameraAudience);
                ulong sourcePrevious = item.HasSourcePosition && sourceAudience != activeSlots
                    ? PreviousAudience(world, item.SourceId, item.SourceKind) : 0;
                ulong targetPrevious = targetAudience != activeSlots ? PreviousAudience(world, item.TargetId, item.TargetKind) : 0;
                // 분열 해금은 본인에게만 알린다.
                bool command = item.Kind == SimEventKind.CommandRejected || item.Kind == SimEventKind.CommandApplied || item.Kind == SimEventKind.SplitUnlocked;
                // 소유자는 자기 상태로 같은 연출을 그리므로 양자 출발·도착 사건은 다른 관측자에게만 보낸다.
                bool quantum = item.Kind == SimEventKind.QuantumDeparted || item.Kind == SimEventKind.QuantumArrived;
                // 대장 사망·분열 발동은 본인에게 시야와 무관하게 알리고, 다른 관측자는 시야 안일 때만 본다.
                bool ownDelivery = command || item.Kind == SimEventKind.CorePickedUp || item.Kind == SimEventKind.Trained ||
                    item.Kind == SimEventKind.CaptainFallen || item.Kind == SimEventKind.SplitDash;
                bool identifiesOwner = item.Kind == SimEventKind.Converted || item.Kind == SimEventKind.Rescued || item.Kind == SimEventKind.Trained;
                bool victimElement = identifiesOwner || item.Kind == SimEventKind.Death || item.Kind == SimEventKind.Neutralized;
                bool commonPosition = commonCamera.HasValue && commonCamera.Value.Contains(item.Position);
                bool commonOrigin = item.HasSourcePosition && commonCamera.HasValue && commonCamera.Value.Contains(item.SourcePosition);
                bool samePosition = item.SourcePosition == item.Position;
                int lastExposure = -1;
                SimEvent observed = default;
                foreach (PlayerState player in world.Players)
                {
                    bool ownEvent = item.OwnerId == player.Id;
                    if (command && !ownEvent || quantum && ownEvent) continue;
                    WorldView view = player.View;
                    bool personal = ownEvent && ownDelivery;
                    if (!personal && !commonPosition && !view.CanSeePoint(item.Position)) continue;
                    ulong mask = 1UL << player.Slot;
                    bool sourceKnown = (sourceAudience & mask) != 0;
                    bool originKnown = item.HasSourcePosition && ((sourceAudience | sourcePrevious) & mask) != 0 &&
                        (commonOrigin || !personal && samePosition || view.CanSeePoint(item.SourcePosition));
                    sourceKnown |= originKnown;
                    bool targetKnown = (targetAudience & mask) != 0 || (targetPrevious & mask) != 0 &&
                        (!personal || commonPosition || view.CanSeePoint(item.Position));
                    bool ownerKnown = sourceKnown || ownEvent || targetKnown && identifiesOwner;
                    int exposure = (sourceKnown ? 1 : 0) | (targetKnown ? 2 : 0) | (originKnown ? 4 : 0) | (ownerKnown ? 8 : 0);
                    if (exposure != lastExposure)
                    {
                        int entityId = (item.EntityKind == ObservedEntityKind.Unit || item.EntityKind == ObservedEntityKind.Building) && !targetKnown ? 0 : item.EntityId;
                        observed = new SimEvent(item.Kind, ownerKnown ? item.OwnerId : -1,
                            sourceKnown ? item.SourceId : 0, targetKnown ? item.TargetId : 0, item.Position, item.Amount, item.Detail, item.Sequence,
                            (victimElement ? targetKnown : sourceKnown) ? item.Element : -1, originKnown ? item.SourcePosition : default, originKnown, entityId, item.EntityKind,
                            sourceKnown ? item.SourceKind : ObservedEntityKind.Unit, item.TargetKind);
                        lastExposure = exposure;
                    }
                    view.EventBuffer.Add(observed);
                }
            }
        }

        private static ulong EntityAudience(WorldState world, int id, ObservedEntityKind kind, ulong cameraAudience)
        {
            if (id == 0) return 0;
            if (kind != ObservedEntityKind.Building)
            {
                if (!world.UnitById.TryGetValue(id, out UnitState unit)) return 0;
                ulong visible = unit.VisibleTo | (unit.Health > 0 ? cameraAudience : 0);
                return unit.OwnerId >= 0 ? visible | (1UL << world.PlayerById[unit.OwnerId].Slot) : visible;
            }
            if (!world.BuildingById.TryGetValue(id, out BuildingState building)) return 0;
            ulong audience = 0;
            foreach (PlayerState player in world.Players)
                if (building.OwnerId == player.Id || player.View.CanSeePoint(building.Position)) audience |= 1UL << player.Slot;
            return audience;
        }

        private static ulong PreviousAudience(WorldState world, int id, ObservedEntityKind kind)
        {
            var observed = kind == ObservedEntityKind.Building ? world.PreviousObservedBuildings : world.PreviousObservedUnits;
            return id != 0 && observed.TryGetValue(id, out ulong audience) ? audience & world.PreviousObservationSlots : 0;
        }
    }

    /// <summary>서버 군단 중심에서 계산한 카메라의 지면 시야다.</summary>
    internal readonly struct CameraSight
    {
        internal readonly Vector2 Min, Max;

        internal CameraSight(Vector2 center, Vector2 halfSize, float mapSize)
        {
            Min = Vector2.Max(Vector2.Zero, center - halfSize);
            Max = Vector2.Min(new Vector2(mapSize), center + halfSize);
        }

        private CameraSight(Vector2 min, Vector2 max) { Min = min; Max = max; }

        internal CameraSight Intersect(CameraSight other) =>
            new CameraSight(Vector2.Max(Min, other.Min), Vector2.Min(Max, other.Max));

        internal bool Contains(Vector2 point) =>
            point.X >= Min.X && point.X <= Max.X && point.Y >= Min.Y && point.Y <= Max.Y;

        internal bool ContainsCircle(Vector2 center, float radius)
        {
            float left = center.X - Min.X, right = Max.X - center.X;
            float bottom = center.Y - Min.Y, top = Max.Y - center.Y;
            float squared = radius * radius;
            // 기존 원 판정과 같은 제곱 거리로 여유를 확인하고 접선·반올림 동률은 원래 순회를 유지한다.
            return left > 0 && right > 0 && bottom > 0 && top > 0 &&
                left * left > squared && right * right > squared && bottom * bottom > squared && top * top > squared;
        }
    }
}
