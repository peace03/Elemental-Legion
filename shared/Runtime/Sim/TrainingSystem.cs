using System;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>양성 접수 때 자원과 인구 슬롯을 예약하고 완료·합류를 틱 경계에서 확정한다.</summary>
    internal static class TrainingSystem
    {
        /// <summary>
        /// 원소 count기를 주문한다. forgeTarget은 <see cref="TrainingForgeChoice"/>의 자동·전체 값이거나 내 양성소 ID다.
        /// 전체(Shift)는 같은 계열 완공 양성소마다 count기씩이며, 합계로 핵·인구를 검사해 하나라도 모자라면 전부 거절한다.
        /// </summary>
        internal static CommandFailure Start(WorldState world, PlayerState player, int element, int count, byte targetSquad,
            int forgeTarget = TrainingForgeChoice.Auto)
        {
            // 양성 가능 원소는 주 원소와 전향·투입으로 얻은 원소뿐이다.
            if ((player.Roster & (1UL << element)) == 0) return CommandFailure.NotInRoster;
            ElementGroup group = world.Rules.Elements[element].Group;
            bool nature = group == ElementGroup.Nature;
            bool each = forgeTarget == TrainingForgeChoice.EachForge;
            TrainingLane chosen = null;
            if (forgeTarget == TrainingForgeChoice.Auto) chosen = Choose(world, player, group);
            else if (!each)
            {
                chosen = player.LaneOf(forgeTarget);
                if (chosen != null && chosen.Group != group) return CommandFailure.InvalidPlacement;
            }
            int forges = 0;
            long totalCost = 0;
            foreach (TrainingLane lane in player.TrainingLanes)
                if (each ? lane.Group == group : lane == chosen)
                {
                    forges++;
                    totalCost += (long)world.Rules.TrainingCost(element, player.MainElement, lane.Forge.UpgradeRanks) * count;
                }
            int units = forges * count;
            if (player.NextTrainingOrderId > ulong.MaxValue - (ulong)units) return CommandFailure.Busy;
            if (units > player.PopulationCap - player.Population - player.ReservedPopulation) return CommandFailure.PopulationCap;
            if (forges == 0 || !world.Rules.IsUnlocked(player.BaseLevel, nature ? "forge_nature" : "forge_energy")) return CommandFailure.NotUnlocked;
            if (player.Cores < totalCost) return CommandFailure.InsufficientCores;
            if (!world.TryReserveUnitSlots(units)) return CommandFailure.PopulationCap;
            player.SpendCores(totalCost);
            foreach (TrainingLane lane in player.TrainingLanes)
            {
                if (!(each ? lane.Group == group : lane == chosen)) continue;
                // 할인(A)과 공격력(B) 갈래는 주문을 받은 양성소의 단계로 접수 시점에 고정한다.
                int cost = world.Rules.TrainingCost(element, player.MainElement, lane.Forge.UpgradeRanks);
                float attackBonus = world.Rules.TrainingAttackBonus(lane.Forge.Kind, lane.Forge.UpgradeRanks);
                // 양성소마다 대기열이 따로 있어 다른 양성소의 주문을 기다리지 않는다.
                bool idle = lane.Queue.Count == 0;
                for (int index = 0; index < count; index++)
                    lane.Queue.Add((player.NextTrainingOrderId++, element, cost, targetSquad, attackBonus));
                if (idle) BeginNext(world, player, lane);
            }
            return CommandFailure.None;
        }

        /// <summary>자동 배정 대상이다. 규칙은 <see cref="TrainingForgeChoice.Prefers"/> 한 곳에 있다.</summary>
        private static TrainingLane Choose(WorldState world, PlayerState player, ElementGroup group)
        {
            TrainingLane best = null;
            long bestRemaining = 0;
            foreach (TrainingLane lane in player.TrainingLanes)
            {
                if (lane.Group != group) continue;
                long remaining = RemainingTicks(world, player, lane);
                if (best == null || TrainingForgeChoice.Prefers(remaining, lane.Forge.UpgradeRanks, lane.Forge.Id,
                        bestRemaining, best.Forge.UpgradeRanks, best.Forge.Id))
                {
                    best = lane;
                    bestRemaining = remaining;
                }
            }
            return best;
        }

        /// <summary>양성 중인 주문의 남은 틱과 대기 주문의 양성 틱 합이다. 정지 중이면 정지 시각 기준이다.</summary>
        private static long RemainingTicks(WorldState world, PlayerState player, TrainingLane lane)
        {
            if (lane.Queue.Count == 0) return 0;
            long now = lane.PausedAtTick >= 0 ? lane.PausedAtTick : world.Tick;
            long remaining = Math.Max(0, lane.EndTick - now);
            for (int index = 1; index < lane.Queue.Count; index++)
                remaining += TrainingForgeChoice.TrainingTicks(world.Rules, lane.Queue[index].Element, player.MainElement);
            return remaining;
        }

        internal static CommandFailure CancelWaiting(WorldState world, PlayerState player, ulong orderId)
        {
            // 각 대기열의 첫 항목은 양성 중이므로 예약 번호가 일치해도 취소할 수 없다.
            foreach (TrainingLane lane in player.TrainingLanes)
                for (int index = 1; index < lane.Queue.Count; index++)
                {
                    var order = lane.Queue[index];
                    if (order.Id != orderId) continue;
                    lane.Queue.RemoveAt(index);
                    world.ReleaseUnitSlots(1);
                    Refund(player, order.Cost);
                    return CommandFailure.None;
                }
            return CommandFailure.TrainingNotWaiting;
        }

        internal static void Tick(WorldState world)
        {
            JoinArrivals(world);
            foreach (PlayerState player in world.Players)
            {
                if (player.GhostEndTick != 0) continue;
                foreach (TrainingLane lane in player.TrainingLanes) Complete(world, player, lane);
            }
        }

        private static void Complete(WorldState world, PlayerState player, TrainingLane lane)
        {
            if (lane.Element < 0) return;
            if (lane.EndTick == 0) BeginNext(world, player, lane);
            if (world.Tick < lane.EndTick) return;
            var order = lane.Queue[0];
            int element = order.Element;
            lane.Queue.RemoveAt(0);
            BeginNext(world, player, lane);
            Vector2 position = ReservePosition(world, player);
            UnitState unit = world.AddUnit(player.Id, element, position, garrison: order.TargetSquad == 4, consumeReservation: true);
            unit.TrainingAttackBonus = order.AttackBonus;
            unit.FromForge = true;
            if (order.TargetSquad != 4)
            {
                unit.SquadId = 0; unit.DestinationSquadId = order.TargetSquad; unit.IsReinforcing = true;
            }
            else CaptainSystem.ArmSplit(player, unit);
            world.Metrics.Trained++;
            if (player.TrainedCount < long.MaxValue - player.ConvertedCount) player.TrainedCount++;
            world.Events.Add(new SimEvent(SimEventKind.Trained, player.Id, 0, unit.Id, position,element:element,entityId:unit.Id));
        }

        private static void JoinArrivals(WorldState world)
        {
            float arrivalRadiusSquared = world.Rules.SlotSpacing * world.Rules.SlotSpacing;
            foreach (UnitState unit in world.Units)
            {
                if (!unit.IsReinforcing || unit.OwnerId < 0 || unit.Health <= 0) continue;
                PlayerState player = world.PlayerById[unit.OwnerId];
                if (Vector2.DistanceSquared(player.Squads[unit.DestinationSquadId - 1].Position, unit.Position) <= arrivalRadiusSquared)
                {
                    unit.SquadId = unit.DestinationSquadId; unit.DestinationSquadId = 0; unit.IsReinforcing = false; unit.Garrison = unit.SquadId == 4;
                    unit.IsSquadTransfer = false;
                    player.FormationDirty = true;
                    CaptainSystem.ArmSplit(player, unit);
                    if (player.GarrisonArrivals < long.MaxValue) player.GarrisonArrivals++;
                }
            }
        }

        internal static void Cancel(WorldState world, PlayerState player)
        {
            foreach (TrainingLane lane in player.TrainingLanes) Clear(world, player, lane, refundActive: true);
        }

        internal static void Pause(WorldState world, PlayerState player)
        {
            foreach (TrainingLane lane in player.TrainingLanes)
                if (lane.Queue.Count > 0 && lane.PausedAtTick < 0) lane.PausedAtTick = world.Tick;
        }

        internal static void Resume(WorldState world, PlayerState player)
        {
            foreach (TrainingLane lane in player.TrainingLanes)
            {
                if (lane.PausedAtTick < 0) continue;
                long elapsed = world.Tick - lane.PausedAtTick;
                lane.StartTick += elapsed;
                lane.EndTick += elapsed;
                lane.PausedAtTick = -1;
            }
        }

        /// <summary>파괴·철거된 양성소 한 채의 대기열만 비우고 줄을 없앤다. 같은 계열의 다른 양성소 진행은 그대로 둔다.</summary>
        internal static void LoseForge(WorldState world, PlayerState player, BuildingState forge)
        {
            TrainingLane lane = player.LaneOf(forge.Id);
            if (lane == null) return;
            Clear(world, player, lane, refundActive: false);
            player.TrainingLanes.Remove(lane);
        }

        private static void Clear(WorldState world, PlayerState player, TrainingLane lane, bool refundActive)
        {
            for (int index = 0; index < lane.Queue.Count; index++)
                // 시설을 잃으면 착수한 원소는 소실되고 아직 대기 중인 원소의 비용만 반환한다.
                if (refundActive || index != 0 || lane.EndTick == 0) Refund(player, lane.Queue[index].Cost);
            if (lane.Queue.Count > 0) world.ReleaseUnitSlots(lane.Queue.Count);
            lane.Queue.Clear();
            lane.StartTick = lane.EndTick = 0;
            lane.PausedAtTick = -1;
        }

        private static void BeginNext(WorldState world, PlayerState player, TrainingLane lane)
        {
            if (lane.Element < 0)
            {
                lane.StartTick = lane.EndTick = 0;
                lane.PausedAtTick = -1;
                return;
            }
            lane.StartTick = world.Tick;
            lane.EndTick = world.Tick + TrainingForgeChoice.TrainingTicks(world.Rules, lane.Element, player.MainElement);
        }

        private static void Refund(PlayerState player, int cost) => player.GainCores(cost);

        internal static int ReservedFor(PlayerState player, byte squad)
        {
            int count = player.CandidateSquadReservations[squad - 1];
            foreach (TrainingLane lane in player.TrainingLanes)
                foreach (var order in lane.Queue) if (order.TargetSquad == squad) count++;
            return count;
        }

        internal static int WaitingGarrison(WorldState world, PlayerState player)
        {
            int count = 0;
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == player.Id && unit.Health > 0 && unit.SquadId == 4 && !unit.IsReinforcing) count++;
            return count;
        }

        /// <summary>복귀 중인 살아 있는 병력도 수비대의 자리를 예약한다.</summary>
        internal static int GarrisonSlotsUsed(WorldState world, PlayerState player)
        {
            int count = WaitingGarrison(world, player) + ReservedFor(player, 4);
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == player.Id && unit.Health > 0 && unit.IsReinforcing && unit.DestinationSquadId == 4) count++;
            return count;
        }

        private static Vector2 ReservePosition(WorldState world, PlayerState player)
        {
            float spacing = world.Rules.SlotSpacing;
            float distance = world.Rules.BaseRadius + spacing;
            float forward = player.BasePosition.Y + distance <= world.Rules.MapSize ? 1 : -1;
            Vector2 limit = new Vector2(world.Rules.MapSize);
            Vector2 origin = Vector2.Clamp(player.BasePosition + new Vector2(0, forward * distance), Vector2.Zero, limit);
            int columns = (int)Math.Ceiling(Math.Sqrt(player.PopulationCap));
            for (int index = 0; index < player.PopulationCap; index++)
            {
                // 기존 출생점을 먼저 쓰고, 차 있으면 같은 줄의 좌우와 뒤이어 다음 줄을 확인한다.
                int column = index % columns;
                int side = column % 2 == 0 ? -1 : 1;
                Vector2 candidate = origin + new Vector2(side * ((column + 1) / 2), forward * (index / columns)) * spacing;
                if (Vector2.Clamp(candidate, Vector2.Zero, limit) == candidate && IsReserveSpaceFree(world, candidate, player.Id))
                    return candidate;
            }
            return origin;
        }

        private static bool IsReserveSpaceFree(WorldState world, Vector2 position, int ownerId)
        {
            if (world.MapLayout?.OverlapsObstacle(position, 0) == true) return false;
            foreach (BuildingState building in world.Buildings)
                if (building.BlocksMovement && Vector2.DistanceSquared(building.Position, position) < building.Radius * building.Radius) return false;
            float distance = world.Rules.MinimumSeparation;
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == ownerId && unit.Health > 0 &&
                    Vector2.DistanceSquared(unit.Position, position) < distance * distance) return false;
            return true;
        }
    }
}
