using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>표적·오라·시간 기반 상태와 원소 공격을 처리한다. 추가 피해는 기본 피해 경로만 호출해 재귀 발동을 막는다.</summary>
    internal sealed class CombatSystem
    {
        private readonly List<UnitState> secondary = new List<UnitState>();
        private readonly ReactionSystem reactions = new ReactionSystem();
        internal void Reserve(int count) { secondary.Capacity = Math.Max(secondary.Capacity, count); reactions.Reserve(count); }

        internal void Prepare(WorldState world)
        {
            foreach (PlayerState player in world.Players) foreach (SquadState squad in player.Squads) squad.ElementMask = 0;
            foreach (UnitState unit in world.Units)
            {
                unit.Haste = 0; unit.SmokeDebuff = 0; unit.SteamDebuff = 0; unit.SandDebuff = 0; unit.SmokeOwners = unit.SmokeOwners2 = unit.SmokeOwners3 = unit.SmokeOwners4 = 0;
                if (unit.OwnerId < 0 || unit.Health <= 0) continue;
                PlayerState owner = world.PlayerById[unit.OwnerId];
                unit.Protected = owner.ProtectionEndTick > world.Tick;
                if (SquadSystem.FieldMember(unit)) owner.Squads[unit.SquadId - 1].ElementMask |= 1UL << unit.Element;
            }
            foreach (UnitState source in world.Units)
            {
                if (source.Health <= 0 || source.Dormant) continue;
                ElementDefinition definition = world.Rules.Elements[source.Element];
                bool shieldPulse = false;
                if (definition.Effect == EffectKind.ShieldAura)
                {
                    source.ShieldRemaining -= world.Rules.DeltaTime;
                    if (source.ShieldRemaining <= 0)
                    {
                        shieldPulse = true;
                        source.ShieldRemaining += definition.Interval * (Math.Floor(-source.ShieldRemaining / definition.Interval) + 1);
                    }
                }
                switch (definition.Effect)
                {
                    case EffectKind.SmokeAura: ApplySmoke(world, source, definition); break;
                    case EffectKind.HasteAura:
                        world.Grid.Query(source.Position, definition.Radius, world.Query, source.OwnerId);
                        foreach (UnitState target in world.Query) target.Haste = Math.Max(target.Haste, definition.Amount);
                        break;
                    case EffectKind.ShieldAura when shieldPulse: ApplyShield(world, source, definition); break;
                }
            }
            reactions.PrepareAreas(world);
        }

        private static void ApplySmoke(WorldState world, UnitState source, ElementDefinition definition)
        {
            world.Grid.Query(source.Position, definition.Radius, world.Query, source.OwnerId, sameOwner: false);
            ulong ownerBit = SquadSystem.FieldMember(source) ? 1UL << world.PlayerById[source.OwnerId].Slot : 0;
            foreach (UnitState target in world.Query)
            {
                target.SmokeDebuff = Math.Min(target.SmokeDebuff, definition.Amount);
                if (ownerBit == 0) continue;
                if (source.SquadId == 1) target.SmokeOwners |= ownerBit;
                else if (source.SquadId == 2) target.SmokeOwners2 |= ownerBit;
                else if (source.SquadId == 3) target.SmokeOwners3 |= ownerBit;
                else target.SmokeOwners4 |= ownerBit;
            }
        }

        private static void ApplyShield(WorldState world, UnitState source, ElementDefinition definition)
        {
            world.Grid.Query(source.Position, definition.Radius, world.Query, source.OwnerId);
            float appliedShield = 0;
            foreach (UnitState target in world.Query)
            {
                float shield = Math.Max(target.Shield, definition.Absorb);
                appliedShield += shield - target.Shield;
                target.Shield = shield;
            }
            if (appliedShield > 0)
                world.Events.Add(new SimEvent(SimEventKind.ShieldPulse, source.OwnerId, source.Id, source.Id, source.Position,
                    appliedShield, element: source.Element, sourcePosition: source.Position, hasSourcePosition: true, entityId: source.Id));
        }

        internal void SelectTargets(WorldState world)
        {
            world.Grid.PrepareTargetSearch(world.Rules);
            float neutralLeash = world.Rules.NeutralLeashRadius;
            foreach (UnitState unit in world.Units)
            {
                unit.BuildingTarget = null;
                if (unit.Health <= 0 || unit.Dormant || RecallSystem.IsCasting(world, unit))
                {
                    unit.Target = null;
                    continue;
                }
                ElementDefinition definition = world.Rules.Elements[unit.Element];
                float range = definition.Range * unit.RangeMultiplier;
                bool playerUnit = unit.OwnerId >= 0;
                bool heal = HealsAllies(unit, definition);
                // 근접 원소만 사거리 안 적 대장을 먼저 친다. 원거리·중거리 원소는 일반 규칙(가까운 적)을 따른다.
                // 회복 원소는 아군을 고르므로 제외한다.
                UnitState captain = heal || definition.Role != UnitRole.Melee ? null
                    : world.Grid.FindNearest(unit, range, 0, false, captainOnly: true);
                if (!playerUnit && unit.EcologyNeutral)
                {
                    if (unit.NeutralReturning) continue;
                    if (captain != null) unit.Target = captain;
                    else if (unit.Target == null)
                        unit.Target = world.Grid.FindNearest(unit, world.Rules.NeutralAggroRadius, 0, false, neutralLeash);
                    else if (!MovementSystem.RetainNeutralTarget(unit, neutralLeash * neutralLeash))
                    {
                        unit.Target = null;
                        unit.NeutralReturning = true;
                    }
                    continue;
                }
                bool engaging = unit.EngageEndTick > world.Tick;
                float leash = playerUnit && world.PlayerById[unit.OwnerId].GhostEndTick == 0 && !heal && !unit.Captain
                    ? engaging ? world.Rules.SplitEngageLeash : world.Rules.LeashDistance : 0;
                unit.Target = captain ?? world.Grid.FindNearest(unit, range, leash, heal);
                if (unit.Target == null && playerUnit && !heal)
                    unit.BuildingTarget = SiegeSystem.FindTarget(world, unit, range, leash);
            }
        }

        internal void Run(WorldState world)
        {
            ReactionSystem.TickAreaDamage(world);
            foreach (UnitState unit in world.Units)
            {
                if (unit.Health <= 0) continue;
                TickDot(world, unit, StatusKind.Burn);
                TickDot(world, unit, StatusKind.Radiation);
            }
            foreach (UnitState source in world.Units)
            {
                if (source.Health <= 0 || source.Dormant) continue;
                ElementDefinition definition = world.Rules.Elements[source.Element];
                source.AttackRemaining -= world.Rules.DeltaTime * source.SpeedMultiplier;
                if (RecallSystem.IsCasting(world, source))
                {
                    source.AttackRemaining = Math.Max(0, source.AttackRemaining);
                    continue;
                }
                UnitState target = source.Target;
                float range = definition.Range * source.RangeMultiplier;
                bool heal = HealsAllies(source, definition);
                bool valid = target != null && target.Health > 0 && Vector2.DistanceSquared(source.Position, target.Position) <= range * range;
                if (heal) valid &= target != null && target.OwnerId == source.OwnerId && target.Health < target.MaxHealth;
                else valid &= target != null && target.OwnerId != source.OwnerId && !target.Dormant;
                if (!valid)
                {
                    BuildingState building = source.BuildingTarget;
                    if (building == null || building.Health <= 0 || !SiegeSystem.InRange(source.Position, building, range))
                        source.AttackRemaining = Math.Max(0, source.AttackRemaining);
                    else if (source.AttackRemaining <= 0)
                    {
                        SiegeSystem.Attack(world, source, building, BaseAttack(source, definition, AttackMultiplier(world, source)));
                        source.AttackRemaining += 1.0 / definition.AttacksPerSecond;
                    }
                    continue;
                }
                if (source.AttackRemaining > 0) continue;
                if (heal)
                {
                    float before=target.Health;target.Health=Math.Min(target.MaxHealth,target.Health+definition.Heal);
                    if(target.Health>before)world.Events.Add(new SimEvent(SimEventKind.Healed,source.OwnerId,source.Id,target.Id,target.Position,target.Health-before,
                        element:source.Element,sourcePosition:source.Position,hasSourcePosition:true,entityId:target.Id));
                }
                else Attack(world, source, target, definition);
                source.AttackRemaining += 1.0 / definition.AttacksPerSecond;
            }
            SiegeSystem.RunTowers(world);
        }

        // 생명은 플레이어 군단에 합류하면 아군을 회복한다. 중립인 동안은 다른 원소처럼 기본 공격한다.
        private static bool HealsAllies(UnitState unit, ElementDefinition definition)
            => unit.OwnerId >= 0 && definition.Effect == EffectKind.Heal;

        private void Attack(WorldState world, UnitState source, UnitState target, ElementDefinition definition)
        {
            if (source.OwnerId >= 0 && SiegeSystem.IsProtected(world, target.OwnerId)) return;
            float attackMultiplier = AttackMultiplier(world, source);
            ulong matches = reactions.Match(world, source, target, out float multiplier, out float chainBonus);
            float primary = BaseAttack(source, definition, attackMultiplier);
            float damage = primary * multiplier;
            if (damage > 0) SquadSystem.RecordCombat(world, source);
            float actual = Damage(world, target, damage, source.OwnerId, source.Id, source.Element, impact:false);
            world.Metrics.Attacks++;
            world.Events.Add(new SimEvent(SimEventKind.Attack, source.OwnerId, source.Id, target.Id, target.Position, actual,
                element:source.Element,sourcePosition:source.Position,hasSourcePosition:true,entityId:target.Id));
            switch (definition.Effect)
            {
                case EffectKind.Chill: ApplyStatus(world, target, StatusKind.Chill, source, definition.Duration, definition.Amount); RefreshMultipliers(target, world.Time); break;
                case EffectKind.Wet: ApplyStatus(world, target, StatusKind.Wet, source, definition.Duration); break;
                case EffectKind.Burn: ApplyStatus(world, target, StatusKind.Burn, source, definition.Duration, dps: definition.DamagePerSecond * attackMultiplier); break;
                case EffectKind.Radiation: ApplyStatus(world, target, StatusKind.Radiation, source, definition.Duration, dps: definition.DamagePerSecond * attackMultiplier); break;
                case EffectKind.Lifesteal:
                    float before=source.Health;source.Health=Math.Min(source.MaxHealth,source.Health+actual*definition.Ratio);
                    if(source.Health>before)world.Events.Add(new SimEvent(SimEventKind.Healed,source.OwnerId,source.Id,source.Id,source.Position,source.Health-before,
                        element:source.Element,sourcePosition:source.Position,hasSourcePosition:true,entityId:source.Id));
                    break;
                case EffectKind.Chain: Chain(world, source, target, definition, definition.Radius + chainBonus, primary); break;
                case EffectKind.Splash:
                    world.Grid.Query(target.Position, definition.Radius, secondary, source.OwnerId, sameOwner: false);
                    foreach (UnitState extra in secondary)
                        if (extra != target) Damage(world, extra, primary, source.OwnerId, source.Id, source.Element);
                    break;
                case EffectKind.Pierce: Pierce(world, source, target, definition, primary); break;
            }
            reactions.Trigger(world, source, target, matches);
            if (SquadSystem.FieldMember(source))
            {
                target.LastHitTimes[source.Element] = world.Time;
                target.LastHitOwners[source.Element] = source.OwnerId;
                target.LastHitSquads[source.Element] = source.SquadId;
            }
        }

        private void Chain(WorldState world, UnitState source, UnitState target, ElementDefinition definition, float radius, float primary)
        {
            world.Grid.Query(target.Position, radius, secondary, source.OwnerId, sameOwner: false);
            for (int count = 0; count < definition.ExtraTargets; count++)
            {
                int selected = -1;
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < secondary.Count; i++)
                {
                    UnitState extra = secondary[i];
                    if (extra == target || extra.Health <= 0) continue;
                    float distance = Vector2.DistanceSquared(target.Position, extra.Position);
                    if (distance < nearest || distance == nearest && (selected < 0 || extra.Id < secondary[selected].Id)) { nearest = distance; selected = i; }
                }
                if (selected < 0) break;
                UnitState chosen = secondary[selected]; secondary.RemoveAt(selected);
                Damage(world, chosen, primary * definition.Ratio, source.OwnerId, source.Id, source.Element);
            }
        }

        private void Pierce(WorldState world, UnitState source, UnitState target, ElementDefinition definition, float damage)
        {
            Vector2 direction = target.Position - source.Position;
            if (direction.LengthSquared() == 0) direction = Vector2.UnitY;
            else direction = Vector2.Normalize(direction);
            float range = definition.Range * source.RangeMultiplier;
            world.Grid.Query(source.Position, range + definition.Width, secondary, source.OwnerId, sameOwner: false);
            for (int count = 1; count < definition.MaxTargets; count++)
            {
                int selected = -1; float nearest = float.PositiveInfinity;
                for (int i = 0; i < secondary.Count; i++)
                {
                    UnitState extra = secondary[i];
                    if (extra == target || extra.Health <= 0) continue;
                    Vector2 delta = extra.Position - source.Position;
                    float projection = Vector2.Dot(delta, direction);
                    if (projection < 0 || projection > range || delta.LengthSquared() - projection * projection > definition.Width * definition.Width * 0.25f) continue;
                    if (projection < nearest || projection == nearest && (selected < 0 || extra.Id < secondary[selected].Id)) { nearest = projection; selected = i; }
                }
                if (selected < 0) break;
                UnitState chosen = secondary[selected]; secondary.RemoveAt(selected);
                Damage(world, chosen, damage, source.OwnerId, source.Id, source.Element);
            }
        }

        internal static float AttackMultiplier(WorldState world, UnitState source) => !source.WasNeutral ? 1 : source.OwnerId < 0 ? world.Rules.NeutralAttackMultiplier : world.Rules.ConvertedNeutralAttackMultiplier;

        private static float BaseAttack(UnitState source, ElementDefinition definition, float attackMultiplier)
            => definition.Attack * attackMultiplier * (1 + source.TrainingAttackBonus);

        internal static float Damage(WorldState world, UnitState target, float amount, int owner, int source, int element, bool tower = false, bool impact = true, byte? sourceSquad = null)
        {
            if (target.Health <= 0 || amount <= 0 || target.Dormant) return 0;
            if (owner >= 0 && SiegeSystem.IsProtected(world, target.OwnerId)) return 0;
            SiegeSystem.BreakProtection(world, owner, target.OwnerId);
            amount *= world.Rules.Matchup(element, target.Element) * world.Rules.ArmorMultiplier(element, target.Element, tower);
            float absorbed = Math.Min(target.Shield, amount);
            target.Shield -= absorbed; amount -= absorbed;
            float actual = Math.Min(target.Health, amount);
            target.Health = Math.Max(0, target.Health - amount);
            bool hit = actual + absorbed > 0;
            if (hit && owner != target.OwnerId)
            {
                SquadSystem.RecordCombat(world, target);
                if (world.Rules.RecallCancelOnHit && RecallSystem.IsCasting(world, target))
                    RecallSystem.Cancel(world, world.PlayerById[target.OwnerId]);
            }
            if(impact&&hit)
            {
                bool hasOrigin=world.UnitById.TryGetValue(source,out UnitState actor);Vector2 origin=hasOrigin?actor.Position:Vector2.Zero;
                if(target.ImpactTick==world.Tick)
                {
                    SimEvent previous=world.Events[target.ImpactIndex];bool same=previous.SourceId==source&&previous.OwnerId==owner&&previous.Element==element;
                    world.Events[target.ImpactIndex]=new SimEvent(SimEventKind.Impact,same?owner:-1,same?source:0,target.Id,target.Position,previous.Amount+actual,
                        element:same?element:-1,sourcePosition:same?origin:Vector2.Zero,hasSourcePosition:same&&hasOrigin,entityId:target.Id);
                }
                else
                {
                    target.ImpactTick=world.Tick;target.ImpactIndex=world.Events.Count;
                    // 같은 틱의 추가/지속 피해는 피격자별 합으로 표현한다. 서로 다른 공격자의 정보를 추정하지 않는다.
                    world.Events.Add(new SimEvent(SimEventKind.Impact,owner,source,target.Id,target.Position,actual,
                        element:element,sourcePosition:origin,hasSourcePosition:hasOrigin,entityId:target.Id));
                }
            }
            if (target.Health <= 0)
            {
                target.KillerSquad = tower ? (byte)0 : sourceSquad ?? (world.UnitById.TryGetValue(source, out UnitState killer) && killer.OwnerId == owner ? SquadSystem.DamageSquad(killer) : (byte)0);
                target.Dead = true; target.KillerOwner = owner; target.KillerSource = source; target.KillerElement = element; target.KillerTower = tower;
                if (SquadSystem.FieldMember(target))
                {
                    SquadState squad = world.PlayerById[target.OwnerId].Squads[target.SquadId - 1]; squad.ElementMask = 0;
                    foreach (UnitState member in squad.Units)
                        if (member.Health > 0) squad.ElementMask |= 1UL << member.Element;
                }
            }
            return actual;
        }

        internal static void ApplyStatus(WorldState world, UnitState target, StatusKind kind, UnitState source, double duration, float amount = 0, float dps = 0)
        {
            if (target.Health <= 0) return;
            ref TimedStatus status = ref target.Statuses[(int)kind];
            bool active = status.Expires > world.Time;
            bool replaceSource = !active || dps >= status.Dps;
            status.Amount = active ? Math.Min(status.Amount, amount) : amount;
            status.Dps = active ? Math.Max(status.Dps, dps) : dps;
            status.Expires = Math.Max(status.Expires, world.Time + duration);
            if (replaceSource)
            {
                status.Owner = source.OwnerId; status.Source = source.Id; status.Element = source.Element;
                // 피해 귀속과 별개로 부여 당시의 군단 소속을 보존해 합류 후 소급 발동을 막는다.
                status.LegionOwner = SquadSystem.FieldMember(source) ? source.OwnerId : -1;
                status.SourceSquad = SquadSystem.DamageSquad(source);
            }
        }

        internal static void RefreshMultipliers(UnitState unit, double time)
        {
            TimedStatus chill = unit.Statuses[(int)StatusKind.Chill], freeze = unit.Statuses[(int)StatusKind.Freeze];
            unit.SpeedMultiplier = (1 + unit.Haste) * (chill.Expires > time ? 1 + chill.Amount : 1) * (freeze.Expires > time ? 1 + freeze.Amount : 1);
            unit.RangeMultiplier = (1 + unit.SmokeDebuff) * (1 + unit.SteamDebuff) * (1 + unit.SandDebuff);
        }

        private static void TickDot(WorldState world, UnitState target, StatusKind kind)
        {
            TimedStatus status = target.Statuses[(int)kind];
            double start = world.Time - world.Rules.DeltaTime;
            if (status.Expires <= start || status.Dps <= 0) return;
            double active = Math.Min(world.Time, status.Expires) - start;
            Damage(world, target, (float)(status.Dps * active), status.Owner, status.Source, status.Element, sourceSquad: status.SourceSquad);
        }
    }
}
