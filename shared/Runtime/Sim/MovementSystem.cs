using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>군단 중심 충돌과 개별 유닛의 진형 이동·건물 우회를 처리한다.</summary>
    internal static class MovementSystem
    {
        // 건물에 막힌 원소의 우회 경로(경유점) 계산 한도와 유지 시간이다. 경로 탐색은 막힌 원소만,
        // 틱당 정해진 수까지 하고, 찾은 경유점은 잠시 유지해 매 틱 다시 찾지 않는다(성능, 2026-12-11 피드백).
        internal const int UnitRoutesPerTick = 8;
        // 원소 우회 경로가 살펴보는 범위: 시작·목표 선분에서 이만큼(m) 안의 건물만 쓴다.
        private const float RouteMargin = 8;
        internal const int GuideTicks = 20;
        // 경로 탐색이 경유점을 못 찾은 원소(목표가 건물 안·길 없음)는 이 틱 수 동안 다시 찾지 않는다.
        // 분대가 움직이면 목표 칸도 움직여 실패가 곧 풀리므로 짧게 둔다(0.2초).
        internal const int RouteRetryTicks = 4;
        // 경로 요청을 원소 ID 순으로 정렬한다(할당 없는 고정 비교자).
        private static readonly Comparison<(UnitState Unit, Vector2 Goal)> ByUnitId = (left, right) => left.Unit.Id.CompareTo(right.Unit.Id);
        internal static void MoveLegions(WorldState world)
        {
            float baseDistance = world.Rules.LegionSpeed * (float)world.Rules.DeltaTime;
            foreach (PlayerState player in world.Players)
            {
                // 양성소에서 산 공용 이동속도는 이 플레이어의 모든 분대 중심(수비대 포함)에 적용한다.
                float distance = baseDistance * world.Rules.MoveSpeedMultiplier(player.MoveSpeedRank);
                foreach (SquadState squad in player.Squads)
                {
                    if (player.GhostEndTick != 0) continue;
                    if (player.RecallSquad == squad.Id) continue;
                    PlayerState observer = SquadSystem.JoinedCount(world, player, squad.Id) == 0 ? player : null;
                    if (observer != null)
                    {
                        Vector2 center = BuildingNavigation.ResolveCenter(world, squad.Position, observer,
                            squad.Id == 4 ? world.Rules.GarrisonRadius : 0);
                        if (center != squad.Position)
                        {
                            squad.Position = center; squad.MovementRevision++;
                            if (squad.Order == SquadOrderKind.Hold) squad.Destination = center;
                        }
                    }
                    if (squad.Order == SquadOrderKind.MoveTo)
                    {
                        Vector2 start = squad.Position;
                        bool guard = squad.Id == 4;
                        Vector2 waypoint = BuildingNavigation.Next(world, start, squad.Destination,
                            player.BasePosition, guard ? world.Rules.GarrisonRadius : 0, out Vector2 following, observer);
                        Vector2 offset = waypoint - start;
                        Vector2 destination = StepTowards(start, waypoint, distance);
                        bool crossesCorner = destination == waypoint && following != waypoint;
                        Vector2 next = crossesCorner
                            ? StepTowards(waypoint, following, Math.Max(0, distance - offset.Length()))
                            : destination;
                        if (guard) next = SquadSystem.ClampGuardPosition(world, player, next);
                        Vector2 position = MovePoint(world, start, next, out BuildingState obstacle, observer);
                        // 틱 사이의 직선이 건물에 걸리면 첫 경유점까지만 이동한다.
                        if (crossesCorner && obstacle != null)
                        {
                            if (guard) destination = SquadSystem.ClampGuardPosition(world, player, destination);
                            position = MovePoint(world, start, destination, observer);
                        }
                        else if (crossesCorner) offset = position - start;
                        squad.Direction = offset == Vector2.Zero ? Vector2.Zero : Vector2.Normalize(offset);
                        squad.Position = position;
                        if (squad.Position == squad.Destination)
                        {
                            // 경유점이 남았으면 다음 틱부터 멈추지 않고 이어 간다.
                            if (squad.Waypoints.Count > 0) { squad.Destination = squad.Waypoints[0]; squad.Waypoints.RemoveAt(0); }
                            else { squad.Order = SquadOrderKind.Hold; squad.Direction = Vector2.Zero; }
                        }
                        else if (position == start && squad.Waypoints.Count > 0)
                        {
                            // 건물 안처럼 도달할 수 없는 점은 단일 이동과 같이 표면에서 더 나아가지 못한다.
                            // 한 틱 동안 전혀 진전이 없으면 그 점을 건너뛰고 다음 경유점으로 간다(마지막 점은 단일 이동처럼 둔다).
                            squad.Destination = squad.Waypoints[0]; squad.Waypoints.RemoveAt(0);
                        }
                    }
                    else
                    {
                        Vector2 destination = squad.Position + squad.Direction * distance;
                        if (squad.Id == 4) destination = SquadSystem.ClampGuardPosition(world, player, destination);
                        squad.Position = MovePoint(world, squad.Position, destination, observer);
                    }
                    if (squad.Direction != Vector2.Zero) squad.Heading = squad.Direction;
                }
            }
        }

        /// <summary>틱 후반에 첫 수비대가 생겨도 저장 전에 실제 중심의 건물 충돌 조건을 맞춘다.</summary>
        internal static void ResolveGuardCenters(WorldState world)
        {
            foreach (PlayerState player in world.Players)
            {
                if (SquadSystem.JoinedCount(world, player, 4) == 0) continue;
                SquadState squad = player.Squads[3];
                for (int index = 0; index < world.ObstacleCount; index++)
                {
                    BuildingState building = world.ObstacleAt(index);
                    if (!building.BlocksMovement || Vector2.DistanceSquared(squad.Position, building.Position) >= Square(building.Radius)) continue;
                    Vector2 center = BuildingNavigation.ResolveCenter(world, squad.Position, player, world.Rules.GarrisonRadius, observedOnly: false);
                    if (center != squad.Position)
                    {
                        squad.Position = center; squad.MovementRevision++;
                        if (squad.Order == SquadOrderKind.Hold) squad.Destination = center;
                    }
                    break;
                }
            }
        }

        internal static void MoveUnits(WorldState world)
        {
            float deltaTime = (float)world.Rules.DeltaTime;
            float step = world.Rules.LegionSpeed * deltaTime;
            float catchUpStep = world.Rules.LegionSpeed * world.Rules.CatchUpSpeedMultiplier * deltaTime;
            float rallyStep = world.Rules.LegionSpeed * world.Rules.RallySpeedMultiplier * deltaTime;
            float neutralStep = step * world.Rules.NeutralMoveSpeedMultiplier;
            float neutralLeashSquared = Square(world.Rules.NeutralLeashRadius);
            float catchUpDistanceSquared = Square(world.Rules.CatchUpDistance);
            float slotSpacingSquared = Square(world.Rules.SlotSpacing);
            float stepSquared = Square(step);
            float followResponse = world.Rules.FollowResponse * deltaTime;
            world.RouteRequests.Clear();
            foreach (PlayerState player in world.Players)
            {
                foreach (SquadState squad in player.Squads) squad.Units.Clear();
                player.OwnedUnits.Clear();
            }
            foreach (UnitState unit in world.Units)
            {
                if (unit.OwnerId < 0 || unit.Health <= 0) continue;
                unit.MoveStart = unit.Position;
                PlayerState player = world.PlayerById[unit.OwnerId];
                unit.MoveStep = step * world.Rules.MoveSpeedMultiplier(player.MoveSpeedRank);
                player.OwnedUnits.Add(unit);
                if (!unit.IsReinforcing && unit.SquadId >= 1 && unit.SquadId <= 4) player.Squads[unit.SquadId - 1].Units.Add(unit);
            }
            foreach (PlayerState player in world.Players)
            {
                if (player.GhostEndTick != 0) continue;
                // 소유 유닛의 기본·복귀 걸음에 공용 이동속도를 곱한다. 중립 걸음은 기본 속도를 유지한다.
                float speed = world.Rules.MoveSpeedMultiplier(player.MoveSpeedRank);
                float playerStep = step * speed, playerCatchUpStep = catchUpStep * speed, playerStepSquared = stepSquared * speed * speed;
                foreach (SquadState squad in player.Squads)
                {
                    if (squad.FormationDirty)
                    {
                        FormationPlanner.Assign(world, squad, player.Formation);
                        squad.FormationDirty = false;
                    }
                    Vector2 right = new Vector2(squad.Heading.Y, -squad.Heading.X);
                    bool canPursue = squad.Order == SquadOrderKind.Hold && player.RecallSquad != squad.Id;
                    // 분대가 움직이는 동안에는 원소가 분대 속도보다 느려지지 않고, 멈추면 자리 근처에서 천천히 멈춘다.
                    bool squadMoving = squad.Direction != Vector2.Zero;
                    float followFloor = squadMoving ? playerStep : playerStep * world.Rules.FollowSettleMinimum;
                    float followCap = playerStep * world.Rules.FollowSpeedMultiplier;
                    float splitStep = playerStep * world.Rules.SplitSpeedMultiplier;
                    foreach (UnitState unit in squad.Units)
                    {
                        // 대장은 분대 중심에 고정된다(PinCaptains). 진형·추격·간격 보정에서 빠진다.
                        if (unit.Captain) { unit.Home = squad.Position; continue; }
                        if (unit.DashEndTick > world.Tick)
                        {
                            // 분열 돌진: 진형을 무시하고 지정 방향으로 빠르게 달린다. 마지막 돌진 틱의 위치가 교전 기준점이다.
                            unit.CatchingUp = false;
                            unit.MoveStep = splitStep;
                            MoveTowards(world, unit, ClampToMap(world, unit.Position + unit.DashDirection * splitStep));
                            unit.Home = unit.Position;
                            if (world.Tick + 1 >= unit.DashEndTick) unit.EngageAnchor = unit.Position;
                            continue;
                        }
                        if (unit.EngageEndTick > world.Tick)
                        {
                            // 분열 교전: 돌진 끝 지점을 기준으로 정해진 반경 안에서 적을 쫓는다.
                            unit.CatchingUp = false;
                            unit.Home = unit.EngageAnchor;
                            Vector2 engageDestination = unit.EngageAnchor;
                            UnitState engageTarget = unit.Target;
                            float engageReach = world.Rules.SplitEngageLeash + world.Rules.Elements[unit.Element].Range;
                            if (engageTarget != null && engageTarget.Health > 0 && engageTarget.OwnerId != unit.OwnerId &&
                                Vector2.DistanceSquared(unit.EngageAnchor, engageTarget.Position) <= Square(engageReach))
                            {
                                Vector2 offset = engageTarget.Position - unit.Position;
                                float length = offset.Length(), range = world.Rules.Elements[unit.Element].Range * unit.RangeMultiplier;
                                engageDestination = length > range ? unit.Position + offset / length * (length - range) : unit.Position;
                                Vector2 engageLeash = engageDestination - unit.EngageAnchor;
                                if (engageLeash.LengthSquared() > Square(world.Rules.SplitEngageLeash))
                                    engageDestination = unit.EngageAnchor + Vector2.Normalize(engageLeash) * world.Rules.SplitEngageLeash;
                            }
                            MoveTowards(world, unit, engageDestination);
                            continue;
                        }
                        Vector2 slot = squad.Position + right * unit.Slot.X + squad.Heading * unit.Slot.Y;
                        if (squad.Id == 4) slot = SquadSystem.ClampGuardPosition(world, player, slot);
                        unit.Home = ResolveSlot(world, squad.Position, slot);
                        Vector2 destination = unit.Home;
                        UnitState target = unit.Target;
                        // 이동 입력 중에는 대형을 따르고, 사거리 안 공격은 전투 단계에서 계속 처리한다.
                        bool pursuing = canPursue;
                        if (pursuing && target != null && target.Health > 0 && target.OwnerId != unit.OwnerId && Vector2.DistanceSquared(unit.Home, target.Position) <= Square(world.Rules.LeashDistance + world.Rules.Elements[unit.Element].Range))
                        {
                            Vector2 offset = target.Position - unit.Position;
                            float length = offset.Length(), range = world.Rules.Elements[unit.Element].Range * unit.RangeMultiplier;
                            if (length > range) destination = unit.Position + offset / length * (length - range);
                            else destination = unit.Position;
                        }
                        else if (pursuing && unit.BuildingTarget is BuildingState building && building.Health > 0 &&
                            SiegeSystem.InRange(unit.Home, building, world.Rules.LeashDistance + world.Rules.Elements[unit.Element].Range))
                        {
                            Vector2 offset = building.Position - unit.Position;
                            float length = offset.Length();
                            float range = world.Rules.Elements[unit.Element].Range * unit.RangeMultiplier;
                            float reach = building.Radius + range;
                            // 경계의 좌표 반올림에 걸리지 않도록 접근할 때 한 걸음 안쪽을 겨냥한다.
                            float approach = reach - Math.Min(playerStep, range * 0.5f);
                            destination = length > reach ? unit.Position + offset * ((length - approach) / length) : unit.Position;
                        }
                        else pursuing = false;

                        if (pursuing)
                        {
                            unit.CatchingUp = false;
                            Vector2 leash = destination - unit.Home;
                            if (leash.LengthSquared() > Square(world.Rules.LeashDistance)) destination = unit.Home + Vector2.Normalize(leash) * world.Rules.LeashDistance;
                        }
                        else
                        {
                            // 자리 추종(2026-12-11 피드백): 자리가 멀수록 빠르게(최대 분대 속도×배율) 다가가고 가까우면 늦춘다.
                            // 원소마다 속도와 흔들림 위상을 ID로 고정해 달리 하므로 딱딱한 배치 대신 무리처럼 움직인다.
                            // 흔들림은 이동 목표에만 더하고 추격·이탈 기준인 Home은 그대로 둔다.
                            if (squadMoving) destination += right * Sway(world, unit);
                            float factor = FollowFactor(world.Rules, unit);
                            // 이동 중에는 분대 걸음에 남은 거리 비례 걸음을 더해 처진 거리가 점점 줄어든다(정상 상태에서 자리와 일치).
                            float follow = (squadMoving ? playerStep : 0) + Vector2.Distance(unit.Position, destination) * followResponse * factor;
                            unit.MoveStep = Math.Min(followCap * factor, Math.Max(followFloor, follow));
                            if (unit.CatchingUp || Vector2.DistanceSquared(unit.Position, squad.Position) >= catchUpDistanceSquared)
                            {
                                // 멀리 떨어진 원소는 복귀를 시작하면 기본 이동 한 번으로 슬롯에 닿을 때까지 따라잡기 속도 이상을 유지한다.
                                float remaining = unit.CatchingUp ? playerStepSquared : slotSpacingSquared;
                                unit.CatchingUp = Vector2.DistanceSquared(unit.Position, destination) > remaining;
                                if (unit.CatchingUp) unit.MoveStep = Math.Max(unit.MoveStep, playerCatchUpStep);
                            }
                        }
                        MoveTowards(world, unit, pursuing ? destination : Route(world, unit, destination));
                    }
                }
            }
            foreach (UnitState unit in world.Units)
            {
                if (unit.Health <= 0) continue;
                if (unit.OwnerId < 0)
                {
                    if (unit.EcologyNeutral) MoveNeutral(world, unit, neutralStep, neutralLeashSquared);
                    continue;
                }
                if (!unit.IsReinforcing) continue;
                PlayerState player = world.PlayerById[unit.OwnerId];
                unit.Home = unit.Position;
                if (player.GhostEndTick != 0) continue;
                unit.MoveStep = rallyStep * world.Rules.MoveSpeedMultiplier(player.MoveSpeedRank);
                MoveTowards(world, unit, Route(world, unit, player.Squads[unit.DestinationSquadId - 1].Position));
            }
            ServeRoutes(world);
            foreach (PlayerState player in world.Players)
                if (player.GhostEndTick == 0)
                {
                    SeparateAllies(world, player);
                    CaptainSystem.PinCaptains(world, player);
                    foreach (UnitState unit in player.OwnedUnits)
                    {
                        if (unit.SquadId != 4 || unit.IsReinforcing) continue;
                        Vector2 offset = unit.Position - player.BasePosition;
                        if (offset.LengthSquared() > Square(world.Rules.GarrisonRadius))
                            unit.Position = MovePoint(world, unit.MoveStart, SquadSystem.ClampGuardPosition(world, player, unit.Position));
                    }
                }
        }

        /// <summary>
        /// 분대를 따라가는 원소의 이번 틱 이동 목표다. 직선이 건물에 막혀 있으면(직전 틱에 건물에 걸림) 건물 둘레를 잇는
        /// 경로 탐색(<see cref="BuildingNavigation.NextNearby"/>)을 요청한다. 요청은 이동이 끝난 뒤 <see cref="ServeRoutes"/>가
        /// 나눠 처리하고, 찾은 경유점은 다음 틱부터 따른다(이번 틱은 기존 접선 우회). 좁은 틈도 경로에 들어가므로 벽을 따라
        /// 엉뚱한 쪽으로 미끄러지지 않고 틈을 지나 분대를 따라온다. 경유점은 닿거나 목표가 바로 보이거나
        /// <see cref="GuideTicks"/>가 지나면 버린다. 탐색은 막혔고 목표가 슬롯 간격보다 먼 원소만 요청하며,
        /// 경유점을 못 찾은 원소는 <see cref="RouteRetryTicks"/> 동안 다시 요청하지 않는다.
        /// </summary>
        private static Vector2 Route(WorldState world, UnitState unit, Vector2 destination)
        {
            float step = unit.MoveStep;
            if (unit.HasGuide(world.Tick))
            {
                bool reached = Vector2.DistanceSquared(unit.Position, unit.Guide) <= Square(step);
                if (!reached && !Blocked(world, unit.Position, destination)) { unit.GuideUntilTick = 0; return destination; }
                if (!reached) return unit.Guide;
                unit.GuideUntilTick = 0;
                unit.Detour = null;
                // 경유점에 닿았으면 이번 틱은 경유점 위에 정확히 서고 다음 경유점을 요청한다.
                // 목표 쪽 직선은 아직 건물에 막혀 있으므로 경유점에서 벗어나면 같은 경유점이 다시 나온다.
                if (Vector2.DistanceSquared(unit.Position, destination) > Square(world.Rules.SlotSpacing))
                    world.RouteRequests.Add((unit, destination));
                return unit.Guide;
            }
            if (unit.Detour == null || unit.RouteDeferred(world.Tick)) return destination;
            if (Vector2.DistanceSquared(unit.Position, destination) <= Square(world.Rules.SlotSpacing)) return destination;
            world.RouteRequests.Add((unit, destination));
            return destination;
        }

        /// <summary>
        /// 이번 틱의 경로 요청을 처리한다. 직선이 열려 있으면 예산을 쓰지 않고, 실제로 탐색할 때만 틱당
        /// <see cref="UnitRoutesPerTick"/>번까지 쓴다. 요청은 원소 ID 순으로 놓고 시작 위치를 틱마다 돌려(결정적 순환),
        /// 순회 순서가 앞선 플레이어·분대의 원소가 다른 원소의 탐색을 계속 막지 않게 한다. 경유점을 못 찾은 원소는
        /// 잠시 다시 요청하지 않는다(저장·승계 포함).
        /// </summary>
        internal static void ServeRoutes(WorldState world)
        {
            var requests = world.RouteRequests;
            int count = requests.Count;
            if (count == 0) return;
            if (count > 1) requests.Sort(ByUnitId);
            int start = (int)(world.Tick * UnitRoutesPerTick % count);
            int budget = UnitRoutesPerTick;
            for (int offset = 0; offset < count && budget > 0; offset++)
            {
                (UnitState unit, Vector2 goal) = requests[(start + offset) % count];
                bool guard = unit.SquadId == 4 && !unit.IsReinforcing;
                PlayerState owner = world.PlayerById[unit.OwnerId];
                float guardRadius = guard ? world.Rules.GarrisonRadius : 0;
                BuildingNavigation.NearbyRoute need = BuildingNavigation.PrepareNearby(world, world.NavigationObstacles, unit.Position, goal,
                    RouteMargin, owner.BasePosition, guardRadius);
                if (need == BuildingNavigation.NearbyRoute.Clear) continue;
                Vector2 waypoint = goal;
                if (need == BuildingNavigation.NearbyRoute.Search)
                {
                    budget--;
                    waypoint = BuildingNavigation.NextNearby(world, world.NavigationObstacles, unit.Position, goal, owner.BasePosition, guardRadius);
                }
                unit.GuideRevision = unit.MovementRevision;
                unit.GuideKey = unit.RouteKey;
                // 목표가 건물 안이면 목표가, 길이 없으면 출발점이 그대로 돌아온다. 둘 다 잠시 다시 찾지 않는다.
                if (waypoint == goal || waypoint == unit.Position)
                {
                    unit.GuideUntilTick = 0;
                    unit.RouteRetryTick = world.Tick + RouteRetryTicks;
                    continue;
                }
                unit.Guide = waypoint;
                unit.GuideUntilTick = world.Tick + GuideTicks;
                unit.RouteRetryTick = 0;
                unit.Detour = null;
            }
            requests.Clear();
        }

        private static bool Blocked(WorldState world, Vector2 start, Vector2 end)
        {
            Vector2 delta = end - start;
            if (delta == Vector2.Zero) return false;
            for (int index = 0; index < world.ObstacleCount; index++)
            {
                BuildingState building = world.ObstacleAt(index);
                if (building.BlocksMovement && CircleCollision.Limit(start, delta, building.Position, building.Radius) < 1) return true;
            }
            return false;
        }

        /// <summary>원소마다 고정된 추종 속도 배율(1 ± 편차)이다. 같은 원소는 매 틱 같은 값이다.</summary>
        internal static float FollowFactor(GameRules rules, UnitState unit)
            => 1 + rules.FollowSpeedVariance * (2 * Noise(unit.Id, 0x9E3779B9u) - 1);

        /// <summary>
        /// 분대 이동 중 원소의 좌우 흔들림(m, 오른쪽이 +)이다. 원소마다 주기(기본 주기의 0.85~1.15배)와 위상이 다르다.
        /// 서버·클라이언트 런타임이 달라도 같은 값이 나오도록 삼각함수 대신 정수 틱과 곱셈만 쓰는 사인 근사를 쓴다.
        /// </summary>
        internal static float Sway(WorldState world, UnitState unit)
        {
            float amplitude = world.Rules.FollowSwayAmplitude;
            if (amplitude <= 0) return 0;
            float period = world.Rules.FollowSwayPeriodSeconds * world.Rules.TickRate * (0.85f + 0.3f * Noise(unit.Id, 0x85EBCA6Bu));
            long periodTicks = Math.Max(2, (long)period);
            long phase = (long)(Noise(unit.Id, 0xC2B2AE35u) * periodTicks);
            float position = (float)((world.Tick + phase) % periodTicks) / periodTicks;
            // 사인 근사: 반 주기마다 포물선 16p(0.5 − p).
            float wave = position < 0.5f ? 16 * position * (0.5f - position) : -16 * (position - 0.5f) * (1 - position);
            return amplitude * wave;
        }

        /// <summary>원소 ID에서 0~1 값을 고르게 뽑는 정수 해시다.</summary>
        private static float Noise(int id, uint salt)
        {
            uint hash = unchecked((uint)id * 2654435761u ^ salt);
            hash ^= hash >> 15; hash = unchecked(hash * 2246822519u);
            hash ^= hash >> 13; hash = unchecked(hash * 3266489917u);
            hash ^= hash >> 16;
            return (hash & 0xFFFFFF) / 16777215f;
        }

        private static void MoveNeutral(WorldState world, UnitState unit, float step, float leashSquared)
        {
            UnitState target = unit.Target;
            if (!unit.NeutralReturning && (target == null || target.OwnerId < 0)) return;
            unit.MoveStep = step;
            if (!unit.NeutralReturning && RetainNeutralTarget(unit, leashSquared))
            {
                Vector2 offset = target.Position - unit.Position;
                float range = world.Rules.Elements[unit.Element].Range * unit.RangeMultiplier;
                if (offset.LengthSquared() <= Square(range)) return;

                float distance = offset.Length();
                float approach = range - Math.Min(step, range * 0.5f);
                Vector2 start = unit.Position;
                MoveTowards(world, unit, start + offset * ((distance - approach) / distance));
                if (Vector2.DistanceSquared(unit.Position, unit.Home) <= leashSquared) return;
                unit.Position = start;
            }

            unit.Target = null;
            Vector2 home = ResolveSlot(world, unit.Position, unit.Home);
            MoveTowards(world, unit, home);
            unit.NeutralReturning = unit.Position != home;
        }

        internal static bool RetainNeutralTarget(UnitState unit, float leashSquared)
            => unit.Target.Health > 0 && unit.Target.OwnerId >= 0 &&
                Vector2.DistanceSquared(unit.Home, unit.Target.Position) <= leashSquared;

        private static void SeparateAllies(WorldState world, PlayerState player)
        {
            var units = player.OwnedUnits;
            if (units.Count > 1) AccumulateSeparation(units, world.Rules.MinimumSeparation);
            // 간격 보정은 자리 추종이 멈추며 늦춘 걸음(follow.settleMinimum)이 아니라 적어도 기본 걸음으로 한다.
            // 그래야 정지한 분대에서 겹친 원소가 예전처럼 빨리 벌어진다.
            float baseStep = world.Rules.LegionSpeed * (float)world.Rules.DeltaTime * world.Rules.MoveSpeedMultiplier(player.MoveSpeedRank);
            foreach (UnitState unit in units)
            {
                if (unit.Captain) { unit.Separation = Vector2.Zero; continue; }
                if (unit.Separation == Vector2.Zero) continue;
                float separationStep = Math.Max(unit.MoveStep, baseStep);
                Vector2 destination = StepTowards(unit.MoveStart, unit.Position + unit.Separation, separationStep);
                if (unit.SquadId == 4 && !unit.IsReinforcing) destination = SquadSystem.ClampGuardPosition(world, player, destination);
                Vector2 separated = MovePoint(world, unit.MoveStart, destination, out BuildingState obstacle);
                // 자리에 도착하기 전에는 건물 앞에서 간격 보정으로 확보한 진행을 되돌리지 않는다.
                if ((obstacle == null && unit.Detour == null) ||
                    (!unit.IsReinforcing && Vector2.DistanceSquared(unit.MoveStart, unit.Home) <= Square(separationStep)) ||
                    Vector2.Dot(separated - unit.Position, unit.Position - unit.MoveStart) >= 0)
                    unit.Position = separated;
                unit.Separation = Vector2.Zero;
            }
        }

        /// <summary>고정된 대장에게서 비키는 보정이다. 간격 전체를 비키고, 자리가 대장 너머에 있으면 그쪽 옆으로 돈다.</summary>
        private static Vector2 AroundCaptain(UnitState unit, Vector2 away)
        {
            Vector2 push = away * 2;
            Vector2 toHome = unit.Home - unit.Position;
            if (Vector2.Dot(toHome, away) >= 0) return push;
            Vector2 side = Perpendicular(away);
            return push + (Vector2.Dot(side, toHome) >= 0 ? side : -side) * 2;
        }

        private static void AccumulateSeparation(List<UnitState> units, float distance)
        {
            int count = units.Count;
            float squared = Square(distance);
            var byX = ArrayPool<(float X, int Index)>.Shared.Rent(count);
            var indices = ArrayPool<int>.Shared.Rent(count * 2);
            try
            {
                for (int index = 0; index < count; index++) byX[index] = (units[index].Position.X, index);
                Array.Sort(byX, 0, count);
                for (int rank = 0; rank < count; rank++) indices[byX[rank].Index] = rank;
                for (int left = 0; left < count; left++)
                {
                    UnitState unit = units[left];
                    float x = unit.Position.X;
                    int rank = indices[left];
                    int start = rank;
                    while (start > 0 && x - byX[start - 1].X < distance) start--;
                    int end = rank + 1;
                    while (end < count && byX[end].X - x < distance) end++;

                    int nearby = 0;
                    for (int index = start; index < end; index++)
                    {
                        int right = byX[index].Index;
                        if (right > left && Vector2.DistanceSquared(unit.Position, units[right].Position) < squared)
                            indices[count + nearby++] = right;
                    }

                    // 좌표로 후보를 찾은 뒤에는 기존 유닛 순서로 보정값을 더한다.
                    if (nearby > 1) Array.Sort(indices, count, nearby);
                    for (int index = 0; index < nearby; index++)
                    {
                        UnitState other = units[indices[count + index]];
                        Vector2 offset = other.Position - unit.Position;
                        float length = MathF.Sqrt(offset.LengthSquared());
                        Vector2 previous = other.MoveStart - unit.MoveStart;
                        // 좌표가 같으면 직전 틱의 배치를 유지하고 완전히 겹친 경우 ID 순서로 벌린다.
                        Vector2 direction = length > 0 ? offset / length :
                            previous == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(previous);
                        Vector2 correction = direction * ((distance - length) * 0.5f);
                        // 마주 오는 유닛은 양쪽으로 비켜야 같은 선에서 계속 서로를 밀지 않는다.
                        if (Vector2.Dot(unit.Position - unit.MoveStart, direction) > 0 &&
                            Vector2.Dot(other.Position - other.MoveStart, direction) < 0)
                            correction += Perpendicular(correction);
                        // 대장은 분대 중심에 고정되어 밀리지 않으므로 상대 원소가 간격 전체를 비키고,
                        // 자기 자리 쪽으로 옆걸음해 대장을 돌아간다(정면에서 막혀 멈추지 않도록).
                        if (other.Captain) unit.Separation += AroundCaptain(unit, -correction);
                        else if (!unit.Captain) unit.Separation -= correction;
                        if (unit.Captain) other.Separation += AroundCaptain(other, correction);
                        else if (!other.Captain) other.Separation += correction;
                    }
                }
            }
            finally
            {
                ArrayPool<int>.Shared.Return(indices);
                ArrayPool<(float X, int Index)>.Shared.Return(byX);
            }
        }

        private static void MoveTowards(WorldState world, UnitState unit, Vector2 destination)
        {
            Vector2 start = unit.Position;
            destination = ClampToMap(world, destination);
            PlayerState guard = unit.SquadId == 4 && !unit.IsReinforcing && unit.OwnerId >= 0 ? world.PlayerById[unit.OwnerId] : null;
            if (guard != null) destination = SquadSystem.ClampGuardPosition(world, guard, destination);
            float step = unit.MoveStep;
            BuildingState obstacle = unit.Detour;
            Vector2 offset = destination - start;
            if (obstacle == null || obstacle.Health <= 0 || CircleCollision.Limit(start, offset, obstacle.Position, obstacle.Radius) == 1)
            {
                unit.Position = MovePoint(world, start, StepTowards(start, destination, step), out obstacle);
                unit.Detour = obstacle;
                if (obstacle == null) return;
                Vector2 radial = start - obstacle.Position;
                unit.DetourSide = Vector2.Dot(Perpendicular(radial), destination - obstacle.Position) >= 0 ? 1 : -1;
                return;
            }

            Vector2 normal = Vector2.Normalize(start - obstacle.Position);
            Vector2 tangent = Perpendicular(normal) * unit.DetourSide;
            // 한 틱 이동분만큼 벽에서 여유를 두면 접선 이동이 연속해서 원에 걸리지 않는다.
            Vector2 edge = obstacle.Position + normal * (obstacle.Radius + step);
            Vector2 next = MoveAlongObstacle(world, guard, start, edge, tangent, step, out BuildingState blocker);
            // 맞닿은 건물이 만드는 틈으로 들어가다가 갇히면 두 건물의 바깥쪽으로 돈다.
            bool closedGap = blocker != null && blocker != obstacle &&
                Vector2.DistanceSquared(obstacle.Position, blocker.Position) <= Square(obstacle.Radius + blocker.Radius) &&
                Vector2.Dot(blocker.Position - start, tangent) > 0;
            // 맵 경계나 이웃 건물이 선택한 쪽을 막으면 반대쪽을 검사한다.
            if (closedGap || Vector2.Dot(next - start, tangent) <= 0)
            {
                Vector2 reverse = MoveAlongObstacle(world, guard, start, edge, -tangent, step, out _);
                if (Vector2.Dot(reverse - start, tangent) < 0)
                {
                    next = reverse;
                    unit.DetourSide = -unit.DetourSide;
                }
            }
            unit.Position = next;
        }

        private static Vector2 MoveAlongObstacle(WorldState world, PlayerState guard, Vector2 start, Vector2 edge, Vector2 tangent, float step,
            out BuildingState blocker)
        {
            Vector2 next = MovePoint(world, start, StepTowards(start, edge + tangent * step, step), out blocker);
            if (guard != null) next = MovePoint(world, start, SquadSystem.ClampGuardPosition(world, guard, next));
            if (Vector2.Dot(next - start, tangent) > 0) return next;

            // 벽에서 벌어지면 이웃 건물에 걸리는 통로에서는 현재 위치의 접선으로 이동한다.
            Vector2 destination = start + tangent * step;
            if (guard != null) destination = SquadSystem.ClampGuardPosition(world, guard, destination);
            Vector2 slide = MovePoint(world, start, destination);
            return Vector2.Dot(slide - start, tangent) > 0 ? slide : next;
        }

        private static Vector2 ResolveSlot(WorldState world, Vector2 center, Vector2 slot)
        {
            if (slot == center) return slot;
            for (int index = 0; index < world.ObstacleCount; index++)
            {
                BuildingState building = world.ObstacleAt(index);
                if (building.BlocksMovement && Vector2.DistanceSquared(slot, building.Position) < Square(building.Radius))
                    return MovePoint(world, center, slot);
            }
            return slot;
        }

        private static Vector2 StepTowards(Vector2 start, Vector2 destination, float step)
        {
            Vector2 offset = destination - start;
            float distanceSquared = offset.LengthSquared();
            return distanceSquared > Square(step) ? start + offset * (step / MathF.Sqrt(distanceSquared)) : destination;
        }

        private static Vector2 MovePoint(WorldState world, Vector2 start, Vector2 destination, PlayerState observer = null)
            => MovePoint(world, start, destination, out _, observer);

        private static Vector2 MovePoint(WorldState world, Vector2 start, Vector2 destination, out BuildingState obstacle, PlayerState observer = null)
        {
            Vector2 delta = ClampToMap(world, destination) - start;
            obstacle = default;
            if (delta == Vector2.Zero) return start;
            float fraction = 1;
            for (int index = 0; index < world.ObstacleCount; index++)
            {
                BuildingState building = world.ObstacleAt(index);
                if (!BuildingNavigation.BlocksFor(building, observer)) continue;
                float limit = CircleCollision.Limit(start, delta, building.Position, building.Radius, fraction);
                if (limit >= fraction) continue;
                fraction = limit;
                obstacle = building;
            }
            return start + delta * fraction;
        }

        private static Vector2 ClampToMap(WorldState world, Vector2 position)
            => Vector2.Clamp(position, Vector2.Zero, new Vector2(world.Rules.MapSize));
        private static Vector2 Perpendicular(Vector2 vector) => new Vector2(-vector.Y, vector.X);
        private static float Square(float value) => value * value;
    }
}
