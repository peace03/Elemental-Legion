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
        private readonly HashSet<int> lightningChainSources = new();
        private readonly HashSet<int> gravityImpactSources = new();
        private long elementalAudioTick = -1;

        private void PlayCollectorCue(Vector3 point, ObservedEntityId entity)
        {
            if (audioPool.Catalog == null) audioPool.Play(SimEventKind.CorePickedUp, point, entity);
            else audioPool.PlayWorld("collector_produced_core", point, entity);
        }

        private void PlayCombatCue(NetworkEvent entry, Vector3 point, ObservedEntityId entity, ObservedEntityId source,
            bool playElementalAudio)
        {
            SimEvent data = entry.Data;
            if (audioPool.ElementalAttackSoundsEnabled)
            {
                if (playElementalAudio)
                {
                    (string elementalCue, bool atSource) = SelectElementalAttackCue(entry);
                    if (elementalCue != null)
                    {
                        Vector3 position = atSource ? new Vector3(data.SourcePosition.X, bodyHeight, data.SourcePosition.Y) : point;
                        audioPool.PlayElementalAttack(elementalCue, position, atSource ? source : entity);
                    }
                }
                if (data.Kind is SimEventKind.Attack or SimEventKind.Impact or SimEventKind.Healed) return;
            }
            if (!audioPool.LegacySoundsEnabled) return;
            if (audioPool.Catalog == null)
            {
                audioPool.Play(data.Kind, point, entity);
                return;
            }

            ElementDefinition element = SoundElement(data.Element);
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

        internal (string Cue, bool AtSource) SelectElementalAttackCue(NetworkEvent entry)
        {
            SimEvent data = entry.Data;
            if (!data.HasSourcePosition || data.SourceId <= 0 || data.SourceKind != ObservedEntityKind.Unit) return default;
            ElementDefinition element = SoundElement(data.Element);
            if (element == null) return default;
            if (elementalAudioTick != entry.Tick)
            {
                ClearElementalAttackCues();
                elementalAudioTick = entry.Tick;
            }

            if (data.Kind == SimEventKind.Attack)
            {
                if (element.Effect == EffectKind.Chain) lightningChainSources.Add(data.SourceId);
                return element.Id switch
                {
                    "earth" => ("earth_attack_heavy_impact", false),
                    "ice" => ("ice_attack_clamp", false),
                    "fire" => ("fire_attack_flare", true),
                    "smoke" => ("smoke_attack_pressure_puff", true),
                    "water" => ("water_attack_bolt", true),
                    "wind" => ("wind_attack_gust", true),
                    "lightning" => ("lightning_attack_first_arc", false),
                    "dark_matter" => ("dark_matter_attack_impact", false),
                    "magnetism" => ("magnetism_attack_field_snap", false),
                    "crystal" => ("crystal_attack_facet_pulse", false),
                    "gravity" => ("gravity_attack_implosion", false),
                    "light" => ("light_attack_ray", true),
                    "decay" => ("decay_attack_particle_impact", false),
                    "life" when data.OwnerId < 0 => ("life_neutral_seed_attack", true),
                    _ => default
                };
            }

            // 서버는 번개 연쇄 피해를 플라즈마 반응과 그 추가 피해 앞에 기록한다.
            if (data.Kind == SimEventKind.Reaction && data.Detail == (int)ReactionKind.PlasmaBurst)
                lightningChainSources.Remove(data.SourceId);
            if (data.Kind == SimEventKind.Impact)
            {
                return element.Effect switch
                {
                    EffectKind.Chain when lightningChainSources.Remove(data.SourceId) => ("lightning_attack_chain_discharge", false),
                    EffectKind.Splash when data.Amount > 0 && gravityImpactSources.Add(data.SourceId) => ("gravity_attack_area_impact", false),
                    EffectKind.Pierce => ("light_attack_piercing_ray", false),
                    _ => default
                };
            }
            if (data.Kind == SimEventKind.Healed && data.Amount > 0)
            {
                return element.Effect switch
                {
                    EffectKind.Lifesteal => ("dark_matter_lifesteal_triggered", false),
                    EffectKind.Heal => ("life_healing_pulse", false),
                    _ => default
                };
            }
            return default;
        }

        private ElementDefinition SoundElement(int index) => index >= 0 && audioElements != null && index < audioElements.Count
            ? audioElements[index] : null;

        private void ClearElementalAttackCues()
        {
            elementalAudioTick = -1;
            lightningChainSources.Clear();
            gravityImpactSources.Clear();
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
