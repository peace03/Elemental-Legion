using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    /// <summary>서버에서 받은 원소 시야와 전장 음악의 음량 전환을 검사한다.</summary>
    public sealed class BattlefieldMusicTests
    {
        [TestCase(-1, 15, false, false)]
        [TestCase(2, 30, false, false)]
        [TestCase(2, 15, true, false)]
        [TestCase(2, 15, false, true)]
        public void MusicSightUsesLiveOpponentUnitsWithinMyUnitsRadius(int owner, int distance, bool ghost, bool expected)
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            var rules = new GameRules(new GameDataDocument(data.text));
            var setup = new WorldSetup { CameraVisibility = true };
            var ownPosition = new WorldPoint(120, 120);
            setup.Players.Add(new PlayerSpawn(1, "water", new WorldPoint(60, 120), ownPosition));
            setup.Players.Add(new PlayerSpawn(2, "earth", new WorldPoint(300, 120), new WorldPoint(300, 120)));
            setup.Units.Add(new UnitSpawn(1, "water", ownPosition));
            setup.Units.Add(new UnitSpawn(owner, "earth", ownPosition + new WorldPoint(distance, 0)));

            var world = new SimulationWorld(rules, setup, 1);
            if (ghost) Assert.That(world.BeginGhost(2), Is.True);
            var view = world.GetView(1);
            var other = view.Units.Single(unit => unit.OwnerId == owner);
            var writer = new NetDataWriter();
            Protocol.WriteUnits(writer, view, rules.MapSize, 0);
            var snapshot = new UnitSnapshotAssembler(rules);
            Assert.That(snapshot.TryAccept(new NetDataReader(writer.CopyData())), Is.True);

            var timeline = new SnapshotTimeline(3);
            timeline.Push(snapshot);
            var sight = new BattlefieldEnemySight();
            Assert.That(sight.HasEnemy(timeline, 1, rules.VisionRadius), Is.EqualTo(expected));
            timeline.Forget(other.Id, view.Tick + 1);
            Assert.That(sight.HasEnemy(timeline, 1, rules.VisionRadius), Is.False);
        }

        [Test]
        public void BattlefieldTracksLoopCrossfadeHoldAndResetWithLegacyAudioDisabled()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var client = scene.GetRootGameObjects().Single(root => root.GetComponent<ClientBootstrap>() != null);
                var bootstrap = client.GetComponent<ClientBootstrap>();
                Assert.That(bootstrap.BattlefieldAudioEnabled, Is.False);
                float level = new SerializedObject(bootstrap).FindProperty("battlefieldMusicVolume").floatValue;

                Call(bootstrap, "AdvanceBattleMusic", 0d, .25f);
                var exploration = client.transform.Find("Battlefield Exploration BGM").GetComponent<AudioSource>();
                var combat = client.transform.Find("Battlefield Combat BGM").GetComponent<AudioSource>();
                foreach (var source in new[] { exploration, combat })
                {
                    Assert.That(source.loop, Is.True);
                    Assert.That(source.playOnAwake, Is.False);
                    Assert.That(source.spatialBlend, Is.Zero);
                    Assert.That(source.outputAudioMixerGroup.name, Is.EqualTo("BGM"));
                }
                Assert.That(exploration.clip.name, Is.EqualTo("ingame_exploration_bgm"));
                Assert.That(combat.clip, Is.Null);
                AssertGains(exploration, combat, level, .25f, 0f);
                Call(bootstrap, "AdvanceBattleMusic", .75d, .75f);

                Call(bootstrap, "SetBattleMusicEnemyVisible", true, 1d);
                Call(bootstrap, "AdvanceBattleMusic", 1.5d, .5f);
                Assert.That(combat.clip.name, Is.EqualTo("ingame_combat_bgm"));
                AssertGains(exploration, combat, level, .5f, .5f);
                Call(bootstrap, "AdvanceBattleMusic", 2d, .5f);
                Call(bootstrap, "SetBattleMusicEnemyVisible", false, 2d);
                Call(bootstrap, "AdvanceBattleMusic", 6.99d, .1f);
                AssertGains(exploration, combat, level, 0f, 1f);
                Call(bootstrap, "AdvanceBattleMusic", 7.25d, .25f);
                AssertGains(exploration, combat, level, .25f, .75f);

                Call(bootstrap, "SetBattleMusicEnemyVisible", true, 7.25d);
                Call(bootstrap, "AdvanceBattleMusic", 7.375d, .125f);
                AssertGains(exploration, combat, level, .125f, .875f);
                Call(bootstrap, "AdvanceBattleMusic", 7.5d, .125f);
                Call(bootstrap, "SetBattleMusicEnemyVisible", false, 8d);
                Call(bootstrap, "HoldBattleMusicForDefense", 14d);
                Call(bootstrap, "AdvanceBattleMusic", 13.5d, .5f);
                AssertGains(exploration, combat, level, 0f, 1f);
                Call(bootstrap, "AdvanceBattleMusic", 14.5d, .5f);
                AssertGains(exploration, combat, level, .5f, .5f);
                Call(bootstrap, "AdvanceBattleMusic", 15d, .5f);
                AssertGains(exploration, combat, level, 1f, 0f);

                Call(bootstrap, "HoldBattleMusicForDefense", 21d);
                Call(bootstrap, "AdvanceBattleMusic", 16.5d, .5f);
                AssertGains(exploration, combat, level, .5f, .5f);
                Call(bootstrap, "ResetBattleMusic");
                Assert.That(exploration.clip, Is.Null);
                Assert.That(combat.clip, Is.Null);
                AssertGains(exploration, combat, level, 0f, 0f);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void Call(ClientBootstrap bootstrap, string method, params object[] args) =>
            typeof(ClientBootstrap).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(bootstrap, args);

        private static void AssertGains(AudioSource exploration, AudioSource combat, float level, float general, float fighting)
        {
            Assert.That(exploration.volume, Is.EqualTo(level * general).Within(.0001f));
            Assert.That(combat.volume, Is.EqualTo(level * fighting).Within(.0001f));
        }
    }
}
