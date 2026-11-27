using System;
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
using UnityEngine.UI;
using Object = UnityEngine.Object;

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
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EvacuationCanBeRequestedWithoutASiegeFromHudOrKeyboardHandler(bool click)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
            var connectionField = typeof(ClientBootstrap).GetField("connection", flags);
            connectionField.SetValue(bootstrap, connection);
            typeof(ClientBootstrap).GetField("rules", flags).SetValue(bootstrap, rules);
            var frame = connection.Gameplay.State;
            SetFrame("Tick", 100L);
            SetFrame("SpatialReady", true);
            SetFrame("BaseLevel", 1);
            var send = typeof(ClientBootstrap).GetMethod("Evacuate", flags);
            System.Action request = () => send.Invoke(bootstrap, null);
            hud.EvacuationRequested += request;
            try
            {
                var button = Field<Button>("evacuationStart");
                hud.ObserveEvacuation(frame);
                Assert.That(button.interactable, Is.True);
                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Does.Contain("[T]"));
                if (click) button.onClick.Invoke();
                else send.Invoke(bootstrap, null);
                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", flags).GetValue(connection);
                Assert.That(writer.Length, Is.EqualTo(9));
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var command), Is.True);
                Assert.That(command.Kind, Is.EqualTo(CommandKind.Evacuate));
                Assert.That(command.Sequence, Is.EqualTo(1));

                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("철수 취소 [T]"));
                typeof(ClientBootstrap).GetMethod("OnCommandResponse", flags).Invoke(bootstrap,
                    new object[] { 1UL, CommandAdmission.RateLimited });
                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("양자 철수 [T]"));
                Assert.That(button.IsInteractable(), Is.True);
                button.onClick.Invoke();
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out command), Is.True);
                Assert.That(command.Kind, Is.EqualTo(CommandKind.Evacuate));
                Assert.That(command.Sequence, Is.EqualTo(2));

                SetFrame("Evacuation", new EvacuationView(0, 0, 100 + rules.EvacuationCastTicks, false));
                hud.ObserveEvacuation(frame);
                Assert.That(Field<TMP_Text>("evacuationStatus").text, Does.Contain("3.0"));
                Assert.That(button.interactable, Is.True);
                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("철수 취소 [T]"));
                SetFrame("Evacuation", new EvacuationView(0, 0, 0, true));
                Assert.That(hud.ObserveEvacuation(frame), Is.True);
                Assert.That(button.interactable, Is.False);
                Assert.That(Field<TMP_Text>("evacuationStatus").text, Does.Contain("완료"));
            }
            finally
            {
                hud.EvacuationRequested -= request;
                connectionField.SetValue(bootstrap, null);
            }

            void SetFrame(string property, object value) =>
                typeof(GameplayFrame).GetProperty(property).SetValue(frame, value);
        }

        [Test]
        public void CompletedSquadRecallLetsEvacuationReachTheServerAgain()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            var type = typeof(ClientBootstrap);
            var connectionField = type.GetField("connection", flags);
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                connectionField.SetValue(bootstrap, connection);
                type.GetField("rules", flags).SetValue(bootstrap, rules);
                type.GetField("prediction", flags).SetValue(bootstrap, new MovementPrediction(rules));
                type.GetField("timeline", flags).SetValue(bootstrap, new SnapshotTimeline(4));
                type.GetField("recallCommand", flags).SetValue(bootstrap, 1UL);
                type.GetField("sequence", flags).SetValue(bootstrap, 1UL);
                var frame = connection.Gameplay.State;
                SetFrame("Tick", 100L);
                SetFrame("SpatialReady", true);
                SetFrame("BaseLevel", 1);
                SetFrame("RecallSquad", (byte)1);
                SetFrame("RecallEndTick", 100L + rules.RecallCastTicks);
                SetEvent(frame, 1UL, CommandKind.Recall);
                var receive = type.GetMethod("OnGameplay", flags);
                receive.Invoke(bootstrap, new object[] { frame });
                type.GetMethod("Evacuate", flags).Invoke(bootstrap, null);
                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", flags).GetValue(connection);
                Assert.That(writer.Length, Is.Zero);

                SetFrame("Tick", frame.RecallEndTick);
                SetFrame("RecallSquad", (byte)0);
                SetFrame("RecallEndTick", 0L);
                typeof(GameplayFrame).GetField("EventCount", flags).SetValue(frame, 0);
                receive.Invoke(bootstrap, new object[] { frame });
                type.GetMethod("Evacuate", flags).Invoke(bootstrap, null);
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var sent), Is.True);
                Assert.That(sent.Kind, Is.EqualTo(CommandKind.Evacuate));
                Assert.That(sent.Sequence, Is.EqualTo(2));

                void SetFrame(string property, object value) => typeof(GameplayFrame).GetProperty(property).SetValue(frame, value);
            }
            finally { connectionField.SetValue(bootstrap, null); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepeatedEvacuationInputCancelsPendingOrActiveCastAndAllowsRetry(bool casting)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            var type = typeof(ClientBootstrap);
            var connectionField = type.GetField("connection", flags);
            var press = type.GetMethod("Evacuate", flags);
            Action request = () => press.Invoke(bootstrap, null);
            hud.EvacuationRequested += request;
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.PlayerId)).SetValue(connection, 1);
                connectionField.SetValue(bootstrap, connection);
                type.GetField("rules", flags).SetValue(bootstrap, rules);
                type.GetField("prediction", flags).SetValue(bootstrap, new MovementPrediction(rules));
                type.GetField("timeline", flags).SetValue(bootstrap, new SnapshotTimeline(4));
                var frame = connection.Gameplay.State;
                SetFrame("Tick", 100L);
                SetFrame("SpatialReady", true);
                SetFrame("BaseLevel", 1);
                var respond = type.GetMethod("OnCommandResponse", flags);
                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", flags).GetValue(connection);
                var button = Field<Button>("evacuationStart");
                hud.ObserveEvacuation(frame);
                press.Invoke(bootstrap, null);
                if (casting)
                {
                    SetFrame("Evacuation", new EvacuationView(0, 0, 100 + rules.EvacuationCastTicks, false));
                    hud.ObserveEvacuation(frame);
                }
                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("철수 취소 [T]"));
                Assert.That(button.IsInteractable(), Is.True);

                if (casting) button.onClick.Invoke();
                else press.Invoke(bootstrap, null);
                AssertSent(CommandKind.CancelEvacuation, 2);
                respond.Invoke(bootstrap, new object[] { 1UL, CommandAdmission.Accepted });
                respond.Invoke(bootstrap, new object[] { 2UL, CommandAdmission.Accepted });
                Assert.That(Field<TMP_Text>("evacuationStatus").text, Does.Contain("취소 확인 중"));
                Assert.That(button.IsInteractable(), Is.False);
                press.Invoke(bootstrap, null);
                AssertSent(CommandKind.CancelEvacuation, 2);

                SetFrame("Tick", 101L);
                SetFrame("Evacuation", default(EvacuationView));
                SetEvent(frame, 2, CommandKind.CancelEvacuation);
                type.GetMethod("OnGameplay", flags).Invoke(bootstrap, new object[] { frame });
                Assert.That(Field<TMP_Text>("evacuationStatus").text, Is.EqualTo("양자 철수 시전 취소"));
                Assert.That(button.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("양자 철수 [T]"));
                Assert.That(button.IsInteractable(), Is.True);
                button.onClick.Invoke();
                AssertSent(CommandKind.Evacuate, 3);

                void SetFrame(string property, object value) => typeof(GameplayFrame).GetProperty(property).SetValue(frame, value);
                void AssertSent(CommandKind kind, ulong sequence)
                {
                    Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var sent), Is.True);
                    Assert.That((sent.Kind, sent.Sequence), Is.EqualTo((kind, sequence)));
                }
            }
            finally
            {
                hud.EvacuationRequested -= request;
                connectionField.SetValue(bootstrap, null);
            }
        }

        private static void SetEvent(GameplayFrame frame, ulong sequence, CommandKind command)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var data = (SimEvent)Activator.CreateInstance(typeof(SimEvent), flags, null,
                new object[] { SimEventKind.CommandApplied, 1, 0, 0, System.Numerics.Vector2.Zero,
                    0f, (int)command, sequence, -1, System.Numerics.Vector2.Zero, false, 0,
                    ObservedEntityKind.Unit, ObservedEntityKind.Unit, ObservedEntityKind.Unit }, null);
            var entry = (NetworkEvent)Activator.CreateInstance(typeof(NetworkEvent), flags, null,
                new object[] { sequence, frame.Tick, data }, null);
            ((NetworkEvent[])typeof(GameplayFrame).GetField("EventBuffer", flags).GetValue(frame))[0] = entry;
            typeof(GameplayFrame).GetField("EventCount", flags).SetValue(frame, 1);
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
            var audio = InitializeLegacyAudio();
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
            var audio = InitializeLegacyAudio();
            var entity = new ObservedEntityId(ObservedEntityKind.Building, 42);
            audio.SetLoop(entity, "collector_running_loop", Vector3.one);
            var loop = root.transform.Find("Battle Loop 0").GetComponent<AudioSource>();
            var expected = audio.Catalog.Find("collector_running_loop");
            Assert.That(expected, Is.Not.Null);
            Assert.That(loop.clip, Is.SameAs(expected));
            Assert.That(loop.spatialBlend, Is.EqualTo(1f));
            Assert.That(loop.loop, Is.True);
            var effects = loop.outputAudioMixerGroup;
            Assert.That(effects, Is.Not.Null);
            Assert.That(effects.name, Is.EqualTo("SFX"));
            Assert.That(effects.audioMixer.GetFloat("SFXVolume", out _), Is.True);
            Assert.That(loop.volume, Is.EqualTo(.2f).Within(.0001f));
            audio.SetLoop(entity, "collector_running_loop", Vector3.right);
            Assert.That(loop.transform.position, Is.EqualTo(Vector3.right));
            Assert.That(root.transform.Find("Battle Loop 1"), Is.Null);
            audio.Volumes(.5f, .4f, .6f, false, true, false);
            Assert.That(loop.outputAudioMixerGroup, Is.SameAs(effects));
            Assert.That(loop.volume, Is.EqualTo(.2f).Within(.0001f));
            audio.Forget(entity);
            Assert.That(loop.clip, Is.Null);
            Assert.That(loop.isPlaying, Is.False);
        }

        private CombatAudio InitializeLegacyAudio()
        {
            var audio = root.GetComponent<CombatAudio>();
            var settings = new SerializedObject(audio);
            settings.FindProperty("legacyBattlefieldSounds").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            audio.enabled = true;
            audio.Initialize();
            return audio;
        }

        private T Field<T>(string name) => (T)typeof(CombatHud)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
    }
}
