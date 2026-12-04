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
            bool tower = IsTower(kind);
            int limit = tower ? rules.TowerSlots(player.BaseLevel) : kind == BuildingKind.Collector ? rules.CollectorSlots : rules.ForgeLimit(kind);
            int count = CountOwned(world, player, kind);
            // 양성소는 보유·건설 중인 같은 종류 수에 따라 비싸진다. 다른 시설은 고정 비용이다.
            int cost = rules.BuildingCost(kind, count);
            if (player.Cores < cost) return CommandFailure.InsufficientCores;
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
            // 공사 중인 양성소만 남아 공용 이동속도를 유지하던 경우에도 취소되면 단계를 잃는다.
            if (player.MoveSpeedRank != 0 && !HasMoveSpeedForge(world, player)) player.MoveSpeedRank = 0;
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
            => command.BuildingId > 0 && command.UpgradeBranch >= FacilityUpgradeBranch.A && command.UpgradeBranch <= FacilityUpgradeBranch.C &&
                command.TargetRank > 0 && command.TargetRank <= GameRules.MaxFacilityUpgradeRank;

        internal static CommandFailure UpgradeFacility(WorldState world, PlayerState player, SimCommand command)
        {
            if (!world.BuildingById.TryGetValue(command.BuildingId, out BuildingState building) ||
                building.OwnerId != player.Id || building.Health <= 0 || building.Abandoned ||
                !world.Rules.TryGetFacilityUpgrade(building.Kind, command.UpgradeBranch, command.TargetRank, out FacilityUpgrade upgrade))
                return CommandFailure.InvalidPlacement;
            if (building.IsUnderConstruction) return CommandFailure.Busy;
            // 갈래마다 독립적으로 다음 단계만 허용하므로 같은 목표를 다시 보내도 중복 차감되지 않는다.
            // 이동속도(C)는 양성소에서 사지만 단계는 플레이어 하나를 공유한다.
            bool moveSpeed = command.UpgradeBranch == FacilityUpgradeBranch.C;
            byte current = moveSpeed ? player.MoveSpeedRank : building.UpgradeRanks[command.UpgradeBranch];
            if (current >= GameRules.MaxFacilityUpgradeRank) return CommandFailure.MaxLevel;
            if (command.TargetRank != current + 1) return CommandFailure.Busy;
            if (player.BaseLevel < GameRules.FacilityUpgradeRequiredLevel(command.TargetRank)) return CommandFailure.NotUnlocked;
            if (player.Cores < upgrade.Cost) return CommandFailure.InsufficientCores;

            player.SpendCores(upgrade.Cost);
            if (moveSpeed)
            {
                // 공용 단계는 다른 양성소가 유지하므로 산 시설의 철거 환급 대상(PaidCores)에 넣지 않는다.
                player.MoveSpeedRank = command.TargetRank;
                return CommandFailure.None;
            }
            building.PaidCores += upgrade.Cost;
            building.UpgradeRanks = building.UpgradeRanks.With(command.UpgradeBranch, command.TargetRank);
            if (building.Kind == BuildingKind.Collector && command.UpgradeBranch == FacilityUpgradeBranch.A)
            {
                long upgradedTick = world.Tick + world.Rules.CollectorProductionTicks(building.UpgradeRanks);
                building.NextProductionTick = Math.Min(building.NextProductionTick, upgradedTick);
            }
            return CommandFailure.None;
        }

        /// <summary>철수로 가동 정지된 시설을 뺀 내 같은 종류 시설 수다. 위성은 두 계열을 합쳐 센다. 건설 중인 시설을 포함한다.</summary>
        internal static int CountOwned(WorldState world, PlayerState player, BuildingKind kind)
        {
            bool tower = IsTower(kind);
            int count = 0;
            foreach (BuildingState building in world.Buildings)
                if (building.OwnerId == player.Id && !building.Abandoned && (tower ? IsTower(building.Kind) : building.Kind == kind)) count++;
            return count;
        }

        internal static bool IsTower(BuildingKind kind) => kind == BuildingKind.NatureTower || kind == BuildingKind.EnergyTower;

        internal static bool IsForge(BuildingKind kind) => kind == BuildingKind.NatureForge || kind == BuildingKind.EnergyForge;

        /// <summary>공용 이동속도 단계를 유지할 양성소가 남았는지 확인한다. 건설 중인 양성소는 포함하고 철수로 가동 정지된 양성소는 제외한다.</summary>
        internal static bool HasMoveSpeedForge(WorldState world, PlayerState player)
        {
            foreach (BuildingState building in world.Buildings)
                if (building.OwnerId == player.Id && IsForge(building.Kind) && building.Health > 0 && !building.Abandoned) return true;
            return false;
        }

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
