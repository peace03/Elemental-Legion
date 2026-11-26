using System;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>본진의 건설과 업그레이드를 서버 틱의 명령 순서대로 확정한다.</summary>
    internal static class ConstructionSystem
    {
        internal static bool ValidIntent(GameRules rules, SimCommand command)
        {
            BuildingKind kind = command.BuildingKind;
            if (kind <= BuildingKind.Base || kind > BuildingKind.Dome || command.CellX < 0 || command.CellZ < 0) return false;
            if (command.CellX > rules.MapSize / rules.BuildGridSize || command.CellZ > rules.MapSize / rules.BuildGridSize) return false;
            if (kind == BuildingKind.Dome && (command.CellX != 0 || command.CellZ != 0)) return false;
            return ValidTowerElement(rules, kind, command.TowerElement);
        }

        internal static bool ValidTowerElement(GameRules rules, BuildingKind kind, int element)
            => IsTower(kind)
                ? element >= 0 && element < rules.Elements.Count &&
                    rules.Elements[element].Group == (kind == BuildingKind.NatureTower ? ElementGroup.Nature : ElementGroup.Energy)
                : element == -1;

        internal static CommandFailure Build(WorldState world, PlayerState player, SimCommand command)
        {
            GameRules rules = world.Rules;
            BuildingKind kind = command.BuildingKind;
            if (!rules.IsBuildingUnlocked(player.BaseLevel, kind)) return CommandFailure.NotUnlocked;
            int cost = rules.BuildingCost(kind);
            if (player.Cores < cost) return CommandFailure.InsufficientCores;

            bool tower = IsTower(kind);
            int limit = tower ? rules.TowerSlots(player.BaseLevel) : kind == BuildingKind.Collector ? rules.CollectorSlots : 1;
            int count = 0;
            foreach (BuildingState building in world.Buildings)
                if (building.OwnerId == player.Id && !building.Abandoned && (tower ? IsTower(building.Kind) : building.Kind == kind)) count++;
            if (count >= limit) return CommandFailure.BuildingLimit;
            if (world.Buildings.Count >= Net.GameplayCodec.MaxBuildings) return CommandFailure.BuildingLimit;

            float radius = rules.BuildingRadius(kind);
            Vector2 position = kind == BuildingKind.Dome ? player.BasePosition : new Vector2(command.CellX, command.CellZ) * rules.BuildGridSize;
            float reach = rules.BuildRadius - radius;
            if (reach < 0 || position.X < radius || position.Y < radius || position.X > rules.MapSize - radius ||
                position.Y > rules.MapSize - radius || Vector2.DistanceSquared(position, player.BasePosition) > reach * reach)
                return CommandFailure.InvalidPlacement;
            Vector2[] adjustedSlots = null;
            if (kind != BuildingKind.Dome && (Occupied(world, position, radius) ||
                !RecallSystem.TryPlanConstruction(world, player, position, radius, out adjustedSlots)))
                return CommandFailure.InvalidPlacement;

            player.SpendCores(cost);
            long duration = rules.BuildingConstructionTicks(kind);
            world.AddBuilding(player, kind, position, command.TowerElement, duration == 0 ? 0 : world.Tick + duration, paidCores: cost);
            if (adjustedSlots != null) player.RecallArrivalSlots = Array.AsReadOnly(adjustedSlots);
            return CommandFailure.None;
        }

        internal static void CompleteDueBuildings(WorldState world)
        {
            foreach (BuildingState building in world.Buildings)
                if (building.IsUnderConstruction && building.ConstructionEndTick <= world.Tick)
                {
                    WorldState.ActivateBuilding(world.PlayerById[building.OwnerId], building);
                    EconomySystem.BeginProduction(world, building);
                }
        }

        internal static void CancelPendingBuildings(WorldState world, PlayerState player)
        {
            for (int index = world.Buildings.Count - 1; index >= 0; index--)
            {
                BuildingState building = world.Buildings[index];
                if (building.OwnerId != player.Id || !building.IsUnderConstruction) continue;
                player.GainCores(building.PaidCores);
                world.BuildingById.Remove(building.Id);
                world.Buildings.RemoveAt(index);
            }
        }

        internal static bool ValidDemolitionIntent(SimCommand command) => command.BuildingId > 0;

        internal static CommandFailure Demolish(WorldState world, PlayerState player, SimCommand command)
        {
            if (player.BaseDestroyed || player.GhostEndTick != 0 ||
                !world.BuildingById.TryGetValue(command.BuildingId, out BuildingState building) ||
                building.OwnerId != player.Id || building.Kind == BuildingKind.Base || building.Health <= 0 || building.Abandoned)
                return CommandFailure.InvalidPlacement;

            int index = world.Buildings.IndexOf(building);
            long refund = (long)decimal.Floor(building.PaidCores * world.Rules.DemolitionRefundRatio);
            // 다음 이동에서 제거한 건물을 표적이나 우회 장애물로 사용하지 않게 한다.
            foreach (UnitState unit in world.Units)
            {
                if (unit.BuildingTarget == building) unit.BuildingTarget = null;
                if (unit.Detour != building) continue;
                unit.Detour = null;
                unit.DetourSide = 0;
            }
            PlayerLifecycle.RemoveFacility(world, player, index);
            player.GainCores(refund);
            return CommandFailure.None;
        }

        internal static CommandFailure Upgrade(WorldState world, PlayerState player)
        {
            int level = player.BaseLevel + 1;
            if (level > world.Rules.MaxBaseLevel) return CommandFailure.MaxLevel;
            int cost = world.Rules.UpgradeCost(level);
            if (player.Cores < cost) return CommandFailure.InsufficientCores;
            player.SpendCores(cost);
            player.BaseLevel = level;
            player.PopulationCap = world.Rules.PopulationCap(level);
            return CommandFailure.None;
        }

        internal static bool ValidUpgradeIntent(SimCommand command)
            => command.BuildingId > 0 && (command.UpgradeBranch == FacilityUpgradeBranch.A || command.UpgradeBranch == FacilityUpgradeBranch.B) &&
                command.TargetRank > 0 && command.TargetRank <= GameRules.MaxFacilityUpgradeRank;

        internal static CommandFailure UpgradeFacility(WorldState world, PlayerState player, SimCommand command)
        {
            if (!world.BuildingById.TryGetValue(command.BuildingId, out BuildingState building) ||
                building.OwnerId != player.Id || building.Health <= 0 || building.Abandoned ||
                !world.Rules.TryGetFacilityUpgrade(building.Kind, command.UpgradeBranch, command.TargetRank, out FacilityUpgrade upgrade))
                return CommandFailure.InvalidPlacement;
            if (building.IsUnderConstruction) return CommandFailure.Busy;
            if (building.UpgradeRank >= GameRules.MaxFacilityUpgradeRank) return CommandFailure.MaxLevel;
            if (command.TargetRank != building.UpgradeRank + 1 || building.UpgradeRank != 0 && building.UpgradeBranch != command.UpgradeBranch)
                return CommandFailure.Busy;
            if (player.BaseLevel < GameRules.FacilityUpgradeRequiredLevel(command.TargetRank)) return CommandFailure.NotUnlocked;
            if (player.Cores < upgrade.Cost) return CommandFailure.InsufficientCores;

            player.SpendCores(upgrade.Cost);
            building.PaidCores += upgrade.Cost;
            building.UpgradeBranch = command.UpgradeBranch;
            building.UpgradeRank = command.TargetRank;
            if (building.Kind == BuildingKind.Collector && building.UpgradeBranch == FacilityUpgradeBranch.A)
            {
                long upgradedTick = world.Tick + world.Rules.CollectorProductionTicks(building.UpgradeBranch, building.UpgradeRank);
                building.NextProductionTick = Math.Min(building.NextProductionTick, upgradedTick);
            }
            return CommandFailure.None;
        }

        internal static bool IsTower(BuildingKind kind) => kind == BuildingKind.NatureTower || kind == BuildingKind.EnergyTower;

        private static bool Occupied(WorldState world, Vector2 position, float radius)
        {
            if (world.MapLayout?.OverlapsObstacle(position, radius) == true) return true;
            foreach (BuildingState building in world.Buildings)
            {
                float clearance = building.Radius + radius;
                if (building.BlocksMovement && Vector2.DistanceSquared(building.Position, position) < clearance * clearance) return true;
            }
            float squared = radius * radius;
            foreach (PlayerState player in world.Players)
                foreach (SquadState squad in player.Squads)
                    if (SquadSystem.JoinedCount(world, player, squad.Id) > 0 && Vector2.DistanceSquared(squad.Position, position) < squared) return true;
            foreach (UnitState unit in world.Units)
                if (unit.Health > 0 && Vector2.DistanceSquared(unit.Position, position) < squared) return true;
            return false;
        }
    }
}
