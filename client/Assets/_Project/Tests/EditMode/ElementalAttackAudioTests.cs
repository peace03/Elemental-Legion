using System;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Point = System.Numerics.Vector2;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>서버가 확인한 공격·추가 효과와 재생할 클립의 대응을 검사한다.</summary>
    public sealed class ElementalAttackAudioTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private ElementalVisuals visuals;
        private GameRules rules;

        [SetUp]
        public void Setup()
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            rules = new GameRules(new GameDataDocument(data.text));
            root = new GameObject("원소 공격음 테스트");
            visuals = root.AddComponent<ElementalVisuals>();
            typeof(ElementalVisuals).GetField("audioElements", PrivateInstance).SetValue(visuals, rules.Elements);
        }

        [TearDown]
        public void Teardown() => Object.DestroyImmediate(root);

        [TestCase("earth", "earth_attack_heavy_impact", false)]
        [TestCase("ice", "ice_attack_clamp", false)]
        [TestCase("fire", "fire_attack_flare", true)]
        [TestCase("smoke", "smoke_attack_pressure_puff", true)]
        [TestCase("water", "water_attack_bolt", true)]
        [TestCase("wind", "wind_attack_gust", true)]
        [TestCase("lightning", "lightning_attack_first_arc", false)]
        [TestCase("dark_matter", "dark_matter_attack_impact", false)]
        [TestCase("magnetism", "magnetism_attack_field_snap", false)]
        [TestCase("crystal", "crystal_attack_facet_pulse", false)]
        [TestCase("gravity", "gravity_attack_implosion", false)]
        [TestCase("light", "light_attack_ray", true)]
        [TestCase("decay", "decay_attack_particle_impact", false)]
        [TestCase("life", "life_neutral_seed_attack", true)]
        public void ObservedAttackSelectsOneCueAtSpecifiedPosition(string element, string cue, bool atSource)
        {
            Assert.That(Select(SimEventKind.Attack, element, owner: -1), Is.EqualTo((cue, atSource)));
            Assert.That(Select(SimEventKind.Attack, element, origin: false).Cue, Is.Null);
            Assert.That(Select(SimEventKind.Attack, element, sourceKind: ObservedEntityKind.Building).Cue, Is.Null);
        }

        [Test]
        public void SecondarySoundsReflectOnlyConfirmedResults()
        {
            Assert.That(Select(SimEventKind.Attack, "life").Cue, Is.Null);
            Assert.That(Select(SimEventKind.Healed, "life", amount: 0).Cue, Is.Null);
            Assert.That(Select(SimEventKind.Healed, "life").Cue, Is.EqualTo("life_healing_pulse"));
            Assert.That(Select(SimEventKind.Healed, "dark_matter").Cue, Is.EqualTo("dark_matter_lifesteal_triggered"));
            Assert.That(Select(SimEventKind.Impact, "gravity").Cue, Is.EqualTo("gravity_attack_area_impact"));
            Assert.That(Select(SimEventKind.Impact, "gravity").Cue, Is.Null);
            Assert.That(Select(SimEventKind.Impact, "gravity", tick: 11).Cue, Is.EqualTo("gravity_attack_area_impact"));
            Assert.That(Select(SimEventKind.Impact, "light", tick: 11).Cue, Is.EqualTo("light_attack_piercing_ray"));
            Assert.That(Select(SimEventKind.Impact, "decay", tick: 11).Cue, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LightningDoesNotUseChainSoundForPlasmaBurstDamage(bool chainFirst)
        {
            Assert.That(Select(SimEventKind.Impact, "lightning").Cue, Is.Null);
            Select(SimEventKind.Attack, "lightning");
            if (chainFirst)
                Assert.That(Select(SimEventKind.Impact, "lightning").Cue, Is.EqualTo("lightning_attack_chain_discharge"));
            Select(SimEventKind.Reaction, "lightning", detail: (int)ReactionKind.PlasmaBurst);
            Assert.That(Select(SimEventKind.Impact, "lightning").Cue, Is.Null);
        }

        [Test]
        public void ElementalPlaybackReplacesLegacyFallbackAndUsesSfxSettings()
        {
            var audio = root.AddComponent<CombatAudio>();
            var bank = ScriptableObject.CreateInstance<VarcoAudioCatalog>();
            var legacy = AudioClip.Create("legacy", 8000, 1, 16000, false);
            var elemental = AudioClip.Create("earth_attack_heavy_impact", 8000, 1, 16000, false);
            try
            {
                typeof(CombatAudio).GetField("clips", PrivateInstance).SetValue(audio, Enumerable.Repeat(legacy, 7).ToArray());
                typeof(VarcoAudioCatalog).GetField("clips", PrivateInstance).SetValue(bank, new[] { elemental });
                typeof(CombatAudio).GetField("elementalAttackCatalog", PrivateInstance).SetValue(audio, bank);
                typeof(ElementalVisuals).GetField("audioPool", PrivateInstance).SetValue(visuals, audio);
                Assert.That(root.GetComponentsInChildren<AudioSource>(), Is.Empty);

                NetworkEvent entry = Entry(SimEventKind.Attack, "earth", 1, 10, 1, 0, true, ObservedEntityKind.Unit);
                var target = new ObservedEntityId(ObservedEntityKind.Unit, 55);
                var attacker = new ObservedEntityId(ObservedEntityKind.Unit, 44);
                MethodInfo playback = typeof(ElementalVisuals).GetMethod("PlayCombatCue", PrivateInstance);
                var args = new object[] { entry, Vector3.one, target, attacker, true };
                playback.Invoke(visuals, args);

                var voice = root.GetComponentsInChildren<AudioSource>().Single(source => source.clip != null);
                Assert.That(voice.clip, Is.SameAs(elemental));
                Assert.That(voice.transform.position, Is.EqualTo(Vector3.one));
                Assert.That(voice.outputAudioMixerGroup.name, Is.EqualTo("SFX"));
                audio.Clear();
                audio.Volumes(.7f, .7f, .5f, false, true, false);
                playback.Invoke(visuals, args);
                Assert.That(root.GetComponentsInChildren<AudioSource>().Any(source => source.clip != null), Is.False);
            }
            finally
            {
                audio.Clear();
                Object.DestroyImmediate(bank);
                Object.DestroyImmediate(legacy);
                Object.DestroyImmediate(elemental);
            }
        }

        private (string Cue, bool AtSource) Select(SimEventKind kind, string element, int owner = 1, long tick = 10,
            float amount = 1, int detail = 0, bool origin = true, ObservedEntityKind sourceKind = ObservedEntityKind.Unit)
            => visuals.SelectElementalAttackCue(Entry(kind, element, owner, tick, amount, detail, origin, sourceKind));

        private NetworkEvent Entry(SimEventKind kind, string element, int owner, long tick, float amount, int detail,
            bool origin, ObservedEntityKind sourceKind)
        {
            var data = (SimEvent)Make(typeof(SimEvent), kind, owner, 44, 55, Point.Zero, amount, detail, 0UL,
                rules.ElementIndex(element), Point.One, origin, 55, ObservedEntityKind.Unit, sourceKind, ObservedEntityKind.Unit);
            return (NetworkEvent)Make(typeof(NetworkEvent), 1UL, tick, data);
        }

        private static object Make(Type type, params object[] args) => Activator.CreateInstance(type, PrivateInstance, null, args, null);
    }
}
