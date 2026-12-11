using System;
using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>서버가 목적지를 골라 살아 있는 기지와 수비대를 같은 틱에 옮긴다.</summary>
    internal static class EvacuationSystem
    {
        private const int DestinationAttempts = 512;

        internal static bool ValidIntent(WorldState world, SimCommand command) =>
            (command.Kind is CommandKind.Evacuate or CommandKind.CancelEvacuation) && world.Rules.EvacuationMinimumDistance > 0;

        internal static bool TrackHullHit(WorldState world, PlayerState player)
        {
            if (world.MapLayout == null) return false;
            long alarmEnd = world.Tick + world.Rules.DefenseAlarmRepeatTicks;
            if (player.RaidWarningEndTick == 0)
            {
                player.RaidWarningEndTick = world.Tick + world.Rules.SiegeWarningTicks;
                // 앞선 틱의 외곽 경보와 별도로 예고하되 같은 틱에는 한 번만 울린다.
                if (player.NextDefenseAlarmTick != alarmEnd) player.NextDefenseAlarmTick = 0;
            }
            player.SiegeEndTick = alarmEnd;
            return player.EvacuationEndTick == 0 && player.RaidWarningEndTick > world.Tick;
        }

        internal static CommandFailure Start(WorldState world, PlayerState player, SimCommand command)
        {
            if (player.EvacuationEndTick != 0 || player.RecallSquad != 0) return CommandFailure.Busy;
            if (!ValidIntent(world, command) || player.EvacuationUsed || player.BaseDestroyed || player.GhostEndTick != 0)
                return CommandFailure.NotUnlocked;

            player.EvacuationEndTick = world.Tick + world.Rules.EvacuationCastTicks;
            player.EvacuationSequence = command.Sequence;
            return CommandFailure.None;
        }

        internal static CommandFailure CancelRequestedCast(PlayerState player)
        {
            if (player.EvacuationEndTick == 0) return CommandFailure.Busy;
            ClearCast(player);
            return CommandFailure.None;
        }

        internal static void CompleteDue(WorldState world)
        {
            bool gridReady = false;
            foreach (PlayerState player in world.Players)
            {
                if (player.EvacuationEndTick == 0 || player.EvacuationEndTick > world.Tick) continue;
                if (!gridReady)
                {
                    world.Grid.Rebuild(world.Units);
                    gridReady = true;
                }
                if (player.BaseDestroyed || player.GhostEndTick != 0 || !TryRelocate(world, player))
                {
                    Cancel(world, player);
                    continue;
                }
                // 같은 틱에 이어지는 철수는 앞서 옮긴 수비대의 위치도 검사한다.
                gridReady = false;
            }
        }

        internal static void Cancel(WorldState world, PlayerState player)
        {
            if (player.EvacuationEndTick == 0) return;
            // 배치 불가 응답에는 점거한 상대와 원인을 담지 않는다.
            world.Events.Add(new SimEvent(SimEventKind.CommandRejected, player.Id, 0, 0, player.BasePosition,
                detail: (int)CommandFailure.InvalidPlacement, sequence: player.EvacuationSequence));
            ClearCast(player);
        }

        internal static bool Relocates(BuildingState building, PlayerState player) =>
            building.OwnerId == player.Id && building.Health > 0 && !building.Abandoned;

        internal static Vector2 Translate(Vector2 position, Vector2 origin, Vector2 destination) =>
            destination + (position - origin);

        private static bool TryRelocate(WorldState world, PlayerState player)
        {
            Vector2 origin = player.BasePosition;
            float spacing = world.Rules.MinimumSeparation;
            float unitRadius = spacing * 0.5f;
            var moving = new List<BuildingState>();
            var stationary = new List<BuildingState>();
            Vector2 minimum = Vector2.Zero, maximum = Vector2.Zero;
            bool livingCore = false;
            foreach (BuildingState building in world.Buildings)
            {
                if (building.Health <= 0) continue;
                if (Relocates(building, player))
                {
                    moving.Add(building);
                    Include(building.Position - origin, building.Radius, ref minimum, ref maximum);
                    livingCore |= building.Kind == BuildingKind.Base;
                }
                else stationary.Add(building);
            }
            if (!livingCore) return false;
            // 새 자리에서도 건설 범위 전체가 지도 안에 들어오게 한다. 가장자리에 붙으면 범위 일부가 지도 밖이라 지을 수 없다.
            Include(Vector2.Zero, world.Rules.BuildRadius, ref minimum, ref maximum);

            var layout = player.RecallArrivalSlots;
            foreach (Vector2 slot in layout) Include(slot - origin, unitRadius, ref minimum, ref maximum);
            float mapSize = world.Rules.MapSize;
            float grid = world.Rules.BuildGridSize;
            double firstX = -(double)minimum.X, firstY = -(double)minimum.Y;
            double lastX = (double)mapSize - maximum.X, lastY = (double)mapSize - maximum.Y;
            // 기지가 지도보다 크면 나누기와 정수 변환 전에 거절한다. 남은 좌표는 검증된 지도 격자 범위 안에 있다.
            if (!(firstX <= lastX && firstY <= lastY)) return false;
            int minX = (int)Math.Ceiling(firstX / grid);
            int minY = (int)Math.Ceiling(firstY / grid);
            int maxX = (int)Math.Floor(lastX / grid);
            int maxY = (int)Math.Floor(lastY / grid);
            if (minX > maxX || minY > maxY) return false;

            float distance = world.Rules.EvacuationMinimumDistance;
            float distanceSquared = distance * distance;
            var farthestOffset = new Vector2(Math.Max(Math.Abs(minX * grid - origin.X), Math.Abs(maxX * grid - origin.X)),
                Math.Max(Math.Abs(minY * grid - origin.Y), Math.Abs(maxY * grid - origin.Y)));
            if (farthestOffset.LengthSquared() < distanceSquared) return false;

            int guardCount = 0;
            foreach (UnitState unit in world.Units)
                if (unit.Health > 0 && IsGuard(unit, player)) guardCount++;
            var recallSlots = new Vector2[layout.Count];
            var guardSlots = new Vector2[guardCount];
            Vector2 corner = Vector2.Max(-minimum, maximum);
            float searchRadius = corner.Length() + spacing;

            // 저장되는 월드 난수로 맵 전역의 칸을 검사하며, 한 철수가 한 틱에 쓰는 탐색량을 제한한다.
            for (int attempt = 0; attempt < DestinationAttempts; attempt++)
            {
                var destination = new Vector2(world.Random.Next(minX, maxX + 1) * grid, world.Random.Next(minY, maxY + 1) * grid);
                if (Vector2.DistanceSquared(destination, origin) < distanceSquared) continue;
                world.Grid.Query(destination, searchRadius, world.Query);
                if (!FacilitiesFit(world, player, destination, moving, stationary, unitRadius)) continue;
                if (!TryPlaceArrivals(world, player, destination, recallSlots, guardSlots, unitRadius)) continue;
                Relocate(world, player, destination, moving, recallSlots, guardSlots);
                return true;
            }
            return false;
        }

        private static void Include(Vector2 offset, float radius, ref Vector2 minimum, ref Vector2 maximum)
        {
            var extent = new Vector2(radius);
            minimum = Vector2.Min(minimum, offset - extent);
            maximum = Vector2.Max(maximum, offset + extent);
        }

        private static bool FacilitiesFit(WorldState world, PlayerState player, Vector2 destination,
            List<BuildingState> moving, List<BuildingState> stationary, float unitRadius)
        {
            float mapSize = world.Rules.MapSize;
            foreach (BuildingState building in moving)
            {
                float radius = building.Radius;
                Vector2 center = Translate(building.Position, player.BasePosition, destination);
                if (center.X < radius || center.Y < radius || center.X > mapSize - radius || center.Y > mapSize - radius ||
                    world.MapLayout?.OverlapsObstacle(center, radius) == true || RecallSystem.Reserved(world, center, radius, player))
                    return false;
                foreach (BuildingState other in stationary)
                    if (Overlaps(center, other.Position, radius + other.Radius)) return false;
                foreach (UnitState unit in world.Query)
                    if (!IsGuard(unit, player) && Overlaps(center, unit.Position, radius + unitRadius)) return false;
            }
            return true;
        }

        private static bool TryPlaceArrivals(WorldState world, PlayerState player, Vector2 destination,
            Vector2[] recallSlots, Vector2[] guardSlots, float unitRadius)
        {
            float spacing = unitRadius * 2;
            for (int index = 0; index < recallSlots.Length; index++)
            {
                Vector2 slot = Translate(player.RecallArrivalSlots[index], player.BasePosition, destination);
                if (RecallSystem.Reserved(world, slot, unitRadius, player)) return false;
                foreach (UnitState unit in world.Query)
                    if (!IsGuard(unit, player) && Overlaps(slot, unit.Position, spacing)) return false;
                recallSlots[index] = slot;
            }
            RecallSystem.SortLayout(destination, recallSlots);
            if (!RecallSystem.ValidLayout(world, destination, recallSlots, player)) return false;

            float guardRadius = world.Rules.GarrisonRadius;
            float guardRadiusSquared = guardRadius * guardRadius;
            if (Vector2.DistanceSquared(recallSlots[0], destination) > guardRadiusSquared) return false;
            for (int index = 0; index < guardSlots.Length; index++)
            {
                if (index >= recallSlots.Length || Vector2.DistanceSquared(recallSlots[index], destination) > guardRadiusSquared)
                    return false;
                guardSlots[index] = recallSlots[index];
            }
            return true;
        }

        private static bool Overlaps(Vector2 left, Vector2 right, float reach) =>
            Vector2.DistanceSquared(left, right) < reach * reach;

        private static void Relocate(WorldState world, PlayerState player, Vector2 destination, List<BuildingState> moving,
            Vector2[] recallSlots, Vector2[] guardSlots)
        {
            Vector2 arrival = recallSlots[0];
            Vector2 origin = player.BasePosition;
            RecallSystem.AddMotionEvents(world, player, origin, destination, QuantumMotionKind.Evacuation);
            foreach (BuildingState building in moving)
                building.Position = Translate(building.Position, origin, destination);
            player.BasePosition = destination;
            player.RecallArrivalSlots = Array.AsReadOnly(recallSlots);

            Span<int> joined = stackalloc int[4];
            joined.Clear();
            int guard = 0;
            foreach (UnitState unit in world.Units)
            {
                if (unit.BuildingTarget != null && Relocates(unit.BuildingTarget, player)) unit.BuildingTarget = null;
                if (unit.Target != null && IsGuard(unit.Target, player)) unit.Target = null;
                if (unit.Detour != null && Relocates(unit.Detour, player))
                {
                    unit.Detour = null;
                    unit.DetourSide = 0;
                }

                if (unit.OwnerId != player.Id || unit.Health <= 0 || unit.IsReinforcing) continue;
                if (IsGuard(unit, player)) RecallSystem.RelocateUnit(unit, guardSlots[guard++], arrival);
                else if (SquadSystem.FieldMember(unit)) joined[unit.SquadId - 1]++;
            }
            foreach (SquadState squad in player.Squads)
                if (squad.Id == 4 || joined[squad.Id - 1] == 0)
                {
                    squad.Position = squad.Destination = arrival;
                    squad.Direction = Vector2.Zero;
                    squad.Heading = Vector2.UnitY;
                    squad.Order = SquadOrderKind.Hold;
                    squad.Waypoints.Clear();
                    squad.FollowFormation = false;
                    squad.FormationDirty = true;
                    squad.MovementRevision++;
                }

            player.RaidWarningEndTick = Math.Min(player.RaidWarningEndTick, world.Tick);
            player.SiegeEndTick = player.NextDefenseAlarmTick = 0;
            player.EvacuationUsed = true;
            ClearCast(player);
        }

        private static bool IsGuard(UnitState unit, PlayerState player) =>
            unit.OwnerId == player.Id && unit.SquadId == 4 && !unit.IsReinforcing;

        private static void ClearCast(PlayerState player)
        {
            player.EvacuationEndTick = 0;
            player.EvacuationSequence = 0;
        }
    }
}
