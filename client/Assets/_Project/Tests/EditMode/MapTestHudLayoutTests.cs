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
        public void MinimapOutlineStaysRectangularWhileTrackingPerspectiveView()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), hidden, null, new object[] { rules }, null);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.SpatialReady)).SetValue(frame, true);
            hud.Apply(frame);
            hud.Map.ObserveGameplay(frame);

            var outline = hud.Map.transform.Find("Camera view outline");
            Assert.That(outline, Is.Not.Null);
            var graphic = outline.GetComponent<MaskableGraphic>();
            Assert.That(graphic.raycastTarget, Is.False);
            Assert.That(graphic.GetComponentInParent<RectMask2D>(), Is.Not.Null);
            var update = typeof(CombatHud).GetMethod("LateUpdate", hidden);
            var populate = graphic.GetType().GetMethod("OnPopulateMesh", hidden, null, new[] { typeof(VertexHelper) }, null);
            Rect ReadOutline()
            {
                update.Invoke(hud, null);
                using var vertices = new VertexHelper();
                populate.Invoke(graphic, new object[] { vertices });
                Assert.That(vertices.currentVertCount, Is.GreaterThan(0));
                UIVertex vertex = default;
                var points = new Vector2[vertices.currentVertCount];
                Vector2 min = Vector2.positiveInfinity;
                Vector2 max = Vector2.negativeInfinity;
                for (int i = 0; i < points.Length; i++)
                {
                    vertices.PopulateUIVertex(ref vertex, i);
                    points[i] = vertex.position;
                    min = Vector2.Min(min, points[i]);
                    max = Vector2.Max(max, points[i]);
                }
                CollectionAssert.IsSubsetOf(new[] { min, max, new Vector2(min.x, max.y), new Vector2(max.x, min.y) }, points);
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }

            UnityEngine.Camera camera = root.GetComponent<ElementalVisuals>().TargetCamera;
            camera.orthographic = false;
            camera.fieldOfView = 50;
            camera.aspect = 16f / 9;
            var center = new Vector3(rules.MapSize * .5f, 0, rules.MapSize * .5f);
            var offset = new Vector3(0, 40, -20);
            camera.transform.SetPositionAndRotation(center + offset, Quaternion.LookRotation(-offset));
            Rect initial = ReadOutline();

            const float panDistance = 50;
            center.x += panDistance;
            camera.transform.position += Vector3.right * panDistance;
            Rect panned = ReadOutline();
            float expectedOffset = hud.Map.rectTransform.rect.width * panDistance / rules.MapSize;
            Assert.That(panned.center.x - initial.center.x, Is.EqualTo(expectedOffset).Within(.02f));
            Assert.That(panned.size.x, Is.EqualTo(initial.size.x).Within(.02f));

            camera.transform.position = center + offset * .5f;
            Rect zoomed = ReadOutline();
            Assert.That(zoomed.size.x, Is.LessThan(panned.size.x));
            Assert.That(zoomed.size.y, Is.LessThan(panned.size.y));

            camera.transform.position = offset * .5f;
            Rect clipped = ReadOutline();
            Assert.That(clipped.xMin, Is.EqualTo(graphic.rectTransform.rect.xMin).Within(.02f));
            Assert.That(clipped.yMin, Is.EqualTo(graphic.rectTransform.rect.yMin).Within(.02f));
            Assert.That(clipped.width, Is.LessThan(zoomed.width));

            hud.Map.ResetMap();
            using var cleared = new VertexHelper();
            populate.Invoke(graphic, new object[] { cleared });
            Assert.That(cleared.currentVertCount, Is.Zero);
        }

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
        public void ManagementShortcutsFollowTheSavedKeysAndHudLabels()
        {
            map.parent.gameObject.SetActive(true);
            var inputTest = new InputTestFixture();
            inputTest.Setup();
            try
            {
                Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
                void ReadKeyboard(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    InputSystem.Update();
                    hud.HandleManagementShortcuts();
                }

                ReadKeyboard(Key.Q);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Training));

                ReadKeyboard(Key.E);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));

                var controls = new ControlBindings();
                Assert.That(controls.TrySet(ControlBindings.Training, Key.F6, out _), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Construction, Key.F7, out _), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Rally, Key.Q, out _), Is.True);
                hud.ApplyPreferences(controls, 100);
                Assert.That(deck.Find("Observatory commands/양성/Action key").GetComponent<TMP_Text>().text,
                    Is.EqualTo(controls.Label(ControlBindings.Training)));
                Assert.That(deck.Find("Observatory commands/건설/Action key").GetComponent<TMP_Text>().text,
                    Is.EqualTo(controls.Label(ControlBindings.Construction)));

                ReadKeyboard(Key.Q);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
                ReadKeyboard(Key.E);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
                ReadKeyboard(Key.F6);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Training));
                ReadKeyboard();
                ReadKeyboard(Key.F6);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.None));
                ReadKeyboard(Key.F7);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
                ReadKeyboard();
                ReadKeyboard(Key.F7);
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.None));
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
                hud.HandleManagementShortcuts();
                Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Construction));
                const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                var panel = (ConstructionPanel)typeof(CombatHud).GetField("construction", Hidden).GetValue(hud);
                Button FindButton(string name) =>
                    Array.Find(panel.Window.GetComponentsInChildren<Button>(true), button => button.name == name);

                Button cancel = FindButton("배치 취소");
                Assert.That(cancel.isActiveAndEnabled, Is.False);
                var lockedTower = FindButton("에너지 수호 위성");
                lockedTower.OnPointerClick(new UnityEngine.EventSystems.PointerEventData(null)
                    { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left });
                Assert.That(((TMP_Text)typeof(CombatHud).GetField("battlefieldAlert", Hidden).GetValue(hud)).text,
                    Is.EqualTo("원시핵을 업그레이드하세요."));
                Assert.That(cancel.isActiveAndEnabled, Is.False);
                var hovered = typeof(ConstructionPanel).GetField("hovered", Hidden);
                var refresh = typeof(ConstructionPanel).GetMethod("RefreshDetail", Hidden);
                var details = Array.Find(panel.Window.GetComponentsInChildren<TMP_Text>(true),
                    label => label.name == "Facility description");
                hovered.SetValue(panel, BuildingKind.Dome);
                refresh.Invoke(panel, null);
                Assert.That(details.text, Does.Contain("본진을 보호"));
                hovered.SetValue(panel, null);
                refresh.Invoke(panel, null);

                int requests = 0;
                int element = -1;
                BuildingKind kind = BuildingKind.Base;
                hud.BuildRequested += (building, x, z, requestedElement) =>
                {
                    requests++;
                    kind = building;
                    element = requestedElement;
                };
                Button tower = FindButton("자연 수호 위성");
                Assert.That(tower.interactable, Is.True);
                tower.onClick.Invoke();
                Assert.That(cancel.isActiveAndEnabled && cancel.interactable, Is.True);
                Button fire = FindButton("위성 원소 불");
                Assert.That(fire.isActiveAndEnabled && fire.interactable, Is.True);
                Assert.That(requests, Is.Zero);
                var mouse = InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                inputTest.Set(mouse.position, new Vector2(600, 400));
                inputTest.Press(mouse.rightButton);
                Assert.That(mouse.rightButton.wasPressedThisFrame, Is.True);
                var bootstrap = root.GetComponent<ClientBootstrap>();
                typeof(ClientBootstrap).GetMethod("HandleWorldRightClick", Hidden).Invoke(bootstrap, new object[] { true, false });
                var squads = (SquadControlState)typeof(ClientBootstrap).GetField("squadControl", Hidden).GetValue(bootstrap);
                Assert.That(squads.TryTakePoint(out _, out _, out _), Is.False);
                Assert.That(cancel.isActiveAndEnabled, Is.False);
                inputTest.Release(mouse.rightButton);
                fire.onClick.Invoke();
                Assert.That(cancel.isActiveAndEnabled, Is.False);
                Assert.That(requests, Is.Zero);
                tower.onClick.Invoke();
                Assert.That(cancel.isActiveAndEnabled, Is.True);
                FindButton("포집기").onClick.Invoke();
                Assert.That(cancel.isActiveAndEnabled, Is.True);
                Assert.That(fire.isActiveAndEnabled, Is.False);
                tower.onClick.Invoke();
                Assert.That(fire.isActiveAndEnabled, Is.True);
                typeof(ConstructionPanel).GetMethod("PlaceAtPointer", Hidden).Invoke(panel,
                    new object[] { root.GetComponent<ElementalVisuals>(), BuildingKind.NatureTower,
                        new Ray(new Vector3(110, 10, 100), Vector3.down), true });
                Assert.That(requests, Is.EqualTo(1));
                Assert.That(kind, Is.EqualTo(BuildingKind.NatureTower));
                Assert.That(element, Is.EqualTo(rules.ElementIndex("fire")));
                Assert.That(cancel.isActiveAndEnabled, Is.False);
            }
            finally { inputTest.TearDown(); }
        }
    }
}
