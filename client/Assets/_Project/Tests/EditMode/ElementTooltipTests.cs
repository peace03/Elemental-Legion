using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    /// <summary>소개 카드의 값과 클릭 영역을 검증한다.</summary>
    public sealed class ElementTooltipTests
    {
        private GameObject parent;
        private RenderTexture renderTarget;
        private GameRules rules;
        private string[] names;
        private ObservatoryUi ui;

        [SetUp]
        public void SetUp()
        {
            parent = new GameObject("Info card test", typeof(RectTransform));
            ((RectTransform)parent.transform).sizeDelta = new Vector2(1280, 720) / 1.1f;
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(document);
            names = rules.Elements.Select((definition, index) => (string)document.Root["elements"][index]["displayName"]).ToArray();
            ui = new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset"));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(parent);
            if (renderTarget == null) return;
            renderTarget.Release();
            Object.DestroyImmediate(renderTarget);
        }

        [Test]
        public void AllElementsFitAndWaterShowsItsThreeReactionsAndMainDiscount()
        {
            var tooltip = new ElementTooltip(ui, (RectTransform)parent.transform, rules, names, () => { });
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            int water = rules.ElementIndex("water");
            for (int element = 0; element < rules.Elements.Count; element++)
            {
                tooltip.Show(element, water);
                var card = (RectTransform)parent.transform.Find("Element info");
                Assert.That(card.gameObject.activeSelf, Is.True);
                Assert.That(CardText(card), Does.Contain(names[element]).And.Contain("최대 체력"));
                Assert.That(card.rect.height, Is.LessThanOrEqualTo(465));
            }

            tooltip.Show(water, water);
            var root = (RectTransform)parent.transform.Find("Element info");
            string text = CardText(root);
            Assert.That(text, Does.Contain("감전").And.Contain("빙결").And.Contain("증기")
                .And.Contain($"주력 양성 {rules.TrainingCost(water, water)}핵 · {rules.TrainingSeconds(water, water):0.##}초"));
            tooltip.Show(water, rules.ElementIndex("ice"));
            Assert.That(CardText(root), Does.Contain($"양성 {rules.BaseCost(water)}핵 · {rules.TrainingSeconds(water, -1):0.##}초"));
        }

        [Test]
        public void ReducedMotionLeavesFrameStatic()
        {
            var frameObject = new GameObject("Frame", typeof(RectTransform), typeof(LegionUiFrame));
            try
            {
                var frame = frameObject.GetComponent<LegionUiFrame>();
                frame.SetSurfaceMotion(true);
                frame.Pulse(true);
                Assert.That(typeof(LegionUiFrame).GetField("flareProgress", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(frame), Is.EqualTo(-1f));
            }
            finally { Object.DestroyImmediate(frameObject); }
        }

        [Test]
        public void BuildingCardProjectsInsideScreenAndRetainsSelectionOutsideView()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            tooltip.ConfigureCard(ui, () => { });
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            var building = new BuildingView(8, 1, BuildingKind.Collector, WorldPoint.Zero, 2);
            tooltip.ShowWorld(building, 0, Vector2.zero);
            tooltip.SetPinned(true);
            var cameraObject = new GameObject("Projection camera", typeof(UnityEngine.Camera));
            try
            {
                var camera = cameraObject.GetComponent<UnityEngine.Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 5;
                camera.pixelRect = new Rect(0, 0, 1280, 720);
                var card = (RectTransform)parent.transform.Find("Building tooltip");
                var marker = (RectTransform)parent.transform.Find("Selected building marker");
                foreach (float x in new[] { -5.8f, 5.8f })
                {
                    tooltip.Project(camera, new Vector3(x, 0, 10));
                    Assert.That(card.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1),
                        $"camera={camera.pixelRect} screen={camera.WorldToScreenPoint(new Vector3(x, 0, 10))} parent={((RectTransform)parent.transform).rect}");
                    Assert.That(marker.gameObject.activeSelf, Is.True);
                    Assert.That(card.anchoredPosition.x, Is.GreaterThanOrEqualTo(((RectTransform)parent.transform).rect.xMin));
                    Assert.That(card.anchoredPosition.x + card.rect.width, Is.LessThanOrEqualTo(((RectTransform)parent.transform).rect.xMax));
                }
                tooltip.Project(camera, new Vector3(100, 0, 10));
                Assert.That(card.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(card.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                Assert.That(card.gameObject.activeSelf, Is.True);
                tooltip.Project(camera, new Vector3(0, 0, 10));
                Assert.That(card.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
                Assert.That(card.Find("×").gameObject.activeSelf, Is.True);
            }
            finally { Object.DestroyImmediate(cameraObject); }
        }

        [Test]
        public void AbandonedFacilityIsShownAsStoppedAndCannotBeUpgraded()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            tooltip.ConfigureCard(ui, () => { });
            var building = new BuildingView(8, 1, BuildingKind.Collector, WorldPoint.Zero, 2, 91, 91, -1, 0, 0,
                default, 0, true);
            GameplayFrame frame = CreateFrame(building);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 3);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 999L);
            tooltip.ShowWorld(building, 0, Vector2.zero, frame, true);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            Assert.That(CardText(card), Does.Contain("철수 후 가동 정지"));
            Assert.That(card.Find("시설 업그레이드 1").GetComponent<UnityEngine.UI.Button>().interactable, Is.False);
        }

        [TestCase(BuildingKind.Collector, 1, 0L, false, true)]
        [TestCase(BuildingKind.Collector, 1, 120L, false, true)]
        [TestCase(BuildingKind.Collector, 2, 0L, false, false)]
        [TestCase(BuildingKind.Collector, 1, 0L, true, false)]
        [TestCase(BuildingKind.Base, 1, 0L, false, false)]
        public void FacilityDemolitionRequiresSelectionAndOwnership(BuildingKind kind, int owner, long constructionEnd,
            bool abandoned, bool allowed)
        {
            var requests = new List<int>();
            var cards = new WorldInfoCards(ui, (RectTransform)parent.transform, rules, names, demolishFacility: requests.Add);
            var visuals = parent.AddComponent<ElementalVisuals>();
            var building = new BuildingView(8, owner, kind, WorldPoint.Zero, 2, 27, 91, -1, 0, constructionEnd,
                abandoned: abandoned);
            GameplayFrame frame = CreateFrame(building);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            var ray = new Ray(Vector3.up * 15, Vector3.down);
            var demolition = parent.transform.Find("Building tooltip").Find("철거").GetComponent<UnityEngine.UI.Button>();

            cards.TickPointer(visuals, frame, Vector2.zero, ray, null, false);
            Assert.That(demolition.gameObject.activeSelf, Is.False);
            Assert.That(cards.ShowClickedBuilding(visuals, frame, Vector2.zero, building), Is.True);
            Assert.That(demolition.gameObject.activeSelf, Is.EqualTo(allowed));
            demolition.onClick.Invoke();
            if (!allowed)
            {
                Assert.That(requests, Is.Empty);
                return;
            }

            Assert.That(demolition.GetComponentInChildren<TMP_Text>().text, Does.Contain("50% 환급"));
            Assert.That(requests, Is.EqualTo(new[] { building.Id }));
            cards.SetResult("철거 명령 확인 중…", true);
            Assert.That(demolition.interactable, Is.False);
            demolition.onClick.Invoke();
            Assert.That(requests, Has.Count.EqualTo(1));
            cards.SetResult("지금은 철거할 수 없습니다.", false);
            Assert.That(demolition.interactable, Is.True);
        }

        [Test]
        public void BuildingCardDisplaysObservedHealthAndOnlyButtonsReceivePointer()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            tooltip.ConfigureCard(ui, () => { });
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            var building = new BuildingView(8, 1, BuildingKind.Collector, WorldPoint.Zero, 2, 27, 91, -1, 0, 120);
            tooltip.ShowWorld(building, 100, Vector2.zero);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            Assert.That(CardText(card), Does.Contain("27 / 91").And.Contain("건설 중")
                .And.Contain("생성합니다").And.Contain($"{rules.BuildingCost(building.Kind)}핵"));
            Assert.That(card.GetComponent<UnityEngine.UI.Image>().raycastTarget, Is.False);
            Assert.That(card.Find("시설 업그레이드 1").GetComponent<UnityEngine.UI.Image>().raycastTarget, Is.True);
            Assert.That(card.Find("×").gameObject.activeSelf, Is.False);
            tooltip.SetPinned(true);
            Assert.That(card.Find("×").gameObject.activeSelf, Is.True);
        }

        [Test]
        public void OwnFacilityUsesNextRankAndEnemyCardHasNoPurchase()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            var requested = (BuildingId: 0, Branch: FacilityUpgradeBranch.None, Rank: (byte)0);
            tooltip.ConfigureCard(ui, () => { }, upgradeFacility: (id, branch, rank) => requested = (id, branch, rank));
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            var building = new BuildingView(8, 1, BuildingKind.Collector, WorldPoint.Zero, 2, 91, 91, -1, 0, 0,
                new FacilityUpgradeRanks(1, 0), 160);
            GameplayFrame frame = CreateFrame(building);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 2);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            var action = card.Find("시설 업그레이드 1").GetComponent<UnityEngine.UI.Button>();
            tooltip.ShowWorld(building, 100, Vector2.zero, frame, true);
            Assert.That(CardText(card), Does.Contain("1/4단계").And.Contain("원시핵 Lv3"));
            Assert.That(action.interactable, Is.False);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 3);
            tooltip.ShowWorld(building, 100, Vector2.zero, frame, true);
            Assert.That(action.interactable, Is.True);
            action.onClick.Invoke();
            Assert.That(requested, Is.EqualTo((8, FacilityUpgradeBranch.A, (byte)2)));
            // 주기 갈래를 올린 뒤에도 생산량 갈래를 따로 살 수 있다.
            var amountAction = card.Find("시설 업그레이드 2").GetComponent<UnityEngine.UI.Button>();
            Assert.That(amountAction.gameObject.activeSelf && amountAction.interactable, Is.True);
            Assert.That(CardText(card), Does.Contain("생성 주기 1/4단계").And.Contain("생산량 0/4단계"));
            amountAction.onClick.Invoke();
            Assert.That(requested, Is.EqualTo((8, FacilityUpgradeBranch.B, (byte)1)));

            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 2);
            tooltip.ShowWorld(building, 100, Vector2.zero, frame, true);
            Assert.That(action.gameObject.activeSelf, Is.False);
            Assert.That(CardText(card), Does.Not.Contain("1/4단계"));

            var nucleus = new BuildingView(9, 2, BuildingKind.Base, WorldPoint.Zero, 6);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, rules.MaxBaseLevel);
            tooltip.ShowWorld(nucleus, 100, Vector2.zero, frame, true);
            Sprite portrait = Resources.Load<Sprite>("BattlePortraits/Facilities/Base");
            Assert.That(portrait, Is.Not.Null);
            Assert.That(card.Find("Building icon").GetComponent<UnityEngine.UI.Image>().sprite, Is.SameAs(portrait));
            Assert.That(CardText(card), Does.Contain("최대 레벨").And.Contain("인구 상한 300기"));
            Assert.That(action.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void ForgeCardBuysTheSharedMoveSpeedRankAndOtherFacilitiesHideIt()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            var requested = (BuildingId: 0, Branch: FacilityUpgradeBranch.None, Rank: (byte)0);
            tooltip.ConfigureCard(ui, () => { }, upgradeFacility: (id, branch, rank) => requested = (id, branch, rank));
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            var forge = new BuildingView(8, 1, BuildingKind.EnergyForge, WorldPoint.Zero, 2, 91, 91, -1, 0, 0);
            GameplayFrame frame = CreateFrame(forge);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 3);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.MoveSpeedRank)).SetValue(frame, (byte)1);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            var speedAction = card.Find("시설 업그레이드 3").GetComponent<UnityEngine.UI.Button>();
            tooltip.ShowWorld(forge, 100, Vector2.zero, frame, true);
            Assert.That(CardText(card), Does.Contain("공용 이동속도 1/4단계").And.Contain("분대 이동속도 +5%"));
            Assert.That(speedAction.gameObject.activeSelf && speedAction.interactable, Is.True);
            speedAction.onClick.Invoke();
            Assert.That(requested, Is.EqualTo((8, FacilityUpgradeBranch.C, (byte)2)));

            var collector = new BuildingView(9, 1, BuildingKind.Collector, WorldPoint.Zero, 2, 91, 91, -1, 0, 0);
            tooltip.ShowWorld(collector, 100, Vector2.zero, frame, true);
            Assert.That(speedAction.gameObject.activeSelf, Is.False);
            Assert.That(CardText(card), Does.Not.Contain("공용 이동속도"));
        }

        [Test]
        public void TowerCardShowsItsUpgradedRangeOnlyToItsOwner()
        {
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            tooltip.ConfigureCard(ui, () => { });
            tooltip.Layout(348, 465, new Vector2(-16, -70));
            var tower = new BuildingView(8, 1, BuildingKind.NatureTower, WorldPoint.Zero, 2, 75, 75, rules.ElementIndex("water"), 0,
                upgradeRanks: new FacilityUpgradeRanks(1, 0));
            Assert.That(rules.TryGetFacilityUpgrade(tower.Kind, FacilityUpgradeBranch.A, tower.UpgradeRanks.A, out var upgrade), Is.True);
            GameplayFrame frame = CreateFrame(tower);
            var playerId = typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId));
            var card = (RectTransform)parent.transform.Find("Building tooltip");

            playerId.SetValue(frame, 1);
            tooltip.ShowWorld(tower, frame.Tick, Vector2.zero, frame);
            Assert.That(CardText(card), Does.Contain($"사거리 {upgrade.Effect:0.##}m"));

            playerId.SetValue(frame, 2);
            tooltip.ShowWorld(tower, frame.Tick, Vector2.zero, frame);
            Assert.That(CardText(card), Does.Contain($"기본 사거리 {rules.TowerRange:0.##}m"));
        }

        [TestCase(BuildingKind.Base)]
        [TestCase(BuildingKind.Collector)]
        public void UpgradeClickReportsInsufficientCoresOnlyWhenEligible(BuildingKind kind)
        {
            int warnings = 0, requests = 0;
            var tooltip = new BuildingTooltip(ui, (RectTransform)parent.transform, rules, names);
            tooltip.ConfigureCard(ui, () => { }, upgradeBase: () => requests++,
                upgradeFacility: (_, _, _) => requests++, reportInsufficientCores: () => warnings++);
            var building = new BuildingView(8, 1, kind, WorldPoint.Zero, 2);
            GameplayFrame frame = CreateFrame(building);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            var level = typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel));
            var balance = typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance));
            balance.SetValue(frame, 0L);
            var action = tooltip.Window.Find("시설 업그레이드 1").GetComponent<UnityEngine.UI.Button>();
            var click = new PointerEventData(null) { button = PointerEventData.InputButton.Left };

            if (kind == BuildingKind.Collector)
            {
                tooltip.ShowWorld(building, frame.Tick, Vector2.zero, frame, true);
                action.OnPointerClick(click);
                Assert.That(warnings, Is.Zero);
                level.SetValue(frame, GameRules.FacilityUpgradeRequiredLevel(1));
            }
            tooltip.ShowWorld(building, frame.Tick, Vector2.zero, frame, true);
            Assert.That(warnings, Is.Zero);
            action.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(requests, Is.Zero);

            tooltip.SetResult("확인 중…", true);
            action.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(requests, Is.Zero);

            tooltip.SetResult(string.Empty, false);
            balance.SetValue(frame, (long)int.MaxValue);
            tooltip.ShowWorld(building, frame.Tick, Vector2.zero, frame, true);
            action.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(requests, Is.EqualTo(1));

            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 2);
            balance.SetValue(frame, 0L);
            tooltip.ShowWorld(building, frame.Tick, Vector2.zero, frame, true);
            action.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(requests, Is.EqualTo(1));
        }

        [TestCase(1, "Ally")]
        [TestCase(2, "Enemy")]
        [TestCase(-1, "Neutral")]
        public void ClickingAnElementReplacesTheBuildingCardWithoutPinning(int owner, string expectedCursor)
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                var snapshot = new UnitSnapshotAssembler(rules);
                typeof(UnitSnapshotAssembler).GetProperty(nameof(UnitSnapshotAssembler.Count)).SetValue(snapshot, 1);
                typeof(UnitSnapshotAssembler).GetProperty(nameof(UnitSnapshotAssembler.Tick)).SetValue(snapshot, 1L);
                var elementPosition = new WorldPoint(30, 30);
                int water = rules.ElementIndex("water");
                snapshot.Units[0] = new NetworkUnit(7, owner, water, elementPosition, false, 10, 0, false, 0);
                var timeline = new SnapshotTimeline(4);
                timeline.Push(snapshot);
                timeline.ObservePose(new LegionPose(1, 1, 0, elementPosition, WorldPoint.Zero));
                visuals.Render(timeline, 1, elementPosition, 1);
                var building = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2);
                GameplayFrame frame = CreateFrame(building);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
                var cards = new WorldInfoCards(ui, (RectTransform)parent.transform, rules, names);
                var facilityRay = new Ray(new Vector3(10, 15, 10), Vector3.down);
                var elementRay = new Ray(new Vector3(30, 15, 30), Vector3.down);
                var groundRay = new Ray(new Vector3(40, 15, 40), Vector3.down);

                Assert.That(cards.TickPointer(visuals, frame, Vector2.zero, facilityRay, null, true), Is.EqualTo(CombatCursorIcon.Ally));
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.BuildingInfo));
                Assert.That(cards.TickPointer(visuals, frame, Vector2.zero, elementRay, null, false).ToString(), Is.EqualTo(expectedCursor));
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.BuildingInfo));
                Assert.That(cards.TickPointer(visuals, frame, Vector2.zero, elementRay, null, true).ToString(), Is.EqualTo(expectedCursor));
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.ElementInfo));
                Assert.That(parent.transform.Find("Element info/×").gameObject.activeSelf, Is.False);
                cards.TickPointer(visuals, frame, Vector2.zero, groundRay, null, false);
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.None));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ClosingHoverSuppressesItUntilPointerLeavesAndPinnedInfoNeedsCurrentObservation()
        {
            var cards = new WorldInfoCards(ui, (RectTransform)parent.transform, rules, names);
            var visuals = parent.AddComponent<ElementalVisuals>();
            var building = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2);
            GameplayFrame frame = CreateFrame(building);
            var hit = new Ray(new Vector3(10, 15, 10), Vector3.down);
            var miss = new Ray(new Vector3(20, 15, 20), Vector3.down);
            cards.TickPointer(visuals, frame, Vector2.zero, hit, null, false);
            Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.BuildingInfo));
            Assert.That(cards.Close(), Is.True);
            cards.TickPointer(visuals, frame, Vector2.zero, hit, null, true);
            Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.None));
            cards.TickPointer(visuals, frame, Vector2.zero, miss, null, false);
            cards.TickPointer(visuals, frame, Vector2.zero, hit, null, true);
            cards.TickPointer(visuals, frame, Vector2.zero, miss, null, false);
            Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.BuildingInfo));
            cards.TickPointer(visuals, CreateFrame(), Vector2.zero, miss, null, false);
            Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.None));
        }

        [Test]
        public void ClickAnotherBuildingReplacesThePinnedCardAndClickingTheCardKeepsIt()
        {
            var cards = new WorldInfoCards(ui, (RectTransform)parent.transform, rules, names);
            var visuals = parent.AddComponent<ElementalVisuals>();
            var first = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2);
            var second = new BuildingView(9, 1, BuildingKind.NatureForge, new WorldPoint(20, 20), 2);
            GameplayFrame frame = CreateFrame(first, second);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            cards.TickPointer(visuals, frame, Vector2.zero, new Ray(new Vector3(10, 15, 10), Vector3.down), null, true);
            Assert.That(CardText(card), Does.Contain("포집기"));
            Vector2 decoration = RectTransformUtility.WorldToScreenPoint(null, card.TransformPoint(card.rect.center));
            cards.TickPointer(visuals, frame, decoration, new Ray(new Vector3(20, 15, 20), Vector3.down), null, true);
            Assert.That(CardText(card), Does.Contain("응집로"));
            cards.TickPointer(visuals, frame, Vector2.zero, null, card, true);
            Assert.That(CardText(card), Does.Contain("응집로"));
            cards.TickPointer(visuals, frame, Vector2.zero, new Ray(new Vector3(30, 15, 30), Vector3.down), null, true);
            Assert.That(card.gameObject.activeSelf, Is.True);
            Assert.That(CardText(card), Does.Contain("응집로"));
        }

        [Test]
        public void FacilityFlareFollowsOnlyAnAcceptedPinAndFinishesWhenProjectedOffScreen()
        {
            var canvas = new GameObject("World card canvas", typeof(RectTransform), typeof(Canvas));
            canvas.transform.SetParent(parent.transform, false);
            var screenCanvas = canvas.GetComponent<Canvas>();
            var raycaster = canvas.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var cardArea = ObservatoryUi.Rect(canvas.transform, "Card area", 0, 0, 1280, 720);
            var camera = new GameObject("Card projection camera").AddComponent<UnityEngine.Camera>();
            camera.transform.SetParent(parent.transform, false);
            camera.transform.SetPositionAndRotation(new Vector3(15, 0, 0), Quaternion.identity);
            camera.orthographic = true;
            camera.orthographicSize = 12;
            camera.enabled = false;
            camera.cullingMask = 1 << 31;
            camera.targetDisplay = Display.activeEditorGameViewTarget;
            renderTarget = new RenderTexture(1280, 720, 24);
            renderTarget.Create();
            camera.targetTexture = renderTarget;
            screenCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            screenCanvas.worldCamera = camera;
            screenCanvas.planeDistance = 1;
            var visuals = parent.AddComponent<ElementalVisuals>();
            typeof(ElementalVisuals).GetField("targetCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(visuals, camera);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Prefabs/UI/SolarFlare/SolarFlareWindowEffect.prefab").GetComponent<SolarFlareWindowEffect>();
            var cards = new WorldInfoCards(ui, cardArea, rules, names, flarePrefab: prefab);
            var effect = cardArea.GetComponentInChildren<SolarFlareWindowEffect>();
            var first = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2);
            var second = new BuildingView(9, 1, BuildingKind.NatureForge, new WorldPoint(20, 20), 2);
            var frame = CreateFrame(first, second);
            var firstRay = new Ray(new Vector3(10, 15, 10), Vector3.down);
            var secondRay = new Ray(new Vector3(20, 15, 20), Vector3.down);
            Canvas.ForceUpdateCanvases();
            camera.pixelRect = screenCanvas.pixelRect;
            cardArea.sizeDelta = camera.pixelRect.size;
            Vector2 firstClick = camera.WorldToScreenPoint(new Vector3(10, 0, 10));
            Vector2 secondClick = camera.pixelRect.min + Vector2.one * 2;

            cards.TickPointer(visuals, frame, firstClick, firstRay, null, false);
            var launch = effect.transform.Find("Solar Flare Launch").gameObject;
            var window = (RectTransform)cardArea.Find("Building tooltip");
            var surface = window.GetComponent<LegionUiFrame>();
            var border = window.Find("Solar Flare Border").GetComponent<SolarFlareGraphic>();
            Assert.That(launch.activeSelf, Is.False);
            Assert.That(border.material.GetFloat("_Motion"), Is.Zero);
            Assert.That(surface.raycastTarget, Is.False);

            Assert.That(cards.ShowClickedBuilding(visuals, frame, firstClick, first), Is.True);
            Assert.That(launch.activeSelf, Is.True);
            Assert.That(effect.ScreenOrigin, Is.EqualTo(firstClick));
            // EditMode에서는 실제 렌더를 호출해야 Canvas가 GraphicRaycaster에 쓸 계층 깊이를 계산한다.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없는 -nographics 실행에서는 렌더 검사를 건너뜁니다.");
            foreach (Transform item in canvas.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 31;
            Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = renderTarget });
            Vector2 blank = RectTransformUtility.WorldToScreenPoint(camera,
                window.TransformPoint(new Vector2(window.rect.xMin + 8, window.rect.yMax - 18)));
            var hits = new List<RaycastResult>();
            raycaster.Raycast(new PointerEventData(null)
            {
                position = blank, displayIndex = camera.targetDisplay, button = PointerEventData.InputButton.Right
            }, hits);
            Assert.That(hits.Select(hit => hit.gameObject), Does.Contain(window.gameObject),
                $"depth={surface.depth} cull={surface.canvasRenderer.cull} target={surface.raycastTarget} " +
                $"position={blank} viewport={camera.ScreenToViewportPoint(blank)}");
            cards.TickPointer(visuals, frame, blank, secondRay, null, true);
            Assert.That(CardText(window), Does.Contain("포집기"));
            cards.TickPointer(visuals, frame, secondClick, firstRay, null, true);
            Assert.That(effect.ScreenOrigin, Is.EqualTo(firstClick));

            cards.TickPointer(visuals, frame, secondClick, secondRay, null, true);
            Assert.That(effect.ScreenOrigin, Is.EqualTo(secondClick));
            camera.transform.rotation = Quaternion.Euler(0, 180, 0);
            cards.TickPointer(visuals, frame, Vector2.zero, null, null, false);
            Assert.That(launch.activeSelf, Is.False);
            Assert.That(window.GetComponent<CanvasGroup>().alpha, Is.Zero);
            Assert.That(surface.raycastTarget, Is.False);
            Assert.That(border.material.GetFloat("_Reveal"), Is.EqualTo(1f));

            camera.transform.rotation = Quaternion.identity;
            cards.TickPointer(visuals, frame, Vector2.zero, null, null, false);
            Assert.That(window.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            Assert.That(launch.activeSelf, Is.False);
            Assert.That(surface.raycastTarget, Is.True);
            Assert.That(cards.Close(), Is.True);
            Assert.That(surface.raycastTarget, Is.False);
            Assert.That(window.GetComponentsInChildren<SolarFlareGraphic>(true), Is.Empty);
        }

        [Test]
        public void RememberedBuildingCardFreezesStateAndClosesWhenItsSiteIsCleared()
        {
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => { }, () => { });
            var cards = (WorldInfoCards)typeof(ConstructionPanel).GetField("worldInfo",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
            var visuals = parent.AddComponent<ElementalVisuals>();
            var memory = new BuildingMemory();
            visuals.SetBuildingMemory(memory);
            var building = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2, 27, 91, -1, 0, 120);
            GameplayFrame frame = CreateFrame(building);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 2);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.Revision)).SetValue(frame, 1u);
            memory.Observe(frame);
            var ray = new Ray(new Vector3(10, 15, 10), Vector3.down);
            var card = (RectTransform)parent.transform.Find("Building tooltip");
            cards.TickPointer(visuals, frame, Vector2.zero, ray, null, true);
            Assert.That(CardText(card), Does.Not.Contain("마지막 관측"));

            memory.Forget(building.Id, 101);
            GameplayFrame delayed = CreateFrame(new BuildingView(8, 1, BuildingKind.Collector,
                building.Position, 2, 91, 91, -1, 0, 0));
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.SpatialReady)).SetValue(delayed, false);
            panel.Observe(delayed);
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                InputSystem.AddDevice<Mouse>().MakeCurrent();
                panel.TickPointer(visuals, true);
                Assert.That(card.gameObject.activeSelf, Is.True);
                Assert.That(CardText(card), Does.Contain("마지막 관측").And.Contain("건설 중").And.Contain("27 / 91"));
                Assert.That(CardText(card), Does.Not.Contain("건설 중 ·"));
                Assert.That(card.Find("×").gameObject.activeSelf, Is.True);

                cards.Hide();
                Assert.That(cards.TickPointer(visuals, delayed, Vector2.zero, ray, null, true), Is.EqualTo(CombatCursorIcon.Default));
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.BuildingInfo));
                memory.ConfirmAbsent(new[] { building.Id }, 102, 2);
                panel.TickPointer(visuals, true);
                Assert.That(cards.Kind, Is.EqualTo(HudPanelKind.None));
            }
            finally { fixture.TearDown(); }
        }

        [Test]
        public void ClosingOrBlockingConstructionCancelsPlacementWithoutSubmitting()
        {
            int requested = 0;
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => requested++, () => { });
            Assert.That(panel.IsOpen, Is.False);
            panel.Observe(CreateFrame());
            panel.SetOpen(true);
            var root = parent.transform.Find("Construction");
            var buttons = root.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            var collector = buttons.Single(button => button.name == BuildingTooltip.Name(BuildingKind.Collector));
            var energy = buttons.Single(button => button.name == BuildingTooltip.Name(BuildingKind.EnergyTower));
            var cancel = buttons.Single(button => button.name == "배치 취소");
            Assert.That(collector.interactable, Is.True);
            Assert.That(energy.interactable, Is.False);
            Assert.That(cancel.isActiveAndEnabled, Is.False);
            energy.onClick.Invoke();
            Assert.That(cancel.isActiveAndEnabled, Is.False);
            collector.onClick.Invoke();
            Assert.That(cancel.isActiveAndEnabled, Is.True);
            panel.SetOpen(false);
            Assert.That(panel.CancelPlacement(), Is.False);
            panel.SetOpen(true);
            Assert.That(cancel.isActiveAndEnabled, Is.False);
            collector.onClick.Invoke();
            Assert.That(cancel.isActiveAndEnabled, Is.True);
            panel.TickPointer(null, false);
            Assert.That(panel.CancelPlacement(), Is.False);
            Assert.That(requested, Is.Zero);
        }

        [Test]
        public void ConstructionAllowsAnotherCollectorWhenFunded()
        {
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => { }, () => { });
            GameplayFrame frame = CreateFrame(new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2));
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            panel.Observe(frame);
            panel.SetOpen(true);
            var button = parent.transform.Find("Construction").Find(BuildingTooltip.Name(BuildingKind.Collector))
                .GetComponent<UnityEngine.UI.Button>();
            Assert.That(button.interactable, Is.True);
            button.onClick.Invoke();
            var cancel = parent.transform.Find("Construction/배치 취소").GetComponent<UnityEngine.UI.Button>();
            Assert.That(cancel.isActiveAndEnabled, Is.True);

            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 0L);
            panel.Observe(frame);
            Assert.That(button.interactable, Is.False);
            Assert.That(cancel.isActiveAndEnabled, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConstructionClickReportsLevelLockOrInsufficientCoresWithoutStartingPlacement(bool tactical)
        {
            int warnings = 0, levelHints = 0, requests = 0;
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => requests++, () => { },
                tactical: tactical, reportInsufficientCores: () => warnings++, reportBaseLevelLock: () => levelHints++);
            GameplayFrame frame = CreateFrame();
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 0L);
            panel.Observe(frame);
            panel.SetOpen(true);
            var buttons = panel.Window.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            var collector = buttons.Single(button => button.name == BuildingTooltip.Name(BuildingKind.Collector));
            var energy = buttons.Single(button => button.name == BuildingTooltip.Name(BuildingKind.EnergyTower));
            var click = new PointerEventData(null) { button = PointerEventData.InputButton.Left };

            energy.OnPointerClick(click);
            Assert.That(levelHints, Is.EqualTo(1));
            Assert.That(warnings, Is.Zero);
            Assert.That(panel.CancelPlacement(), Is.False);
            collector.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(levelHints, Is.EqualTo(1));
            Assert.That(panel.CancelPlacement(), Is.False);
            Assert.That(requests, Is.Zero);

            frame = CreateFrame(Enumerable.Range(1, rules.CollectorSlots)
                .Select(id => new BuildingView(id, 1, BuildingKind.Collector, WorldPoint.Zero, 2)).ToArray());
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 0L);
            panel.Observe(frame);
            collector.OnPointerClick(click);
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(levelHints, Is.EqualTo(1));
            Assert.That(panel.CancelPlacement(), Is.False);
            Assert.That(requests, Is.Zero);
        }

        [Test]
        public void ExistingFacilityClickOpensItsCardOnlyAfterLeavingPlacementPreview()
        {
            int requests = 0;
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => requests++, () => { });
            var collector = new BuildingView(8, 1, BuildingKind.Collector, new WorldPoint(10, 10), 2);
            panel.Observe(CreateFrame(collector));
            panel.SetOpen(true);
            var construction = parent.transform.Find("Construction");
            construction.Find(BuildingTooltip.Name(BuildingKind.Collector)).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();

            var visuals = parent.AddComponent<ElementalVisuals>();
            var cameraObject = new GameObject("Construction test camera", typeof(UnityEngine.Camera));
            cameraObject.transform.SetParent(parent.transform);
            cameraObject.transform.SetPositionAndRotation(new Vector3(10, 18, 10), Quaternion.Euler(90, 0, 0));
            var camera = cameraObject.GetComponent<UnityEngine.Camera>();
            camera.orthographic = true;
            camera.pixelRect = new Rect(0, 0, 1280, 720);
            typeof(ElementalVisuals).GetField("targetCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(visuals, camera);
            Vector2 cursor = camera.WorldToScreenPoint(new Vector3(10, 0, 10));
            Assert.That(visuals.TryHoverBuilding(new[] { collector }, camera.ScreenPointToRay(cursor), out _), Is.True,
                $"카메라 {camera.pixelRect}, 포인터 {cursor}");
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var mouse = InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                fixture.Set(mouse.position, cursor);
                Assert.That(mouse.position.ReadValue(), Is.EqualTo(cursor));
                fixture.Press(mouse.leftButton);
                Assert.That(mouse.leftButton.wasPressedThisFrame, Is.True);
                panel.TickPointer(visuals, true);
                Assert.That(panel.IsOpen, Is.True);
                Assert.That(panel.WorldInfoKind, Is.EqualTo(HudPanelKind.None));
                Assert.That(requests, Is.Zero);
                Assert.That(panel.CancelPlacement(), Is.True);
                fixture.Release(mouse.leftButton);
                Assert.That(mouse.leftButton.wasReleasedThisFrame, Is.True);
                fixture.Press(mouse.leftButton);
                Assert.That(mouse.leftButton.wasPressedThisFrame, Is.True);
                Assert.That(camera.pixelRect.Contains(mouse.position.ReadValue()), Is.True);
                panel.TickPointer(visuals, true);
                Assert.That(panel.IsOpen, Is.False);
                Assert.That(panel.WorldInfoKind, Is.EqualTo(HudPanelKind.BuildingInfo));
                Assert.That(CardText((RectTransform)parent.transform.Find("Building tooltip")), Does.Contain("포집기"));
                Assert.That(requests, Is.Zero);
            }
            finally { fixture.TearDown(); }
        }

        [Test]
        public void TowerPlacementShowsTheChosenElementsSingleAttackValue()
        {
            var panel = new ConstructionPanel(ui, parent.transform, rules, names, (_, _, _, _) => { }, () => { });
            GameplayFrame frame = CreateFrame();
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, rules.MaxBaseLevel);
            panel.Observe(frame);
            panel.SetOpen(true);
            var construction = parent.transform.Find("Construction");
            construction.Find(BuildingTooltip.Name(BuildingKind.NatureTower)).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            var dropdown = construction.GetComponentsInChildren<TMP_Dropdown>().Single();
            var detail = construction.Find("Facility description").GetComponent<TMP_Text>();
            dropdown.value = dropdown.options.FindIndex(option => option.text == names[rules.ElementIndex("fire")]);
            Assert.That(detail.text, Does.Contain("사거리 6m · 공격력 22"));
            dropdown.value = dropdown.options.FindIndex(option => option.text == names[rules.ElementIndex("water")]);
            Assert.That(detail.text, Does.Contain($"사거리 6m · 공격력 {rules.Elements[rules.ElementIndex("water")].Attack * rules.TowerDamageMultiplier:0.##}"));
        }

        private GameplayFrame CreateFrame(params BuildingView[] buildings)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), hidden, null, new object[] { rules }, null);
            var buffer = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", hidden).GetValue(frame);
            Array.Copy(buildings, buffer, buildings.Length);
            typeof(GameplayFrame).GetField("BuildingCount", hidden).SetValue(frame, buildings.Length);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.Tick)).SetValue(frame, 100L);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.SpatialReady)).SetValue(frame, true);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BaseLevel)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 100L);
            return frame;
        }

        private static string CardText(RectTransform card) => string.Join("\n", card.GetComponentsInChildren<TMP_Text>(true).Select(label => label.text));
    }
}
