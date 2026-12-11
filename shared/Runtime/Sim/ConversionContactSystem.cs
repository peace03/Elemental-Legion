using System;
using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 전향 가능 원소의 접촉 전향과 중립화를 처리한다. 한 틱에 가장 가까운 플레이어 원소(대장·일반·증원 모두, 동률은 플레이어·원소 ID 오름차순)가
    /// 가져가며, 원래 주인도 회수할 수 있다. 먼저 닿은 플레이어의 인구가 상한(양성 예약 포함)에 차 있으면 그 원소는 사라지고
    /// 처치 핵 드롭과 같은 양(<see cref="GameRules.DropAmount"/>)의 원소핵이 그 플레이어에게 바로 들어간다(2026-12-10 오너 결정).
    /// 인구는 상한을 넘지 않는다. 제한 시간이 지나면 고정 중립이 된다.
    /// 접촉으로 넘어간 원소는 같은 붕괴에서 나온 다른 전향 가능 원소를 가져가지 못한다. 그래서 원소마다 직접 닿아야
    /// 그 원소만 넘어간다(2026-12-11 오너 피드백: 한 번 닿으면 이웃이 잇달아 넘어가 분대 전체가 넘어가던 연쇄를 막음).
    /// </summary>
    internal sealed class ConversionContactSystem
    {
        private readonly List<UnitState> nearby = new List<UnitState>();
        private readonly HashSet<UnitState> absorbed = new HashSet<UnitState>();
        internal void Reserve(int count) { nearby.Capacity = Math.Max(nearby.Capacity, count); }

        /// <summary>격자는 이번 틱의 최종 위치로 다시 만든 뒤 호출한다.</summary>
        internal bool Tick(WorldState world)
        {
            bool changed = false;
            float radius = world.Rules.ConversionContactRadius;
            float radiusSquared = radius * radius;
            foreach (UnitState unit in world.Units)
            {
                if (!unit.Dormant || unit.Health <= 0) continue;
                if (world.Tick >= unit.DormantEndTick)
                {
                    Neutralize(world, unit);
                    changed = true;
                    continue;
                }
                world.Grid.Query(unit.Position, radius, nearby);
                UnitState toucher = null;
                PlayerState taker = null;
                float best = float.PositiveInfinity;
                foreach (UnitState candidate in nearby)
                {
                    if (candidate.OwnerId < 0 || candidate.Health <= 0) continue;
                    PlayerState owner = world.PlayerById[candidate.OwnerId];
                    // 인구가 상한에 찬 플레이어도 먼저 닿으면 그 원소를 차지한다(원소 대신 핵을 받는다).
                    if (owner.GhostEndTick != 0 || owner.BaseDestroyed) continue;
                    if (SquadSystem.DamageSquad(candidate) == 0) continue;
                    // 같은 붕괴에서 접촉으로 넘어간 원소는 이웃을 잇달아 가져가지 못한다.
                    if (candidate.ContactBatchEndTick == unit.DormantEndTick && candidate.ContactBatchFrom == unit.DormantFrom) continue;
                    float distance = Vector2.DistanceSquared(candidate.Position, unit.Position);
                    if (distance > radiusSquared) continue;
                    if (distance < best || distance == best && toucher != null &&
                        (candidate.OwnerId < toucher.OwnerId || candidate.OwnerId == toucher.OwnerId && candidate.Id < toucher.Id))
                    {
                        best = distance; toucher = candidate; taker = owner;
                    }
                }
                if (toucher == null) continue;
                if (taker.PopulationCap - taker.Population - taker.ReservedPopulation > 0) Take(world, unit, taker, toucher);
                else Absorb(world, unit, taker);
                changed = true;
            }
            if (absorbed.Count > 0)
            {
                // 순회가 끝난 뒤 한 번에 뺀다(집합 조회라 유닛 수에 선형). 목록의 ID 오름차순은 그대로 유지된다.
                foreach (UnitState unit in absorbed) world.UnitById.Remove(unit.Id);
                world.Units.RemoveAll(absorbed.Contains);
                absorbed.Clear();
            }
            return changed;
        }

        /// <summary>
        /// 인구 상한에 찬 플레이어가 먼저 닿은 전향 가능 원소를 원소핵으로 바꾼다. 원소는 사라지고(사망·핵 드롭 사건 없음)
        /// 처치 핵 드롭과 같은 양이 닿은 플레이어의 잔고에 바로 들어간다. 소유자에게만 CorePickedUp(entity 0)을 보낸다.
        /// </summary>
        private void Absorb(WorldState world, UnitState unit, PlayerState taker)
        {
            int amount = world.Rules.DropAmount(unit.Element);
            unit.Dormant = false;
            unit.DormantEndTick = 0;
            unit.DormantFrom = -1;
            unit.Health = 0;
            absorbed.Add(unit);
            if (amount <= 0) return;
            taker.GainCores(amount);
            world.Events.Add(new SimEvent(SimEventKind.CorePickedUp, taker.Id, 0, 0, Vector2.Zero, amount,
                entityKind: ObservedEntityKind.Core));
        }

        private static void Take(WorldState world, UnitState unit, PlayerState taker, UnitState toucher)
        {
            bool rescued = unit.DormantFrom == taker.Id;
            byte squad = SquadSystem.DamageSquad(toucher);
            unit.ContactBatchEndTick = unit.DormantEndTick;
            unit.ContactBatchFrom = unit.DormantFrom;
            unit.Dormant = false;
            unit.DormantEndTick = 0;
            unit.DormantFrom = -1;
            unit.OwnerId = taker.Id;
            if (!rescued) unit.Converted = true;
            if (toucher.IsReinforcing)
            {
                unit.IsReinforcing = true; unit.DestinationSquadId = squad; unit.SquadId = 0;
            }
            else
            {
                unit.IsReinforcing = false; unit.DestinationSquadId = 0; unit.SquadId = squad;
            }
            unit.Garrison = squad == 4;
            unit.IsSquadTransfer = false;
            unit.Ghost = false;
            unit.Protected = taker.ProtectionEndTick > world.Tick;
            unit.Home = unit.Position;
            unit.MovementRevision = unchecked(unit.MovementRevision + 1);
            taker.Population++;
            taker.FormationDirty = true;
            taker.Roster |= 1UL << unit.Element;
            if (rescued) taker.JourneyTotal = taker.JourneyTotal.Add(rescued: 1);
            else
            {
                if (taker.ConvertedCount < long.MaxValue - taker.TrainedCount) taker.ConvertedCount++;
                taker.JourneyTotal = taker.JourneyTotal.Add(converted: 1);
            }
            world.Metrics.Conversions++;
            world.Events.Add(new SimEvent(SimEventKind.Converted, taker.Id, toucher.Id, unit.Id, unit.Position, unit.Health,
                detail: (int)ConversionCause.Contact, element: unit.Element, sourcePosition: toucher.Position, hasSourcePosition: true, entityId: unit.Id));
        }

        private static void Neutralize(WorldState world, UnitState unit)
        {
            unit.Dormant = false;
            unit.DormantEndTick = 0;
            unit.DormantFrom = -1;
            unit.WasNeutral = true;
            unit.EcologyNeutral = false;
            unit.Home = unit.Position;
            unit.MovementRevision = unchecked(unit.MovementRevision + 1);
            world.Events.Add(new SimEvent(SimEventKind.Neutralized, -1, 0, unit.Id, unit.Position, element: unit.Element, entityId: unit.Id));
        }
    }
}
