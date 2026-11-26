using System.Reflection;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    public sealed class MatchOpeningHudTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void OpeningKeepsTheFirstObservationHiddenUntilTheHudHandoff()
        {
            var document = LoadDocument();
            var rules = new GameRules(document);
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            try
            {
                var hud = root.GetComponentInChildren<CombatHud>(true);
                hud.Configure(document, rules);
                hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());
                var content = (GameObject)new SerializedObject(hud).FindProperty("content").objectReferenceValue;

                hud.SetOpeningHidden(true);
                hud.Apply(connection.Gameplay.State);
                Assert.That(content.activeSelf, Is.False);
                hud.SetOpeningHidden(false);
                Assert.That(content.activeSelf, Is.True, "다음 서버 관측을 기다리지 않고 HUD에 첫 관측이 표시됩니다.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScheduledOpeningUnlocksInputAtTheEstimatedServerFinish(bool resumed)
        {
            var document = LoadDocument();
            using var connection = new ClientConnection(new GameRules(document), new NetworkSettings(document));
            var root = new GameObject("Opening input test");
            root.SetActive(false);
            try
            {
                var bootstrap = root.AddComponent<ClientBootstrap>();
                typeof(ClientBootstrap).GetField("connection", Hidden).SetValue(bootstrap, connection);
                typeof(ClientBootstrap).GetField("displayedState", Hidden).SetValue(bootstrap, ConnectionState.Connected);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.Resumed)).SetValue(connection, resumed);
                var acceptsInput = typeof(ClientBootstrap).GetMethod("AcceptsGameplayInput", Hidden);

                long now = MatchOpeningProtocol.NowMilliseconds;
                void State(MatchOpeningPhase phase, long start = 0) =>
                    typeof(ClientConnection).GetProperty(nameof(ClientConnection.Opening)).SetValue(connection,
                        new MatchOpeningState(1, phase, now, start));

                State(MatchOpeningPhase.Preparing);
                Assert.That(acceptsInput.Invoke(bootstrap, new object[] { true }), Is.False);
                Assert.That(bootstrap.CanShowDashboard, Is.EqualTo(resumed));

                State(MatchOpeningPhase.Scheduled, now + 5000);
                Assert.That(acceptsInput.Invoke(bootstrap, new object[] { true }), Is.False);

                State(MatchOpeningPhase.Scheduled, now - MatchOpeningProtocol.DurationMilliseconds - 5000);
                Assert.That(acceptsInput.Invoke(bootstrap, new object[] { true }), Is.True);
                Assert.That(bootstrap.CanShowDashboard, Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameDataDocument LoadDocument() => new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
            "Packages/com.elementallegion.shared/Data/gamedata.json").text);
    }
}
