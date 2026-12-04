using System;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>본진 파괴와 유령 만료를 전투 이후 한 번씩 처리한다.</summary>
    internal static class PlayerLifecycle
    {
        internal static void Resolve(WorldState world, EconomySystem economy)
        {
            bool ghostDefeated = false;
            foreach (BuildingState building in world.Buildings)
            {
                if (building.Health > 0 || building.Kind != BuildingKind.Base ||
                    world.PlayerById[building.OwnerId].GhostEndTick == 0) continue;
                foreach (UnitState unit in world.Units)
                {
                    if (unit.OwnerId != building.OwnerId) continue;
                    unit.Health = 0;
                    unit.Dead = true;
                    unit.KillerOwner = building.KillerOwner;
                    unit.KillerSource = building.KillerSource;
                    unit.KillerElement = building.KillerElement;
                    unit.KillerSquad = building.KillerSquad;
                    unit.KillerTower = false;
                    ghostDefeated = true;
                }
            }
            if (ghostDefeated) economy.ResolveDeaths(world, fromCombat: false);

            for (int index = world.Players.Count - 1; index >= 0; index--)
            {
                PlayerState player = world.Players[index];
                bool ghost = player.GhostEndTick != 0;
                if (!player.BaseDestroyed && (!ghost || player.GhostEndTick > world.Tick)) continue;
                RemovePlayer(world, player, index, ghost);
            }

            for (int index = world.Buildings.Count - 1; index >= 0; index--)
            {
                BuildingState building = world.Buildings[index];
                if (building.Health > 0) continue;
                RemoveFacility(world, world.PlayerById[building.OwnerId], index);
            }
        }

        internal static void RemoveFacility(WorldState world, PlayerState owner, int index)
        {
            BuildingState building = world.Buildings[index];
            if (!building.IsUnderConstruction && !building.Abandoned)
            {
                owner.BuildingCount--;
                if (building.Kind == BuildingKind.Dome) owner.Dome = null;
                if (building.Kind == BuildingKind.NatureForge || building.Kind == BuildingKind.EnergyForge)
                {
                    bool nature = building.Kind == BuildingKind.NatureForge;
                    if (nature) owner.NatureForge = false;
                    else owner.EnergyForge = false;
                    TrainingSystem.LoseUnavailableForges(world, owner);
                }
            }
            world.BuildingById.Remove(building.Id);
            world.Buildings.RemoveAt(index);
            // 마지막 양성소가 파괴·철거되면 공용 이동속도 효과도 사라지고 재건 시 0단계부터 다시 산다.
            if (ConstructionSystem.IsForge(building.Kind) && owner.MoveSpeedRank != 0 && !ConstructionSystem.HasMoveSpeedForge(world, owner))
                owner.MoveSpeedRank = 0;
        }

        private static void RemovePlayer(WorldState world, PlayerState player, int playerIndex, bool ghost)
        {
            TrainingSystem.Cancel(world, player);
            for (int index = world.Units.Count - 1; index >= 0; index--)
            {
                UnitState unit = world.Units[index];
                if (unit.OwnerId != player.Id) continue;
                if (unit.Health > 0) player.JourneyTotal = player.JourneyTotal.Add(lost: 1);
                if (ghost && !unit.FreeOrigin)
                    EconomySystem.DropCore(world, unit.Position, (int)decimal.Floor(world.Rules.BaseCost(unit.Element) * world.Rules.GhostUnitCoreRatio));
                unit.Health = 0;
                world.UnitById.Remove(unit.Id);
                world.Units.RemoveAt(index);
            }
            for (int index = world.Buildings.Count - 1; index >= 0; index--)
            {
                BuildingState building = world.Buildings[index];
                if (building.OwnerId != player.Id) continue;
                if (ghost && building.Health > 0 && !building.FreeOrigin)
                    EconomySystem.DropCore(world, building.Position, world.Rules.GhostBuildingCoreFlat);
                building.Health = 0;
                world.BuildingById.Remove(building.Id);
                world.Buildings.RemoveAt(index);
            }
            world.Areas.RemoveAll(area => area.Owner == player.Id);
            // 서버 세션이 보관한 자기 관측 참조에 제거 직전의 확정 결과를 남긴다.
            player.View.Journey = player.Journey;
            world.PlayerById.Remove(player.Id);
            world.Players.RemoveAt(playerIndex);
            if (ghost) world.GhostCount--;
        }

    }
}
