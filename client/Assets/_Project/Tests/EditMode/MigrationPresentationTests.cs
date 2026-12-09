using System.Reflection;
using System.Linq;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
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
using UnityEngine.UI;
using Point = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    public sealed class MigrationPresentationTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase(MigrationPhase.Recovering)]
        [TestCase(MigrationPhase.Resyncing)]
        public void MigrationClearsPendingFacilityUpgrade(MigrationPhase phase)
        {
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var bootstrap = root.GetComponent<ClientBootstrap>();
            var hud = root.GetComponentInChildren<CombatHud>(true);
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            try
            {
                hud.Configure(document, rules);
                hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());
                Set(bootstrap, "connection", connection);
                Set(bootstrap, "inputBlocked", true);
                Set(bootstrap, "pendingConstruction", 8UL);
                var frame = (GameplayFrame)System.Activator.CreateInstance(typeof(GameplayFrame), PrivateInstance,
                    null, new object[] { rules }, null);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 2);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 100L);
                var panel = typeof(CombatHud).GetField("construction", PrivateInstance).GetValue(hud);
                var cards = typeof(ConstructionPanel).GetField("worldInfo", PrivateInstance).GetValue(panel);
                var tooltip = (BuildingTooltip)typeof(WorldInfoCards).GetField("buildings", PrivateInstance).GetValue(cards);
                var building = new BuildingView(8, 1, BuildingKind.Collector, Point.Zero, 2);
                var action = root.GetComponentsInChildren<Button>(true).Single(button => button.name == "시설 업그레이드 1");

                tooltip.ShowWorld(building, 100L, Vector2.zero, frame, true);
                hud.ConstructionResult("업그레이드 명령 확인 중…", pending: true);
                tooltip.ShowWorld(building, 100L, Vector2.zero, frame, true);
                Assert.That(action.interactable, Is.False);
                typeof(ClientBootstrap).GetMethod("OnMigration", PrivateInstance).Invoke(bootstrap,
                    new object[] { new HostMigrationNotice(phase, 1, 100, false, "fixture") });
                Assert.That(typeof(ClientBootstrap).GetField("pendingConstruction", PrivateInstance).GetValue(bootstrap), Is.EqualTo(0UL));

                tooltip.ShowWorld(building, 100L, Vector2.zero, frame, true);
                Assert.That(action.interactable, Is.True);
            }
            finally
            {
                Set(bootstrap, "connection", null);
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(MigrationPhase.Recovering)]
        [TestCase(MigrationPhase.Resyncing)]
        public void RecoveredMovementWaitsForTheReadyStateAndStopsOnlyRestoredDirectionOrders(MigrationPhase phase)
        {
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            var settings = new NetworkSettings(document);
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, settings);
            try
            {
                var hud = root.GetComponentInChildren<CombatHud>(true);
                hud.Configure(document, rules);
                hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                Set(bootstrap, "rules", rules);
                Set(bootstrap, "settings", settings);
                Set(bootstrap, "connection", connection);
                var controls = (SquadControlState)typeof(ClientBootstrap).GetField("squadControl", PrivateInstance).GetValue(bootstrap);
                controls.NextDirect(true, out _);
                var orders = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", PrivateInstance).GetValue(connection.Gameplay.State);
                orders[1] = new SquadView(2, new Point(100), Point.UnitX, Point.UnitX, default, SquadOrderKind.MoveDir, 4, 1, 0, 0);
                orders[2] = new SquadView(3, new Point(100), Point.UnitY, Point.UnitY, new Point(110), SquadOrderKind.MoveTo, 5, 1, 0, 0);
                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", PrivateInstance).GetValue(connection);
                var migrate = typeof(ClientBootstrap).GetMethod("OnMigration", PrivateInstance);
                migrate.Invoke(bootstrap, new object[] { new HostMigrationNotice(phase, 1, 100, false, "fixture") });
                Assert.That(writer.Length, Is.Zero, "이동 요청은 서버 연결이 복구되기 전에 보내지 않습니다.");

                migrate.Invoke(bootstrap, new object[] { new HostMigrationNotice(MigrationPhase.None, 1, 100, false, "fixture") });
                var tick = typeof(ClientBootstrap).GetMethod("TickMovement", PrivateInstance);
                tick.Invoke(bootstrap, new object[] { Point.Zero, rules.DeltaTime });
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var stop), Is.True);
                Assert.That(stop.Kind, Is.EqualTo(CommandKind.MoveDir));
                Assert.That(stop.SquadMask, Is.EqualTo(2), "기존 지점 이동을 정지하지 않습니다.");
                Assert.That(stop.Direction, Is.EqualTo(Point.Zero));
            }
            finally
            {
                Set(bootstrap, "connection", null);
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(MigrationPhase.Recovering)]
        [TestCase(MigrationPhase.Resyncing)]
        public void MigrationKeepsOnlyTheLastObservedUnitsOnScreen(MigrationPhase phase)
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            var document = new GameDataDocument(data.text);
            var rules = new GameRules(document);
            var settings = new NetworkSettings(document);
            var setup = new WorldSetup();
            var center = new Point(840, 840);
            setup.Players.Add(new PlayerSpawn(1, "water", center - new Point(30, 0), center, 3));
            setup.Players.Add(new PlayerSpawn(2, "fire", center + new Point(30, 0), center + new Point(4, 0), 3));
            setup.Units.Add(new UnitSpawn(1, "water", center - new Point(4, 0)));
            setup.Units.Add(new UnitSpawn(2, "earth", center + new Point(4, 0)));
            var world = new SimulationWorld(rules, setup, 1);
            WorldView view = world.GetView(1);
            var writer = new NetDataWriter();
            Protocol.WriteUnits(writer, view, rules.MapSize, 0);
            var units = new UnitSnapshotAssembler(rules);
            Assert.That(units.TryAccept(new NetDataReader(writer.CopyData())), Is.True);
            var timeline = new SnapshotTimeline(4);
            timeline.Push(units);
            var enemy = view.Units[1];
            Assert.That(enemy.OwnerId, Is.EqualTo(2));
            Protocol.WritePose(writer, view);
            Assert.That(Protocol.TryReadPose(new NetDataReader(writer.CopyData()), rules, out var pose), Is.True);
            var prediction = new MovementPrediction(rules);
            prediction.Reconcile(pose);

            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, settings);
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.PlayerId)).SetValue(connection, 1);
                typeof(ClientConnection).GetMethod("AcceptMigration", PrivateInstance)
                    .Invoke(connection, new object[] { new HostMigrationNotice(phase, 1, view.Tick, false, "fixture") });
                Set(bootstrap, "ready", true);
                Set(bootstrap, "displayedState", ConnectionState.Connected);
                Set(bootstrap, "inputBlocked", true);
                Set(bootstrap, "connection", connection);
                Set(bootstrap, "prediction", prediction);
                Set(bootstrap, "timeline", timeline);
                var presentation = root.GetComponent<LegionPresentation>();
                Set(presentation, "showGrid", true);
                presentation.ValidateReferences();
                var markers = (ParticleSystem)new SerializedObject(presentation).FindProperty("markers").objectReferenceValue;
                MethodInfo update = typeof(ClientBootstrap).GetMethod("Update", PrivateInstance);

                // 흰 분대 중심 원은 대장이 대신하므로 바닥 마커는 관측한 원소 수와 같다.
                update.Invoke(bootstrap, null);
                Assert.That(markers.particleCount, Is.EqualTo(2));
                timeline.Forget(enemy.Id, view.Tick);
                update.Invoke(bootstrap, null);
                Assert.That(markers.particleCount, Is.EqualTo(1));
                Assert.That(connection.SentPayloadBytes, Is.Zero);
            }
            finally
            {
                Set(bootstrap, "connection", null);
                Object.DestroyImmediate(root);
            }
        }

        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    }
}
