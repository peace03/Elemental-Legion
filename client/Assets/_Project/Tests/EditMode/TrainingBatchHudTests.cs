using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>묶음 양성의 입력·비용·목적지와 개별 취소가 관측값을 보존하는지 확인한다.</summary>
    public sealed class TrainingBatchHudTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private CombatHud hud;
        private GameRules rules;
        private GameDataDocument document;
        private GameplayFrame frame;

        [SetUp]
        public void SetUp() => BuildHud(tactical: false);

        private void BuildHud(bool tactical)
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            hud = root.GetComponentInChildren<CombatHud>(true);
            typeof(CombatHud).GetField("useElementalHudFrame", Hidden).SetValue(hud, tactical);
            document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(document);
            hud.Configure(document, rules);
            hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());
            frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), Hidden, null, new object[] { rules }, null);
            Set("PlayerId", 1); Set("MainElement", 0); Set("BaseLevel", 4);
            Set("CoreBalance", 999); Set("Population", 12); Set("PopulationCap", 100);
            // 양성 목록(로스터) 제한은 별도 테스트에서 다루고, 여기서는 모든 원소를 목록에 둔다.
            Set("Roster", (1UL << rules.Elements.Count) - 1);
            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            buildings[0] = new BuildingView(1, 1, BuildingKind.NatureForge, default, 1);
            buildings[1] = new BuildingView(2, 1, BuildingKind.EnergyForge, default, 1);
            typeof(GameplayFrame).GetField("BuildingCount", Hidden).SetValue(frame, 2);
            Lanes.Add(TrainingLaneView.Idle(1, ElementGroup.Nature));
            Lanes.Add(TrainingLaneView.Idle(2, ElementGroup.Energy));
            hud.Apply(frame);
            hud.SetPanel(HudPanelKind.Training);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [TestCase(false)]
        [TestCase(true)]
        public void TrainingCardsAndDetailsUseTheBattlefieldPortraits(bool tactical)
        {
            if (tactical)
            {
                Object.DestroyImmediate(root);
                BuildHud(tactical: true);
            }

            Button[] buttons = Field<Button[]>("train");
            for (int index = 0; index < buttons.Length; index++)
            {
                string id = rules.Elements[index].Id;
                Sprite portrait = Resources.Load<Sprite>($"BattlePortraits/Elements/{id}");
                Assert.That(portrait, Is.Not.Null, id);
                Image card = buttons[index].transform.Find("Element icon").GetComponent<Image>();
                Assert.That(card.sprite, Is.SameAs(portrait), id);
                Assert.That(card.preserveAspect, Is.True, id);
            }

            int water = rules.ElementIndex("water");
            ExecuteEvents.Execute(buttons[water].gameObject, new PointerEventData(null), ExecuteEvents.pointerEnterHandler);
            string detailPath = tactical ? "Training design/Training stats/Selected emblem" : "Selected portrait";
            Image detailImage = Field<RectTransform>("trainingPanel").Find(detailPath).GetComponent<Image>();
            Assert.That(detailImage.isActiveAndEnabled, Is.True);
            Assert.That(detailImage.sprite, Is.SameAs(buttons[water].transform.Find("Element icon").GetComponent<Image>().sprite));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConstructionCardsAndDetailsUseTheBattlefieldPortraits(bool tactical)
        {
            if (tactical)
            {
                Object.DestroyImmediate(root);
                BuildHud(tactical: true);
            }

            Set("Tick", 0L);
            Set("SpatialReady", true);
            hud.Apply(frame);
            hud.SetPanel(HudPanelKind.Construction);
            var panel = Field<ConstructionPanel>("construction");
            string prefix = tactical ? "Construction design/" : "";
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Sprite portrait = Resources.Load<Sprite>($"BattlePortraits/Facilities/{kind}");
                Assert.That(portrait, Is.Not.Null, kind.ToString());
                if (kind == BuildingKind.Base) continue;
                Transform facility = panel.Window.Find(prefix + BuildingTooltip.Name(kind));
                Assert.That(facility.Find("Facility icon").GetComponent<Image>().sprite, Is.SameAs(portrait), kind.ToString());
            }

            Button card = panel.Window.Find(prefix + BuildingTooltip.Name(BuildingKind.Collector)).GetComponent<Button>();
            card.onClick.Invoke();
            string detailPath = tactical ? "Facility details/Selected facility icon" : "Selected facility icon";
            Image detailImage = panel.Window.Find(prefix + detailPath).GetComponent<Image>();
            Assert.That(detailImage.isActiveAndEnabled, Is.True);
            Assert.That(detailImage.sprite, Is.SameAs(card.transform.Find("Facility icon").GetComponent<Image>().sprite));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EveryVisibleTrainingElementShowsItsPriceBeforeSelection(bool tactical)
        {
            if (tactical)
            {
                Object.DestroyImmediate(root);
                BuildHud(tactical: true);
            }

            var buttons = Field<Button[]>("train");
            var tabs = Field<Button[]>("trainingTabs");
            int quantity = 1;
            void AssertPrices(ElementGroup group, FacilityUpgradeRanks ranks = default)
            {
                for (int index = 0; index < buttons.Length; index++)
                {
                    var element = rules.Elements[index];
                    if (element.Group != group) continue;
                    Assert.That(buttons[index].gameObject.activeInHierarchy, Is.True, element.Id);
                    var price = buttons[index].transform.Find("Training price");
                    Assert.That(price, Is.Not.Null, element.Id);
                    var icon = price.Find("Core icon")?.GetComponent<TacticalUiGlyph>();
                    Assert.That(icon, Is.Not.Null, element.Id);
                    Assert.That(icon.raycastTarget, Is.False);
                    var label = price.Find("Training cost").GetComponent<TMP_Text>();
                    long expected = (long)rules.TrainingCost(index, frame.MainElement, ranks) * quantity;
                    Assert.That(label.text, Is.EqualTo(expected.ToString("N0")), element.Id);
                    Assert.That(label.raycastTarget, Is.False);
                }
            }

            AssertPrices(ElementGroup.Nature);
            if (!tactical)
            {
                quantity = 4;
                Field<Button[]>("trainingQuantities")[quantity - 1].onClick.Invoke();
                AssertPrices(ElementGroup.Nature);
            }

            tabs[(int)ElementGroup.Energy].onClick.Invoke();
            AssertPrices(ElementGroup.Energy);
            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            buildings[1] = new BuildingView(2, 1, BuildingKind.EnergyForge, default, 1, 100, 100,
                -1, 0, 0, new FacilityUpgradeRanks(3, 2));
            hud.Apply(frame);
            // 공격력 갈래를 함께 올려도 가격은 할인 갈래 단계를 따른다.
            AssertPrices(ElementGroup.Energy, new FacilityUpgradeRanks(3, 2));

            buildings[1] = default;
            hud.Apply(frame);
            AssertPrices(ElementGroup.Energy);
        }

        /// <summary>
        /// 2026-12-11 피드백: 지금 양성할 수 있는 원소는 밝게, 로스터 밖·핵 부족처럼 양성할 수 없는 원소는 칸을 어둡게 하고
        /// 그림의 채도를 낮춘다. 상태가 바뀌면 다시 밝아진다.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TrainingChoicesThatCannotBeTrainedNowAreDimmedAndDesaturated(bool tactical)
        {
            if (tactical)
            {
                Object.DestroyImmediate(root);
                BuildHud(tactical: true);
            }
            Button[] buttons = Field<Button[]>("train");
            int main = frame.MainElement;
            int other = rules.ElementIndex("fire");
            float Alpha(int element) => buttons[element].GetComponent<CanvasGroup>().alpha;
            Image[] icons = Field<Image[]>("trainingIcons");
            Material Icon(int element) => icons[element].material;

            // 로스터에는 주력 원소만 있다.
            Set("Roster", 1UL << main);
            hud.Apply(frame);
            Assert.That(Alpha(main), Is.EqualTo(1));
            Assert.That(Icon(main).shader.name, Is.Not.EqualTo("Elemental Legion/UI/Desaturate"));
            Assert.That(Alpha(other), Is.LessThan(1));
            Assert.That(Icon(other).shader.name, Is.EqualTo("Elemental Legion/UI/Desaturate"));

            // 핵이 모자라면 주력 원소도 어두워진다.
            Set("CoreBalance", 0L);
            hud.Apply(frame);
            Assert.That(Alpha(main), Is.LessThan(1));

            // 다시 양성할 수 있게 되면 밝아지고 원래 재질로 돌아온다.
            Set("CoreBalance", 999L);
            Set("Roster", (1UL << rules.Elements.Count) - 1);
            hud.Apply(frame);
            Assert.That(Alpha(main), Is.EqualTo(1));
            Assert.That(Alpha(other), Is.EqualTo(1));
            Assert.That(Icon(other).shader.name, Is.Not.EqualTo("Elemental Legion/UI/Desaturate"));
        }

        [Test]
        public void UnavailableTacticalTrainingFeedbackExpiresAndReappearsOnEveryClick()
        {
            Object.DestroyImmediate(root);
            BuildHud(tactical: true);
            typeof(GameplayFrame).GetField("BuildingCount", Hidden).SetValue(frame, 0);
            Lanes.Clear();
            hud.Apply(frame);
            int orders = 0;
            hud.TrainRequested += (_, _, _, _) => orders++;
            var water = Field<Button[]>("train")[rules.ElementIndex("water")];
            var feedback = Field<TMP_Text>("feedback");
            var opacity = feedback.GetComponent<CanvasGroup>();
            var click = new PointerEventData(null) { button = PointerEventData.InputButton.Left };

            water.OnPointerClick(click);
            Assert.That(feedback.text, Is.EqualTo("미해금 · 양성소 필요"));
            float initialOpacity = opacity.alpha;
            Assert.That(initialOpacity, Is.LessThan(1));
            hud.TickHudFeedback(Field<double>("feedbackShownAt") + Field<float>("messageRevealSeconds") + .01);
            Assert.That(opacity.alpha, Is.EqualTo(1));

            water.OnPointerClick(click);
            Assert.That(feedback.text, Is.EqualTo("미해금 · 양성소 필요"));
            Assert.That(opacity.alpha, Is.EqualTo(initialOpacity));
            double expires = Field<double>("feedbackUntil");
            hud.TickHudFeedback(expires - .01);
            Assert.That(feedback.text, Is.EqualTo("미해금 · 양성소 필요"));
            hud.TickHudFeedback(expires);
            Assert.That(feedback.text, Is.Empty);
            Assert.That(orders, Is.Zero);

            hud.ShowMigrationNotice(true);
            hud.TickHudFeedback(Field<double>("feedbackShownAt") + Field<float>("battlefieldAlertSeconds") + 1);
            hud.ShowMigrationNotice(true);
            Assert.That(feedback.text, Is.EqualTo("연결 복구 중…"));
            Assert.That(opacity.alpha, Is.EqualTo(1));
            hud.ShowMigrationNotice(false);
            Assert.That(feedback.text, Is.Empty);
        }

        [Test]
        public void DefaultAndEveryBatchTargetReachTheNetworkWithoutChangingPopulation()
        {
            var bootstrap = root.GetComponent<ClientBootstrap>();
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
            typeof(ClientBootstrap).GetField("connection", Hidden).SetValue(bootstrap, connection);
            var send = typeof(ClientBootstrap).GetMethod("Train", Hidden);
            Action<int, int, byte, int> request = (element, count, target, forge) => send.Invoke(bootstrap, new object[] { element, count, target, forge });
            hud.TrainRequested += request;
            try
            {
                Assert.That(Field<int>("trainingQuantity"), Is.EqualTo(1));
                Assert.That(Field<byte>("trainingDestination"), Is.EqualTo(4));
                Field<Button[]>("train")[0].onClick.Invoke();
                var initialWriter = (NetDataWriter)typeof(ClientConnection).GetField("writer", Hidden).GetValue(connection);
                Assert.That(initialWriter.Length, Is.Zero, "원소를 고르는 동안에는 주문을 보내지 않습니다.");
                Field<Button>("trainingConfirm").onClick.Invoke();
                Assert.That(Protocol.TryReadCommand(new NetDataReader(initialWriter.CopyData()), rules, out var initial), Is.True);
                Assert.That(initial.Count, Is.EqualTo(1));
                Assert.That(initial.TargetSquad, Is.EqualTo(4));
                ulong sequence = initial.Sequence;
                for (int count = 1; count <= 4; count++)
                    for (byte target = 1; target <= 4; target++)
                    {
                        Field<Button[]>("trainingQuantities")[count - 1].onClick.Invoke();
                        Field<Button[]>("trainingDestinations")[target - 1].onClick.Invoke();
                        Field<Button>("trainingConfirm").onClick.Invoke();
                        var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", Hidden).GetValue(connection);
                        Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var command), Is.True);
                        Assert.That(command.Sequence, Is.EqualTo(++sequence));
                        Assert.That(command.Kind, Is.EqualTo(CommandKind.Train));
                        Assert.That(command.Count, Is.EqualTo(count));
                        Assert.That(command.TargetSquad, Is.EqualTo(target));
                        Assert.That(frame.Population, Is.EqualTo(12));
                        Assert.That(frame.ReservedPopulation, Is.Zero);
                    }
                hud.ResetHud();
                Assert.That(Field<int>("trainingQuantity"), Is.EqualTo(1));
                Assert.That(Field<byte>("trainingDestination"), Is.EqualTo(4));
            }
            finally
            {
                hud.TrainRequested -= request;
                typeof(ClientBootstrap).GetField("connection", Hidden).SetValue(bootstrap, null);
            }
        }

        [Test]
        public void BatchShowsTotalCostPerUnitTimeAndChecksWholePopulationAndGuardRoom()
        {
            Field<Button[]>("train")[0].onClick.Invoke();
            Field<Button[]>("trainingQuantities")[3].onClick.Invoke();
            int cost = rules.TrainingCost(0, frame.MainElement) * 4;
            string text = Field<TMP_Text>("trainingDetail").text;
            Assert.That(text, Does.Contain($"{cost}핵").And.Contain($"{rules.TrainingSeconds(0, frame.MainElement):0.#}초/기"));
            Assert.That(Field<TMP_Text[]>("labels")[0].text, Does.Contain("주력"));
            Assert.That(text, Does.Contain("근접"));
            Set("CoreBalance", cost - 1); hud.Apply(frame);
            var confirm = Field<Button>("trainingConfirm");
            int orders = 0;
            hud.TrainRequested += (_, _, _, _) => orders++;
            Assert.That(confirm.interactable, Is.True);
            confirm.OnPointerClick(new PointerEventData(null) { button = PointerEventData.InputButton.Left });
            Assert.That(orders, Is.Zero);
            Assert.That(Field<TMP_Text>("battlefieldAlert").text, Is.EqualTo("원소핵이 부족합니다."));
            Set("CoreBalance", cost); Set("Population", 97); hud.Apply(frame);
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.False);
            Set("Population", 96); hud.Apply(frame);
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.True);
            var squads = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", Hidden).GetValue(frame);
            // 4분대(옛 수비대)는 일반 분대가 되어 인원 상한이 없으므로 옛 상한을 넘겨도 막지 않는다.
            squads[3] = new SquadView(4, default, default, default, default, SquadOrderKind.Hold, 0, rules.GarrisonCap(4) - 3, 0, 0);
            hud.Apply(frame);
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.True);
            Field<Button[]>("trainingDestinations")[0].onClick.Invoke();
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.True);
            Assert.That(frame.Population, Is.EqualTo(96));
        }

        [Test]
        public void BatchUsesTheObservedForgeUpgradePrice()
        {
            Field<Button[]>("train")[0].onClick.Invoke();
            Field<Button[]>("trainingQuantities")[1].onClick.Invoke();
            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            buildings[0] = new BuildingView(1, 1, BuildingKind.NatureForge, default, 1, 100, 100,
                -1, 0, 0, new FacilityUpgradeRanks(3, 0));
            int discounted = rules.TrainingCost(0, frame.MainElement, new FacilityUpgradeRanks(3, 0)) * 2;
            Set("CoreBalance", discounted);
            hud.Apply(frame);
            Assert.That(Field<TMP_Text>("trainingConfirmLabel").text, Does.Contain($"{discounted}핵"));
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.True);
        }

        [Test]
        public void FireAndLifeUseTheirActualCombatValuesAndIgnoreAbandonedForges()
        {
            int fire = rules.ElementIndex("fire");
            int life = rules.ElementIndex("life");
            Field<Button[]>("train")[fire].onClick.Invoke();
            var detail = Field<TMP_Text>("trainingDetail");
            Assert.That(detail.text, Does.Contain("사거리 2m · 공격력 11"));

            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            buildings[0] = new BuildingView(1, 1, BuildingKind.NatureForge, default, 1, 100, 100,
                -1, 0, 0, new FacilityUpgradeRanks(3, 0), abandoned: true);
            // 철수한 양성소는 서버가 양성 대기열을 내려보내지 않는다.
            Lanes.RemoveAt(0);
            hud.Apply(frame);
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.False);
            buildings[2] = new BuildingView(3, 1, BuildingKind.NatureForge, default, 1, 100, 100,
                -1, 0, 0, new FacilityUpgradeRanks(1, 2));
            typeof(GameplayFrame).GetField("BuildingCount", Hidden).SetValue(frame, 3);
            Lanes.Add(TrainingLaneView.Idle(3, ElementGroup.Nature));
            hud.Apply(frame);
            Assert.That(rules.TryGetFacilityUpgrade(BuildingKind.NatureForge, FacilityUpgradeBranch.B, 2, out var upgrade), Is.True);
            Assert.That(detail.text, Does.Contain($"사거리 2m · 공격력 {11 * (1 + upgrade.Effect / 100):0.##}"));
            Assert.That(Field<Button>("trainingConfirm").interactable, Is.True);

            Field<Button[]>("trainingTabs")[(int)ElementGroup.Energy].onClick.Invoke();
            Field<Button[]>("train")[life].onClick.Invoke();
            var healer = rules.Elements[life];
            Assert.That(detail.text, Does.Contain($"회복 거리 {healer.Range:0.##}m · 회복량 {healer.Heal:0.##}"));
        }

        [Test]
        public void QuantityDestinationAndSelectedElementSurviveClosingAndSquadSelection()
        {
            Field<Button[]>("train")[0].onClick.Invoke();
            Field<Button[]>("trainingQuantities")[2].onClick.Invoke();
            Field<Button[]>("trainingDestinations")[1].onClick.Invoke();
            Assert.That(hud.ClosePanel(), Is.True);
            hud.SelectSquad(4);
            hud.SetPanel(HudPanelKind.Training);
            Assert.That(Field<int>("trainingQuantity"), Is.EqualTo(3));
            Assert.That(Field<byte>("trainingDestination"), Is.EqualTo(2));
            Assert.That(Field<TMP_Text>("trainingConfirmLabel").text, Does.Contain("3기 양성"));
        }

        [Test]
        public void ActiveAndWaitingDestinationsRemainSeparateAndEachWaitingOrderCancelsById()
        {
            SetLane(0, 2, 120);
            var orders = (List<TrainingOrderView>)typeof(GameplayFrame).GetField("TrainingQueueBuffer", Hidden).GetValue(frame);
            orders.Add(new TrainingOrderView(91, 0, 1)); orders.Add(new TrainingOrderView(92, 1, 4));
            var squads = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", Hidden).GetValue(frame);
            squads[0] = new SquadView(1, default, default, default, default, SquadOrderKind.Hold, 0, 8, 2, 1);
            hud.Apply(frame);
            hud.SelectSquad(1);
            Assert.That(Field<TMP_Text>("composition").text, Does.Contain("2분대"));
            var rows = Field<Dictionary<ulong, (Button Button, TMP_Text Label)>>("trainingOrders");
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[91].Label.text, Does.Contain("1분대"));
            Assert.That(rows[92].Label.text, Does.Contain("4분대(본진)"));
            var canceled = new List<ulong>();
            hud.TrainingCancelRequested += canceled.Add;
            rows[92].Button.onClick.Invoke(); rows[91].Button.onClick.Invoke();
            Assert.That(canceled, Is.EqualTo(new ulong[] { 92, 91 }));
            Assert.That(orders.Count, Is.EqualTo(2), "클라이언트는 서버 승인 전에 예약을 제거하지 않습니다.");
            orders.RemoveAt(0);
            hud.Apply(frame);
            Assert.That(rows.ContainsKey(91), Is.False);
            Assert.That(rows.Count, Is.EqualTo(1));
        }

        [Test]
        public void BatchLabelsStillFitAt110PercentWithoutTakingHeightFromTheQueue()
        {
            var canvas = hud.GetComponentInParent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().enabled = false;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1280, 720) / 1.1f;
            Canvas.ForceUpdateCanvases();
            hud.ApplyPreferences(new ElementalLegion.Client.Input.ControlBindings(), 110);
            Field<Button[]>("trainingQuantities")[3].onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            foreach (TMP_Text label in Field<TMP_Text[]>("labels"))
                Assert.That(label.GetPreferredValues(label.text, label.rectTransform.rect.width, float.PositiveInfinity).y,
                    Is.LessThanOrEqualTo(label.rectTransform.rect.height), label.text);
            foreach (Button button in Field<Button[]>("train"))
            {
                if (!button.gameObject.activeInHierarchy) continue;
                var price = button.transform.Find("Training price/Training cost").GetComponent<TMP_Text>();
                price.ForceMeshUpdate();
                Assert.That(price.rectTransform.rect.width, Is.GreaterThan(0), price.text);
                Assert.That(price.isTextTruncated, Is.False, price.text);
            }
            Assert.That(((RectTransform)Field<ScrollRect>("trainingQueueScroll").transform).rect.height, Is.GreaterThan(28));
        }

        [Test]
        public void TacticalWindowShowsOneRowPerForgeAndPinsTheChosenForge()
        {
            Object.DestroyImmediate(root);
            BuildHud(tactical: true);
            int water = rules.ElementIndex("water"), light = rules.ElementIndex("light"), fire = rules.ElementIndex("fire");
            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            var discounted = new FacilityUpgradeRanks(3, 0);
            buildings[2] = new BuildingView(3, 1, BuildingKind.NatureForge, default, 1, 100, 100, -1, 0, 0, discounted);
            typeof(GameplayFrame).GetField("BuildingCount", Hidden).SetValue(frame, 3);
            Lanes.Add(TrainingLaneView.Idle(3, ElementGroup.Nature));
            Set("Tick", 0L);
            SetLane(water, 4, 120);
            SetLane(light, 4, 150);
            hud.SetPanel(HudPanelKind.Training);
            hud.Apply(frame);

            var panel = Field<RectTransform>("trainingPanel");
            Transform[] Rows() => panel.GetComponentsInChildren<Transform>()
                .Where(item => item.name == "Forge queue" && item.gameObject.activeInHierarchy).ToArray();
            string Text(Transform row, string name) => row.Find(name).GetComponent<TMP_Text>().text;
            Transform[] rows = Rows();
            Assert.That(rows.Select(row => Text(row, "Forge name")), Is.EqualTo(new[] { "응집로 1", "응집로 2" }));
            Assert.That(Text(rows[0], "Total time"), Does.Contain("1기"));
            Assert.That(Text(rows[0], "Time remaining"), Is.Not.Empty);
            // 비어 있는 응집로 2가 자동 대상이고, 가격은 그 건물의 할인 단계를 따른다.
            Assert.That(rows[0].Find("Forge tag").gameObject.activeSelf, Is.False);
            Assert.That(rows[1].Find("Forge tag").gameObject.activeSelf, Is.True);
            Assert.That(Text(rows[1].Find("Forge tag"), "Tag"), Is.EqualTo("다음"));
            Assert.That(Field<TMP_Text>("trainingUnitTime").text, Does.Contain("자동 → 응집로 2"));
            TMP_Text price = Field<Button[]>("train")[fire].transform.Find("Training price/Training cost").GetComponent<TMP_Text>();
            Assert.That(price.text, Is.EqualTo(rules.TrainingCost(fire, frame.MainElement, discounted).ToString("N0")));

            var forges = new List<int>();
            hud.TrainRequested += (_, _, _, forge) => forges.Add(forge);
            Field<Button[]>("train")[fire].onClick.Invoke();
            rows[0].GetComponent<Button>().onClick.Invoke();
            Assert.That(Text(rows[0].Find("Forge tag"), "Tag"), Is.EqualTo("고정"));
            Assert.That(price.text, Is.EqualTo(rules.TrainingCost(fire, frame.MainElement).ToString("N0")));
            Field<Button[]>("train")[fire].onClick.Invoke();
            rows[0].GetComponent<Button>().onClick.Invoke();
            Field<Button[]>("train")[fire].onClick.Invoke();
            Assert.That(forges, Is.EqualTo(new[] { TrainingForgeChoice.Auto, 1, TrainingForgeChoice.Auto }));

            // 시설 카드의 "여기서 양성"은 창을 열고 그 양성소를 고정한다. 창을 닫으면 자동으로 돌아간다.
            hud.TrainAtForge(3);
            Assert.That(Field<int>("pinnedForgeId"), Is.EqualTo(3));
            Assert.That(hud.ClosePanel(), Is.True);
            Assert.That(Field<int>("pinnedForgeId"), Is.EqualTo(TrainingForgeChoice.Auto));

            hud.SetPanel(HudPanelKind.Training);
            Field<Button[]>("trainingTabs")[(int)ElementGroup.Energy].onClick.Invoke();
            hud.Apply(frame);
            Assert.That(Rows().Select(row => Text(row, "Forge name")), Is.EqualTo(new[] { "점화로 1" }));
            Assert.That(Field<Button[]>("trainingTabs")[(int)ElementGroup.Nature].GetComponentInChildren<TMP_Text>().text,
                Is.EqualTo("자연 원소 · 응집로 2"));
        }

        [Test]
        public void TacticalWindowShowsQueueEmblemsAndRequestsOneGarrisonUnitPerClick()
        {
            Object.DestroyImmediate(root);
            BuildHud(tactical: true);
            int water = rules.ElementIndex("water");
            int wind = rules.ElementIndex("wind");
            SetLane(water, 4, 120);
            var orders = (List<TrainingOrderView>)typeof(GameplayFrame).GetField("TrainingQueueBuffer", Hidden).GetValue(frame);
            for (ulong id = 91; id < 99; id++) orders.Add(new TrainingOrderView(id, wind, 4, 1));
            int reserved = orders.Count + 1;
            Set("ReservedPopulation", reserved);
            var squads = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", Hidden).GetValue(frame);
            var garrison = new SquadView(4, default, default, default, default, SquadOrderKind.Hold, 0, 0, 0, reserved);
            squads[3] = garrison;
            hud.Apply(frame);

            var panel = Field<RectTransform>("trainingPanel");
            Assert.That(panel.Find("Training design/Training options"), Is.Null);
            Assert.That(panel.Find("Quantity"), Is.Null);
            Assert.That(panel.Find("Destination"), Is.Null);
            Assert.That(Field<Button[]>("trainingQuantities"), Is.Null);
            Assert.That(Field<Button[]>("trainingDestinations"), Is.All.Null);
            Assert.That(Field<Button>("trainingConfirm"), Is.Null);

            var requests = new List<(int Element, int Quantity, byte Squad)>();
            hud.TrainRequested += (element, quantity, squad, forge) =>
            {
                Assert.That(forge, Is.EqualTo(TrainingForgeChoice.Auto));
                requests.Add((element, quantity, squad));
            };
            var buttons = Field<Button[]>("train");
            Assert.That(buttons[water].IsInteractable(), Is.True);
            buttons[water].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(new[] { (water, 1, (byte)4) }));
            Assert.That(buttons[wind].IsInteractable(), Is.True);
            buttons[wind].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(new[] { (water, 1, (byte)4), (wind, 1, (byte)4) }));
            Assert.That(frame.CoreBalance, Is.EqualTo(999));
            Assert.That(frame.Population, Is.EqualTo(12));
            Assert.That(frame.ReservedPopulation, Is.EqualTo(reserved));
            Assert.That(frame.Squads[3].ReservedPopulation, Is.EqualTo(reserved));
            Assert.That(frame.TrainingLanes[0].Element, Is.EqualTo(water));
            Assert.That(frame.TrainingLanes[0].TargetSquad, Is.EqualTo((byte)4));
            Assert.That(frame.TrainingLanes[0].EndTick, Is.EqualTo(120));

            squads[3] = new SquadView(4, default, default, default, default, SquadOrderKind.Hold, 0,
                rules.GarrisonCap(frame.BaseLevel) - reserved, 0, reserved);
            hud.Apply(frame);
            buttons[water].onClick.Invoke();
            Assert.That(requests, Has.Count.EqualTo(3), "4분대는 인원 상한이 없어 옛 수비대 상한을 넘어도 주문을 보냅니다.");

            squads[3] = garrison;
            Set("CoreBalance", (long)rules.TrainingCost(water, frame.MainElement) - 1);
            hud.Apply(frame);
            buttons[water].OnPointerClick(new PointerEventData(null) { button = PointerEventData.InputButton.Left });
            Assert.That(Field<TMP_Text>("battlefieldAlert").text, Is.EqualTo("원소핵이 부족합니다."));
            Assert.That(requests, Has.Count.EqualTo(3), "핵이 부족하면 새 주문을 보내지 않습니다.");

            Set("CoreBalance", 999);
            var buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Hidden).GetValue(frame);
            buildings[0] = default;
            Lanes.RemoveAt(0);
            hud.Apply(frame);
            buttons[water].onClick.Invoke();
            Assert.That(requests, Has.Count.EqualTo(3), "해당 원소의 양성소가 없으면 새 주문을 보내지 않습니다.");

            buildings[0] = new BuildingView(1, 1, BuildingKind.NatureForge, default, 1);
            Lanes.Insert(0, TrainingLaneView.Idle(1, ElementGroup.Nature));
            SetLane(water, 4, 120);
            hud.Apply(frame);
            Assert.That(Field<TMP_Text>("trainingQueue").text, Is.EqualTo("예약 8기"));
            var rows = Field<Dictionary<ulong, (Button Button, TMP_Text Label)>>("trainingOrders");
            var first = rows[91];
            Assert.That(first.Label.enabled, Is.False);
            Assert.That(((Image)first.Button.targetGraphic).sprite.name, Is.EqualTo("wind"));
            // 대기 아이콘은 7개까지 보이고 나머지는 +n을 눌러 그 칸만 펼친다.
            Assert.That(rows[97].Button.gameObject.activeSelf, Is.True);
            Assert.That(rows[98].Button.gameObject.activeSelf, Is.False);
            var more = Field<RectTransform>("trainingPanel").GetComponentsInChildren<Button>()
                .Single(button => button.name == "More waiting orders");
            Assert.That(more.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("+1"));
            more.onClick.Invoke();
            Assert.That(rows[98].Button.gameObject.activeSelf, Is.True);
            Assert.That(((RectTransform)rows[98].Button.transform).anchoredPosition.x,
                Is.GreaterThan(((RectTransform)first.Button.transform).anchoredPosition.x));
            var canceled = new List<ulong>();
            hud.TrainingCancelRequested += canceled.Add;
            rows[98].Button.onClick.Invoke();
            Assert.That(canceled, Is.EqualTo(new[] { 98UL }));
            Assert.That(orders, Has.Count.EqualTo(8));
            orders.RemoveAt(7);
            hud.Apply(frame);
            Assert.That(rows.ContainsKey(98), Is.False);
        }

        private T Field<T>(string name) => (T)typeof(CombatHud).GetField(name, Hidden).GetValue(hud);
        private void Set(string name, object value) => typeof(GameplayFrame).GetProperty(name).SetValue(frame, value);

        private List<TrainingLaneView> Lanes => (List<TrainingLaneView>)typeof(GameplayFrame).GetField("TrainingLaneBuffer", Hidden).GetValue(frame);

        /// <summary>계열의 첫 양성소(응집로 1번 건물, 점화로 2번 건물)에 양성 중인 원소를 둔다.</summary>
        private void SetLane(int element, byte target, long endTick, int waiting = 0)
        {
            ElementGroup group = rules.Elements[element].Group;
            int index = Lanes.FindIndex(lane => lane.Group == group);
            Lanes[index] = new TrainingLaneView(Lanes[index].BuildingId, group, element, target, 0, endTick, waiting);
        }

        [Test]
        public void FacilityCardShowsTheRealNextForgePrice()
        {
            int first = rules.BuildingCost(BuildingKind.NatureForge);
            Assert.AreEqual(BuildingTooltip.BuildTerms(rules, BuildingKind.NatureForge), BuildingTooltip.CardBuildTerms(rules, BuildingKind.NatureForge, -1));
            StringAssert.StartsWith($"다음 채 건설 {first * 2}핵", BuildingTooltip.CardBuildTerms(rules, BuildingKind.NatureForge, 1));
            StringAssert.StartsWith($"다음 채 건설 {first * 3}핵", BuildingTooltip.CardBuildTerms(rules, BuildingKind.NatureForge, 2));
            Assert.AreEqual($"{rules.ForgeLimit(BuildingKind.NatureForge)}채 모두 건설함", BuildingTooltip.CardBuildTerms(rules, BuildingKind.NatureForge, 3));
            // 한 채만 짓는 시설은 기본 건설비 그대로다.
            Assert.AreEqual(BuildingTooltip.BuildTerms(rules, BuildingKind.Dome), BuildingTooltip.CardBuildTerms(rules, BuildingKind.Dome, 1));
        }
    }
}
