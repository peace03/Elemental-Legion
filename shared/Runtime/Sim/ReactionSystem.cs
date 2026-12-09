using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>같은 군단의 상태 출처를 확인하고 반응과 고정 영역을 처리한다. 상태는 발동 후에도 유지한다.</summary>
    internal sealed class ReactionSystem
    {
        private readonly List<UnitState> candidates = new List<UnitState>();
        internal void Reserve(int count) { candidates.Capacity = Math.Max(candidates.Capacity, count); }

        internal ulong Match(WorldState world, UnitState source, UnitState target, out float damageMultiplier, out float chainBonus)
        {
            ulong matches = 0;
            damageMultiplier = 1; chainBonus = 0;
            if (!SquadSystem.FieldMember(source)) return matches;
            PlayerState player = world.PlayerById[source.OwnerId];
            for (int i = 0; i < world.Rules.Reactions.Count; i++)
            {
                ReactionDefinition definition = world.Rules.Reactions[i];
                if (definition.Trigger != source.Element || (player.Squads[source.SquadId - 1].ElementMask & definition.RequiredMask) != definition.RequiredMask) continue;
                bool applies;
                if (definition.PreviousHitElement >= 0)
                    applies = target.LastHitOwners[definition.PreviousHitElement] == source.OwnerId && target.LastHitSquads[definition.PreviousHitElement] == source.SquadId && world.Time - target.LastHitTimes[definition.PreviousHitElement] <= definition.Window;
                else if (definition.Status == StatusKind.Smoke)
                    applies = ((source.SquadId == 1 ? target.SmokeOwners : source.SquadId == 2 ? target.SmokeOwners2 :
                        source.SquadId == 3 ? target.SmokeOwners3 : target.SmokeOwners4) & (1UL << player.Slot)) != 0;
                else
                {
                    TimedStatus status = target.Statuses[(int)definition.Status];
                    applies = status.Expires > world.Time && status.LegionOwner == source.OwnerId && status.SourceSquad == source.SquadId;
                }
                if (!applies) continue;
                matches |= 1UL << i;
                // 증폭형(감전·항성 섬광)은 발동 공격의 피해와 연쇄 반경을 키운다.
                if (definition.Behavior == ReactionBehavior.Amplify) { damageMultiplier *= definition.DamageMultiplier; chainBonus += definition.ChainBonus; }
            }
            return matches;
        }

        internal void Trigger(WorldState world, UnitState source, UnitState target, ulong matches)
        {
            if (matches == 0) return;
            for (int i = 0; i < world.Rules.Reactions.Count; i++)
            {
                if ((matches & (1UL << i)) == 0) continue;
                ReactionDefinition definition = world.Rules.Reactions[i];
                world.Metrics.ReactionBuffer[(int)definition.Kind]++;
                world.Events.Add(new SimEvent(SimEventKind.Reaction, source.OwnerId, source.Id, target.Id, target.Position, detail: (int)definition.Kind,
                    element:source.Element,sourcePosition:source.Position,hasSourcePosition:true,entityId:target.Id));
                switch (definition.Behavior)
                {
                    case ReactionBehavior.Slow:
                        // 빙결·결정화: 같은 둔화 상태(Freeze)를 더 강한 값으로 덮어쓴다.
                        CombatSystem.ApplyStatus(world, target, StatusKind.Freeze, source, definition.Duration, definition.SpeedDebuff);
                        CombatSystem.RefreshMultipliers(target, world.Time);
                        break;
                    case ReactionBehavior.Zone:
                        CreateArea(world, source, target, definition);
                        break;
                    case ReactionBehavior.Spread:
                        TimedStatus burn = target.Statuses[(int)StatusKind.Burn];
                        world.Grid.Query(target.Position, definition.Radius, candidates, source.OwnerId, sameOwner: false);
                        foreach (UnitState extra in candidates)
                        {
                            if (extra == target) continue;
                            ref TimedStatus current = ref extra.Statuses[(int)StatusKind.Burn];
                            if (current.Expires <= world.Time) current = burn;
                            else
                            {
                                double expiry = Math.Max(current.Expires, burn.Expires);
                                if (burn.Dps >= current.Dps) current = burn;
                                current.Expires = expiry;
                            }
                        }
                        break;
                    case ReactionBehavior.Burst:
                        world.Grid.Query(target.Position, definition.Radius, candidates, source.OwnerId, sameOwner: false);
                        float damage = definition.Damage * CombatSystem.AttackMultiplier(world, source);
                        foreach (UnitState extra in candidates)
                            CombatSystem.Damage(world, extra, damage, source.OwnerId, source.Id, source.Element);
                        break;
                }
            }
        }

        internal void PrepareAreas(WorldState world)
        {
            foreach (UnitState unit in world.Units) unit.AreaDamage = 0;
            for (int i = world.Areas.Count - 1; i >= 0; i--)
                if (world.Areas[i].Expires <= world.Time - world.Rules.DeltaTime) world.Areas.RemoveAt(i);
            foreach (AreaState area in world.Areas) ApplyArea(world, area, true);
            foreach (UnitState unit in world.Units) CombatSystem.RefreshMultipliers(unit, world.Time);
        }

        internal static void TickAreaDamage(WorldState world)
        {
            foreach (UnitState unit in world.Units)
                if (unit.AreaDamage > 0 && unit.Health > 0) CombatSystem.Damage(world, unit, unit.AreaDamage, unit.AreaOwner, unit.AreaSource, unit.AreaElement, sourceSquad: unit.AreaSquad);
        }

        private void CreateArea(WorldState world, UnitState source, UnitState target, ReactionDefinition definition)
        {
            AreaState area = null;
            foreach (AreaState existing in world.Areas)
                if (existing.Owner == source.OwnerId && existing.SourceSquad == source.SquadId && existing.Target == target.Id && existing.Definition == definition) { area = existing; break; }
            if (area == null) { area = new AreaState { Id=world.NextAreaId++ }; world.Areas.Add(area); }
            area.SourceSquad = source.SquadId; area.Owner = source.OwnerId; area.Source = source.Id; area.Element = source.Element; area.Target = target.Id;
            area.Position = target.Position; area.Expires = world.Time + definition.Duration; area.Definition = definition;
            ApplyArea(world, area, false);
        }

        private void ApplyArea(WorldState world, AreaState area, bool includeDamage)
        {
            ReactionDefinition definition = area.Definition;
            world.Grid.Query(area.Position, definition.Radius, candidates, area.Owner, sameOwner: false);
            float damage = (float)(definition.DamagePerSecond * Math.Max(0, Math.Min(world.Time, area.Expires) - (world.Time - world.Rules.DeltaTime)));
            foreach (UnitState unit in candidates)
            {
                if (area.Expires > world.Time)
                {
                    if (definition.Kind == ReactionKind.Steam) unit.SteamDebuff = Math.Min(unit.SteamDebuff, definition.RangeDebuff);
                    else unit.SandDebuff = Math.Min(unit.SandDebuff, definition.RangeDebuff);
                    // 틱 준비에서는 모든 영역을 적용한 뒤 한 번 갱신하고, 공격 중 새로 만들면 즉시 갱신한다.
                    if (!includeDamage) CombatSystem.RefreshMultipliers(unit, world.Time);
                }
                // 같은 종류의 장판은 가장 큰 한 번의 피해만 적용한다.
                if (includeDamage && damage >= unit.AreaDamage)
                { unit.AreaDamage = damage; unit.AreaOwner = area.Owner; unit.AreaSource = area.Source; unit.AreaElement = area.Element; unit.AreaSquad = area.SourceSquad; }
            }
        }
    }
}
