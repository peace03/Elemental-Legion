using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private IReadOnlyList<ElementDefinition> audioElements;

        private void PlayCollectorCue(Vector3 point, ObservedEntityId entity)
        {
            if (audioPool.Catalog == null) audioPool.Play(SimEventKind.CorePickedUp, point, entity);
            else audioPool.PlayWorld("collector_produced_core", point, entity);
        }

        private void PlayCombatCue(SimEvent data, Vector3 point, ObservedEntityId entity, ObservedEntityId source)
        {
            if (audioPool.Catalog == null)
            {
                audioPool.Play(data.Kind, point, entity);
                return;
            }

            ElementDefinition element = data.Element >= 0 && audioElements != null && data.Element < audioElements.Count
                ? audioElements[data.Element] : null;
            if (data.Kind == SimEventKind.Attack && data.HasSourcePosition)
            {
                string launch = data.SourceKind == ObservedEntityKind.Building ? "guardian_tower_shot_launched" :
                    element?.Role == UnitRole.Melee ? "unit_basic_melee_attack" : "unit_basic_ranged_attack_launched";
                audioPool.PlayWorld(launch, new Vector3(data.SourcePosition.X, bodyHeight, data.SourcePosition.Y), source);
            }

            string cue = data.Kind switch
            {
                SimEventKind.Attack => AttackImpactCue(data, element),
                SimEventKind.Impact when element?.Effect == EffectKind.Chain => "lightning_attack_chain_discharge",
                SimEventKind.Impact when element?.Effect == EffectKind.Splash => "gravity_attack_area_impact",
                SimEventKind.Impact when element?.Effect == EffectKind.Pierce => "light_attack_piercing_ray",
                SimEventKind.Impact when data.Amount > 0 => "unit_took_damage",
                SimEventKind.Reaction => ReactionCue((ReactionKind)data.Detail),
                SimEventKind.Death => "unit_destroyed",
                SimEventKind.Converted when data.OwnerId == observation?.PlayerId => "enemy_or_neutral_converted_to_ally",
                SimEventKind.CoreDropped => "core_dropped_on_ground",
                SimEventKind.CorePickedUp => "core_picked_up",
                SimEventKind.Trained => "element_unit_training_completed",
                SimEventKind.Healed => element?.Effect == EffectKind.Lifesteal ? "dark_matter_lifesteal_triggered" :
                    element?.Effect == EffectKind.Heal ? "life_healing_pulse" : "ally_healed",
                SimEventKind.ShieldPulse => "magnetism_ally_shield_pulse",
                _ => null
            };
            if (cue != null) audioPool.PlayWorld(cue, point, entity);
        }

        private static string AttackImpactCue(SimEvent data, ElementDefinition element)
        {
            if (data.EntityKind == ObservedEntityKind.Building) return data.Amount > 0 ? "structure_took_damage" : null;
            if (data.SourceKind == ObservedEntityKind.Unit && element != null)
            {
                string cue = element.Id switch
                {
                    "earth" => "earth_attack_heavy_impact",
                    "wind" => "wind_attack_gust",
                    _ => null
                };
                if (cue != null) return cue;
            }
            return data.Amount > 0 ? "unit_took_damage" : null;
        }

        private static string ReactionCue(ReactionKind kind) => kind switch
        {
            ReactionKind.Electrocute => "electrocute_reaction_triggered",
            ReactionKind.Freeze => "freeze_reaction_triggered",
            ReactionKind.Steam => "steam_reaction_triggered",
            ReactionKind.BurnSpread => "burn_spread_reaction_triggered",
            ReactionKind.Sandstorm => "sandstorm_reaction_triggered",
            ReactionKind.PlasmaBurst => "plasma_burst_reaction_triggered",
            _ => null
        };
    }
}
