using System;
using System.Reflection;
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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestHudLayoutTests
    {
        private GameObject root;
        private CombatHud hud;
        private GameRules rules;
        private RectTransform map, deck;

        [SetUp]
        public void BuildTacticalProfile()
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            hud = root.GetComponentInChildren<CombatHud>(true);
            var settings = new SerializedObject(hud);
            SerializedProperty useFrame = settings.FindProperty("useElementalHudFrame");
            Assert.That(useFrame.boolValue, Is.False);
            useFrame.boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();

            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(document);
            var ui = new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/_Project/Settings/UI/LegionUiSDF.asset"));
            hud.Configure(document, rules);
            hud.BuildObservatory(ui, rules, root.GetComponent<ElementalVisuals>());
            map = (RectTransform)hud.Map.transform.parent.parent;
            deck = (RectTransform)map.parent.Find("Command deck");
        }

        [TearDown]
        public void DestroyProfile() => Object.DestroyImmediate(root);

        [Test]
        public void TacticalHudKeepsTheSquadsCenteredAndMovesBaseFocusToTheMap()
        {
            var resources = (RectTransform)map.parent.Find("Resources");
            var basePanel = (RectTransform)map.parent.Find("Base health");
            var squadPanel = (RectTransform)deck.Find("Squad commands");
            var actions = (RectTransform)deck.Find("Observatory commands");
            foreach (RectTransform panel in new[] { resources, basePanel, map })
            {
                Assert.That(panel.GetComponent<TacticalHudFrame>(), Is.Not.Null);
                Assert.That(panel.GetComponent<CanvasRenderer>(), Is.Not.Null);
            }
            Assert.That(resources.anchorMin, Is.EqualTo(Vector2.up));
            Assert.That(basePanel.anchorMin, Is.EqualTo(Vector2.one));
            Assert.That(resources.anchoredPosition.y, Is.EqualTo(basePanel.anchoredPosition.y));
            Assert.That(hud.Map.rectTransform.rect.width, Is.EqualTo(hud.Map.rectTransform.rect.height));
            Assert.That(map.rect.height, Is.GreaterThan(map.rect.width));
            Assert.That(map.anchoredPosition.y, Is.EqualTo(deck.anchoredPosition.y));
            Assert.That(deck.rect.height, Is.LessThan(map.rect.height));
            Assert.That(hud.ElementalMapBounds.size, Is.EqualTo(map.anchoredPosition + map.rect.size));
            Assert.That(squadPanel.anchorMin, Is.EqualTo(new Vector2(.5f, 0)));
            Assert.That(squadPanel.anchoredPosition.x, Is.Zero);
            Assert.That((deck.rect.width + squadPanel.rect.width) * .5f,
                Is.LessThan(deck.rect.width + actions.anchoredPosition.x - actions.rect.width));
            Assert.That(actions.rect.height, Is.EqualTo(squadPanel.rect.height));
            Assert.That(map.GetComponentInChildren<MapTestMinimapResize>(true), Is.Not.Null);
            Assert.That(map.GetComponent<TacticalHudFrame>().CornerLength, Is.Zero);
            Assert.That(map.rect.width - hud.Map.rectTransform.rect.width, Is.LessThan(10));

            bool focusedBase = false;
            hud.BaseFocusRequested += () => focusedBase = true;
            var focus = map.Find("B").GetComponent<Button>();
            var recall = map.Find("Recall").GetComponent<Button>();
            Assert.That(focus.GetComponent<LegionUiFrame>().color, Is.EqualTo(Color.clear));
            Assert.That(recall.GetComponent<LegionUiFrame>().color, Is.EqualTo(Color.clear));
            Assert.That(focus.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("B"));
            Assert.That(recall.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("R"));
            focus.onClick.Invoke();
            Assert.That(focusedBase, Is.True);
            Assert.That(basePanel.Find("B"), Is.Null);
            actions.Find("양성").GetComponent<Button>().onClick.Invoke();
            Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Training));
            actions.Find("건설").GetComponent<Button>().onClick.Invoke();
            Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
        }

        [Test]
        public void MainElementOnlyChangesTheEmblemAndRecallStillRequiresOneJoinedFieldSquad()
        {
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { rules }, null);
            typeof(GameplayFrame).GetProperty("Tick").SetValue(frame, 100L);
            typeof(GameplayFrame).GetProperty("PlayerId").SetValue(frame, 1);
            var mainElement = typeof(GameplayFrame).GetProperty("MainElement");
            var squads = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(frame);
            squads[1] = new SquadView(2, new System.Numerics.Vector2(100, 100), default, default, default,
                SquadOrderKind.Hold, 0, 3, 0, 0);

            byte requested = 0;
            int recalls = 0;
            hud.SquadSelected += mask => requested = mask;
            hud.RecallRequested += () => recalls++;
            var slots = deck.Find("Squad commands").GetComponentsInChildren<Button>(true);
            var recall = map.Find("Recall").GetComponent<Button>();

            mainElement.SetValue(frame, rules.ElementIndex("fire"));
            hud.Apply(frame);
            var emblem = map.parent.Find("Primary element").GetComponent<Image>();
            Assert.That(emblem.sprite.name, Is.EqualTo("fire"));
            slots[1].onClick.Invoke();
            Assert.That(requested, Is.EqualTo(2));
            hud.SelectSquad(requested);
            Assert.That(hud.TryGetRecall(out byte squad) && squad == 2, Is.True);
            Color selected = slots[1].targetGraphic.color;
            var originalFrame = slots[1].targetGraphic;

            mainElement.SetValue(frame, rules.ElementIndex("water"));
            hud.Apply(frame);
            Assert.That(emblem.sprite.name, Is.EqualTo("water"));
            Assert.That(slots[1].targetGraphic, Is.SameAs(originalFrame));
            Assert.That(slots[1].targetGraphic.color, Is.EqualTo(selected));
            Assert.That(recall.interactable, Is.True);
            recall.onClick.Invoke();
            Assert.That(recalls, Is.EqualTo(1));
            foreach (byte mask in new byte[] { 1, 7, 8 })
            {
                hud.SelectSquad(mask);
                Assert.That(recall.interactable, Is.False);
                recall.onClick.Invoke();
            }
            Assert.That(recalls, Is.EqualTo(1));
            mainElement.SetValue(frame, rules.ElementIndex("gravity"));
            hud.Apply(frame);
            Assert.That(emblem.enabled, Is.False);
        }

        [Test]
        public void ManagementShortcutsFollowTheCardsAndYieldToExistingBindings()
        {
            map.parent.gameObject.SetActive(true);
            var inputTest = new InputTestFixture();
            inputTest.Setup();
            try
            {
                Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                InputSystem.Update();
                hud.HandleMapTestActionShortcuts(keyboard);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Training));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                InputSystem.Update();
                hud.HandleMapTestActionShortcuts(keyboard);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));

                var controls = new ControlBindings();
                Assert.That(controls.TrySet(ControlBindings.Rally, Key.Q, out _), Is.True);
                hud.ApplyPreferences(controls, 100);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                InputSystem.Update();
                hud.HandleMapTestActionShortcuts(keyboard);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
            }
            finally { inputTest.TearDown(); }
        }

        [Test]
        public void TacticalConstructionOpensWithEAndPlacesTheChosenTowerElement()
        {
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { rules }, null);
            typeof(GameplayFrame).GetProperty("Tick").SetValue(frame, 1L);
            typeof(GameplayFrame).GetProperty("PlayerId").SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty("BaseLevel").SetValue(frame, 2);
            typeof(GameplayFrame).GetProperty("CoreBalance").SetValue(frame,
                Convert.ChangeType(187, typeof(GameplayFrame).GetProperty("CoreBalance").PropertyType));
            typeof(GameplayFrame).GetProperty("SpatialReady").SetValue(frame, true);
            typeof(GameplayFrame).GetProperty("BasePosition").SetValue(frame, new System.Numerics.Vector2(100, 100));
            typeof(GameplayFrame).GetProperty("MainElement").SetValue(frame, rules.ElementIndex("water"));
            hud.Apply(frame);

            var inputTest = new InputTestFixture();
            inputTest.Setup();
            try
            {
                Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                InputSystem.Update();
                hud.HandleMapTestActionShortcuts(keyboard);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
                const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                var panel = (ConstructionPanel)typeof(CombatHud).GetField("construction", Hidden).GetValue(hud);
                Button FindButton(string name) =>
                    Array.Find(panel.Window.GetComponentsInChildren<Button>(true), button => button.name == name);

                Assert.That(FindButton("에너지 수호 위성").interactable, Is.False);
                Button tower = FindButton("자연 수호 위성");
                Assert.That(tower.interactable, Is.True);
                tower.onClick.Invoke();
                Button fire = FindButton("위성 원소 불");
                Assert.That(fire.isActiveAndEnabled && fire.interactable, Is.True);
                fire.onClick.Invoke();
                var hovered = typeof(ConstructionPanel).GetField("hovered", Hidden);
                var refresh = typeof(ConstructionPanel).GetMethod("RefreshDetail", Hidden);
                var details = Array.Find(panel.Window.GetComponentsInChildren<TMP_Text>(true),
                    label => label.name == "Facility description");
                hovered.SetValue(panel, BuildingKind.Dome);
                refresh.Invoke(panel, null);
                Assert.That(details.text, Does.Contain("본진을 보호"));
                hovered.SetValue(panel, null);
                refresh.Invoke(panel, null);
                Button place = FindButton("배치 시작");
                Assert.That(place.isActiveAndEnabled && place.interactable, Is.True);

                int requests = 0;
                int element = -1;
                BuildingKind kind = BuildingKind.Base;
                hud.BuildRequested += (building, x, z, requestedElement) =>
                {
                    requests++;
                    kind = building;
                    element = requestedElement;
                };
                place.onClick.Invoke();
                Assert.That(place.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("배치 취소"));
                Assert.That(requests, Is.Zero);
                Assert.That(hud.CancelConstruction(), Is.True);
                Assert.That(place.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("배치 시작"));
                place.onClick.Invoke();
                typeof(ConstructionPanel).GetMethod("PlaceAtPointer", Hidden).Invoke(panel,
                    new object[] { root.GetComponent<ElementalVisuals>(), BuildingKind.NatureTower,
                        new Ray(new Vector3(110, 10, 100), Vector3.down), true });
                Assert.That(requests, Is.EqualTo(1));
                Assert.That(kind, Is.EqualTo(BuildingKind.NatureTower));
                Assert.That(element, Is.EqualTo(rules.ElementIndex("fire")));
            }
            finally { inputTest.TearDown(); }
        }
    }
}
