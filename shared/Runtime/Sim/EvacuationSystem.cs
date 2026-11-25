using System;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>후방지 정찰, 첫 공성 예고와 원시핵 철수를 서버 틱에서 처리한다.</summary>
    internal static class EvacuationSystem
    {
        internal static bool ValidIntent(WorldState world, SimCommand command) =>
            world.MapLayout != null && world.MapLayout.TryGetRetreatSite(command.EvacuationSiteId, out _);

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
            return player.RaidWarningEndTick > world.Tick;
        }

        internal static void Scout(WorldState world)
        {
            if (world.MapLayout == null) return;
            float radius = world.Rules.BuildRadius;
            foreach (var site in world.MapLayout.RetreatSites)
            {
                ulong mask = SiteMask(site.Id);
                bool available = false;
                foreach (PlayerState player in world.Players)
                    if (CanScout(player, mask)) { available = true; break; }
                if (!available) continue;

                world.Grid.Query(site.Position, radius, world.Query);
                foreach (UnitState unit in world.Query)
                    if (SquadSystem.FieldMember(unit) && CanScout(world.PlayerById[unit.OwnerId], mask))
                        world.PlayerById[unit.OwnerId].ScoutedRetreatSites |= mask;
            }
        }

        private static bool CanScout(PlayerState player, ulong mask) =>
            player.GhostEndTick == 0 && !player.EvacuationUsed && (player.ScoutedRetreatSites & mask) == 0;

        internal static CommandFailure Start(WorldState world, PlayerState player, SimCommand command)
        {
            if (player.EvacuationSite != 0 || player.RecallSquad != 0) return CommandFailure.Busy;
            if (player.EvacuationUsed || Math.Max(player.RaidWarningEndTick, player.SiegeEndTick) <= world.Tick)
                return CommandFailure.NotUnlocked;
            int id = command.EvacuationSiteId;
            if ((player.ScoutedRetreatSites & SiteMask(id)) == 0 || !CanDeploy(world, player, id, out _, out _, out _, out _))
                return CommandFailure.InvalidPlacement;

            player.EvacuationSite = id;
            player.EvacuationEndTick = world.Tick + world.Rules.EvacuationCastTicks;
            player.EvacuationSequence = command.Sequence;
            return CommandFailure.None;
        }

        internal static void CompleteDue(WorldState world)
        {
            foreach (PlayerState player in world.Players)
            {
                if (player.EvacuationSite == 0 || player.EvacuationEndTick > world.Tick) continue;
                if (!CanDeploy(world, player, player.EvacuationSite, out BuildingState core,
                    out Vector2 position, out Vector2[] recallSlots, out Vector2[] guardSlots))
                {
                    Cancel(world, player);
                    continue;
                }
                Relocate(world, player, core, position, recallSlots, guardSlots);
            }
        }

        internal static void Cancel(WorldState world, PlayerState player)
        {
            if (player.EvacuationSite == 0) return;
            // 배치 불가 응답에는 점거한 상대와 원인을 담지 않는다.
            world.Events.Add(new SimEvent(SimEventKind.CommandRejected, player.Id, 0, 0, player.BasePosition,
                detail: (int)CommandFailure.InvalidPlacement, sequence: player.EvacuationSequence));
            ClearCast(player);
        }

        private static bool CanDeploy(WorldState world, PlayerState player, int id, out BuildingState core,
            out Vector2 position, out Vector2[] recallSlots, out Vector2[] guardSlots)
        {
            core = null; position = default; recallSlots = guardSlots = null;
            if (player.BaseDestroyed || player.GhostEndTick != 0 ||
                !world.MapLayout.TryGetRetreatSite(id, out var site)) return false;

            position = site.Position;
            float radius = world.Rules.BaseRadius;
            float territory = world.Rules.BuildRadius;
            if (position.X < radius || position.Y < radius || position.X > world.Rules.MapSize - radius ||
                position.Y > world.Rules.MapSize - radius || world.MapLayout.OverlapsObstacle(position, radius) ||
                RecallSystem.Reserved(world, position, radius)) return false;

            foreach (BuildingState building in world.Buildings)
            {
                if (building.Health <= 0) continue;
                if (building.Kind == BuildingKind.Base && building.OwnerId == player.Id) core = building;
                float reach = building.Radius + radius;
                if (building.OwnerId != player.Id && !building.Abandoned) reach = building.Radius + territory;
                if (Vector2.DistanceSquared(building.Position, position) < reach * reach) return false;
            }
            if (core == null) return false;

            float separation = world.Rules.MinimumSeparation;
            float baseClearance = radius + separation * 0.5f;
            int guards = 0;
            foreach (UnitState unit in world.Units)
            {
                if (unit.Health <= 0) continue;
                if (IsGuard(unit, player)) { guards++; continue; }
                float reach = unit.OwnerId >= 0 && unit.OwnerId != player.Id ? territory : baseClearance;
                if (Vector2.DistanceSquared(unit.Position, position) < reach * reach) return false;
            }
            if (!RecallSystem.TryCreateLayout(world, position, out recallSlots)) return false;
            float guardRadiusSquared = world.Rules.GarrisonRadius * world.Rules.GarrisonRadius;
            if (Vector2.DistanceSquared(recallSlots[0], position) > guardRadiusSquared) return false;
            guardSlots = guards == 0 ? Array.Empty<Vector2>() : new Vector2[guards];
            if (guards == 0) return true;

            // 귀환 후보와 같은 거리·간격을 사용하고 살아 있는 원소의 실제 자리도 확인한다.
            int placed = 0;
            foreach (Vector2 slot in recallSlots)
            {
                if (Vector2.DistanceSquared(slot, position) > guardRadiusSquared) continue;
                bool occupied = false;
                foreach (UnitState unit in world.Units)
                    if (unit.Health > 0 && !IsGuard(unit, player) &&
                        Vector2.DistanceSquared(unit.Position, slot) < separation * separation)
                    { occupied = true; break; }
                if (occupied) continue;
                guardSlots[placed++] = slot;
                if (placed == guards) return true;
            }
            return false;
        }

        private static void Relocate(WorldState world, PlayerState player, BuildingState core, Vector2 position,
            Vector2[] recallSlots, Vector2[] guardSlots)
        {
            foreach (BuildingState building in world.Buildings)
            {
                if (building.OwnerId != player.Id || building == core) continue;
                building.Abandoned = true;
                building.ConstructionEndTick = building.NextProductionTick = 0;
                building.ProductionPausedAtTick = -1;
                building.AttackRemaining = 0;
            }
            player.BuildingCount = 0;
            player.Dome = null;
            player.NatureForge = player.EnergyForge = false;
            TrainingSystem.LoseUnavailableForges(world, player);

            core.Position = player.BasePosition = position;
            player.RecallArrivalSlots = Array.AsReadOnly(recallSlots);
            Vector2 departure = recallSlots[0];
            Span<int> joined = stackalloc int[3];
            joined.Clear();
            int guard = 0;
            foreach (UnitState unit in world.Units)
            {
                if (unit.OwnerId != player.Id || unit.Health <= 0 || unit.IsReinforcing) continue;
                if (unit.SquadId == 4) RecallSystem.RelocateUnit(unit, guardSlots[guard++], departure);
                else if (SquadSystem.FieldMember(unit)) joined[unit.SquadId - 1]++;
            }
            foreach (SquadState squad in player.Squads)
                if (squad.Id == 4 || joined[squad.Id - 1] == 0)
                {
                    squad.Position = squad.Destination = departure;
                    squad.Direction = Vector2.Zero;
                    squad.Heading = Vector2.UnitY;
                    squad.Order = SquadOrderKind.Hold;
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

        internal static ulong SiteMask(int id) => 1UL << (id - 1);

        private static void ClearCast(PlayerState player)
        {
            player.EvacuationSite = 0;
            player.EvacuationEndTick = 0;
            player.EvacuationSequence = 0;
        }
    }
}
