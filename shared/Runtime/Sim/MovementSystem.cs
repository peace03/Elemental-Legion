using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>군단 중심 충돌과 개별 유닛의 진형 이동·건물 우회를 처리한다.</summary>
    internal static class MovementSystem
    {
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
                        squad.Units.Sort(CompareSlots);
                        AssignSlots(world, squad);
                        squad.FormationDirty = false;
                    }
                    Vector2 right = new Vector2(squad.Heading.Y, -squad.Heading.X);
                    bool canPursue = squad.Order == SquadOrderKind.Hold && player.RecallSquad != squad.Id;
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
                        else if (unit.CatchingUp || Vector2.DistanceSquared(unit.Position, squad.Position) >= catchUpDistanceSquared)
                        {
                            // 진형 안의 원소는 그대로 두고, 복귀를 시작하면 기본 이동 한 번으로 슬롯에 닿을 때까지 속도를 유지한다.
                            float remaining = unit.CatchingUp ? playerStepSquared : slotSpacingSquared;
                            unit.CatchingUp = Vector2.DistanceSquared(unit.Position, destination) > remaining;
                            if (unit.CatchingUp) unit.MoveStep = playerCatchUpStep;
                        }
                        MoveTowards(world, unit, destination);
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
                MoveTowards(world, unit, player.Squads[unit.DestinationSquadId - 1].Position);
            }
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
            foreach (UnitState unit in units)
            {
                if (unit.Captain) { unit.Separation = Vector2.Zero; continue; }
                if (unit.Separation == Vector2.Zero) continue;
                Vector2 destination = StepTowards(unit.MoveStart, unit.Position + unit.Separation, unit.MoveStep);
                if (unit.SquadId == 4 && !unit.IsReinforcing) destination = SquadSystem.ClampGuardPosition(world, player, destination);
                Vector2 separated = MovePoint(world, unit.MoveStart, destination, out BuildingState obstacle);
                // 자리에 도착하기 전에는 건물 앞에서 간격 보정으로 확보한 진행을 되돌리지 않는다.
                if ((obstacle == null && unit.Detour == null) ||
                    (!unit.IsReinforcing && Vector2.DistanceSquared(unit.MoveStart, unit.Home) <= Square(unit.MoveStep)) ||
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

        /// <summary>
        /// 대장을 뺀 원소를 격자 진형에 놓는다. 대장이 서는 중심 칸(원점에 가장 가까운 칸)은 비운다.
        /// </summary>
        private static void AssignSlots(WorldState world, SquadState squad)
        {
            int count = 0;
            foreach (UnitState unit in squad.Units) if (!unit.Captain) count++;
            int cells = count + 1;
            int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(cells)));
            int rows = (cells + columns - 1) / columns;
            int center = 0;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < cells; i++)
            {
                float length = CellSlot(i, cells, columns, rows).LengthSquared();
                if (length < nearest) { nearest = length; center = i; }
            }
            // 열 수가 짝수면 가장 가까운 칸도 원점에서 반 칸 벗어나므로, 대장 칸이 원점에 오도록 격자 전체를 옮긴다.
            Vector2 origin = CellSlot(center, cells, columns, rows);
            int index = 0;
            foreach (UnitState unit in squad.Units)
            {
                if (unit.Captain) { unit.Slot = Vector2.Zero; continue; }
                int cell = index < center ? index : index + 1;
                unit.Slot = (CellSlot(cell, cells, columns, rows) - origin) * world.Rules.SlotSpacing;
                index++;
            }
        }

        private static Vector2 CellSlot(int index, int count, int columns, int rows)
        {
            int row = index / columns;
            int rowWidth = Math.Min(columns, count - row * columns);
            return new Vector2(index % columns - (rowWidth - 1) * 0.5f, (rows - 1) * 0.5f - row);
        }

        private static int CompareSlots(UnitState left, UnitState right)
        {
            int role = ((int)left.Role).CompareTo((int)right.Role);
            return role != 0 ? role : left.Id.CompareTo(right.Id);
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
