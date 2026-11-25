using System.Reflection;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Input;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ElementalLegion.Client.Tests
{
    public sealed class DefenseHudTests
    {
        private GameObject root;
        private CombatHud hud;
        private GameDataDocument document;
        private GameRules rules;

        [SetUp]
        public void SetUp()
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            hud = root.GetComponentInChildren<CombatHud>(true);
            document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(document);
            hud.Configure(document, rules);
            hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void DefenseAlertSurvivesFeedbackThenExpiresAndResetClearsIt()
        {
            var controls = new ControlBindings();
            Assert.That(controls.TrySet(ControlBindings.BaseFocus, Key.F2, out _), Is.True);
            hud.ApplyPreferences(controls, 100);
            hud.ShowBaseUnderAttack(10);
            var alert = Field<TMP_Text>("defenseAlert");
            var alertPanel = alert.transform.parent.gameObject;
            Assert.That(alert.text, Does.Contain("F2").And.Contain("본진"));
            Assert.That(alertPanel.activeSelf, Is.True);
            hud.TrainingCanceled();
            hud.TickDefenseAlert(10.1);
            Assert.That(alertPanel.activeSelf, Is.True);
            hud.TickDefenseAlert(1000);
            Assert.That(alertPanel.activeSelf, Is.False);
            hud.ShowBaseUnderAttack(1001);
            hud.ResetHud();
            Assert.That(alertPanel.activeSelf, Is.False);
            Assert.That(ControlBindings.Count, Is.EqualTo(18));
        }

        [TestCase(5, 3)]
        [TestCase(2, 2)]
        [TestCase(1, 1)]
        [TestCase(0, 0)]
        public void KeyboardRallyUsesSquadOneAndSendsUpToTheConfiguredCount(int waiting, int expected)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(ClientBootstrap).GetField("connection", flags).SetValue(bootstrap, connection);
                typeof(ClientBootstrap).GetField("rules", flags).SetValue(bootstrap, rules);
                typeof(ClientBootstrap).GetField("waitingGarrisonCount", flags).SetValue(bootstrap, waiting);
                hud.SelectSquad(2);
                typeof(ClientBootstrap).GetMethod("Rally", flags).Invoke(bootstrap, null);

                ulong sequence = (ulong)typeof(ClientBootstrap).GetField("pendingRally", flags).GetValue(bootstrap);
                if (expected == 0)
                {
                    Assert.That(sequence, Is.Zero);
                    return;
                }
                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", flags).GetValue(connection);
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var command), Is.True);
                Assert.That(command.Kind, Is.EqualTo(CommandKind.Rally));
                Assert.That(command.Sequence, Is.EqualTo(1));
                Assert.That(command.TargetSquad, Is.EqualTo(1));
                Assert.That(command.Count, Is.EqualTo(expected));
                Assert.That(Field<TMP_Text>("feedback").text, Does.Contain("집결 명령 확인 중"));
            }
            finally { typeof(ClientBootstrap).GetField("connection", flags).SetValue(bootstrap, null); }
        }

        [Test]
        public void DefenseSoundUsesVarcoClipWithoutSpatialDirection()
        {
            var audio = root.GetComponent<CombatAudio>();
            audio.Initialize();
            audio.DefenseAlert();
            var sources = (AudioSource[])typeof(CombatAudio).GetField("sources",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(audio);
            Assert.That(audio.Catalog, Is.Not.Null);
            Assert.That(sources[0].clip, Is.SameAs(audio.Catalog.Find("own_base_under_attack_alert")));
            Assert.That(sources[0].clip.name, Is.EqualTo("own_base_under_attack_alert"));
            Assert.That(sources[0].spatialBlend, Is.Zero);
            Assert.That(sources[0].transform.position, Is.EqualTo(Vector3.zero));
            audio.Clear();
        }

        [Test]
        public void SpatialLoopUpdatesAndStopsWithObservation()
        {
            var audio = root.GetComponent<CombatAudio>();
            audio.Initialize();
            var entity = new ObservedEntityId(ObservedEntityKind.Building, 42);
            audio.SetLoop(entity, "collector_running_loop", Vector3.one);
            var loop = root.transform.Find("Battle Loop 0").GetComponent<AudioSource>();
            var expected = audio.Catalog.Find("collector_running_loop");
            Assert.That(expected, Is.Not.Null);
            Assert.That(loop.clip, Is.SameAs(expected));
            Assert.That(loop.spatialBlend, Is.EqualTo(1f));
            Assert.That(loop.loop, Is.True);
            audio.SetLoop(entity, "collector_running_loop", Vector3.right);
            Assert.That(loop.transform.position, Is.EqualTo(Vector3.right));
            Assert.That(root.transform.Find("Battle Loop 1"), Is.Null);
            audio.Volumes(.5f, .4f, .6f, false, true, false);
            Assert.That(loop.volume, Is.Zero);
            audio.Forget(entity);
            Assert.That(loop.clip, Is.Null);
            Assert.That(loop.isPlaying, Is.False);
        }

        private T Field<T>(string name) => (T)typeof(CombatHud)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
    }
}
