using System;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Input;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    /// <summary>실제 플레이 프리팹에서 서버가 확정한 순번과 분대 칸의 강조를 확인한다.</summary>
    public sealed class QuickTransferFeedbackTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void OnlyOwnedConfirmedDispatchHighlightsItsOriginalDestination()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var hud = root.GetComponentInChildren<CombatHud>(true);
            var bootstrap = root.GetComponent<ClientBootstrap>();
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.PlayerId)).SetValue(connection, 1);
                SetField("connection", connection);
                SetField("prediction", new MovementPrediction(rules));
                SetField("timeline", new SnapshotTimeline(4));
                var ui = new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/_Project/Settings/UI/LegionUiSDF.asset")) { ReduceMotion = true };
                hud.Configure(document, rules);
                hud.BuildObservatory(ui, rules, root.GetComponent<ElementalVisuals>());
                var buttons = (Button[])typeof(CombatHud).GetField("squadButtons", Hidden).GetValue(hud);
                var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), Hidden, null, new object[] { rules }, null);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.Tick)).SetValue(frame, 100L);
                var events = (NetworkEvent[])typeof(GameplayFrame).GetField("EventBuffer", Hidden).GetValue(frame);
                typeof(GameplayFrame).GetField("EventCount", Hidden).SetValue(frame, 1);
                ulong serial = 0;

                Send(1, 3);
                Send(3, 2);
                Invoke("OnCommandResponse", 1UL, CommandAdmission.Accepted);
                Invoke("OnCommandResponse", 2UL, CommandAdmission.Accepted);
                AssertNoArrival();

                Observe(1, owner: 2);
                Observe(2, amount: 0);
                Observe(4);
                AssertNoArrival();

                Observe(1);
                Assert.That(Arrival().transform.parent, Is.EqualTo(buttons[2].transform));
                hud.ClearQuickTransferEffect();
                Observe(1);
                AssertNoArrival();

                Observe(2, kind: SimEventKind.CommandRejected, detail: (int)CommandFailure.Busy, amount: 0);
                Observe(2);
                AssertNoArrival();

                Send(1, 2);
                Invoke("OnCommandResponse", 3UL, CommandAdmission.RateLimited);
                Observe(3);
                AssertNoArrival();

                Send(4, 1);
                Observe(4);
                Assert.That(Arrival().transform.parent, Is.EqualTo(buttons[0].transform));
                Send(3, 4);
                Invoke("ResetQuickTransferFeedback");
                Observe(5);
                AssertNoArrival();

                void Send(byte from, byte to) => Invoke("ApplySquadShortcut", new SquadShortcutResult(0, from, to));
                void AssertNoArrival() => Assert.That(Arrival(), Is.Null);
                LegionUiFrame Arrival() => hud.GetComponentsInChildren<LegionUiFrame>().SingleOrDefault(item => item.name == "Transfer Arrival");

                void Observe(ulong sequence, int owner = 1, float amount = 1, SimEventKind kind = SimEventKind.CommandApplied,
                    int detail = (int)CommandKind.QuickTransfer)
                {
                    var data = (SimEvent)Activator.CreateInstance(typeof(SimEvent), Hidden, null,
                        new object[] { kind, owner, 0, 0, WorldPoint.Zero, amount, detail, sequence, -1, WorldPoint.Zero,
                            false, 0, ObservedEntityKind.Unit, ObservedEntityKind.Unit, ObservedEntityKind.Unit }, null);
                    events[0] = (NetworkEvent)Activator.CreateInstance(typeof(NetworkEvent), Hidden, null,
                        new object[] { ++serial, 100L, data }, null);
                    Invoke("OnGameplay", frame);
                }
            }
            finally
            {
                SetField("connection", null);
                Object.DestroyImmediate(root);
            }

            void SetField(string name, object value) => typeof(ClientBootstrap).GetField(name, Hidden).SetValue(bootstrap, value);
            void Invoke(string name, params object[] args) => typeof(ClientBootstrap).GetMethod(name, Hidden).Invoke(bootstrap, args);
        }
    }
}
