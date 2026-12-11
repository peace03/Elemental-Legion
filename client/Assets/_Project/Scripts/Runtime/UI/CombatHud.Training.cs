using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using ElementalLegion.Shared.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>양성할 원소·수량·목적지를 선택하고 서버의 진행 상태를 표시한다.</summary>
    public sealed partial class CombatHud
    {
        private const string TrainingCoreShortage = "핵 부족";
        private const float TrainingPriceIconGap = 3;
        private Button[] trainingQuantities;
        private readonly Button[] trainingDestinations = new Button[4];
        private readonly Button[] trainingTabs = new Button[2];
        private readonly int[] lastTrainingChoice = { -1, -1 };
        private Button trainingConfirm;
        private TMP_Text trainingConfirmLabel, trainingDetail;
        private Image trainingDetailPortrait;
        private (TMP_Text Label, RectTransform Icon, long DisplayedCost)[] trainingPrices;
        private RectTransform trainingProgress;
        private Sprite[] trainingPortraits, tacticalTrainingEmblems;
        private int trainingQuantity = 1, hoveredTrainingElement = -1;
        private const byte GarrisonTrainingDestination = 4;
        private byte trainingDestination = GarrisonTrainingDestination;
        private ElementGroup trainingGroup;
        [SerializeField, Range(.2f, 1f), Tooltip("지금 양성할 수 없는 원소 칸(잠김·로스터 밖·핵 부족·인구 상한 등)의 밝기(불투명도)입니다. 그림은 채도도 낮춥니다.")]
        private float unavailableTrainingAlpha = .45f;
        private CanvasGroup[] trainingAvailability;
        private Image[] trainingIcons;
        private bool[] trainingAvailable;
        private static Material desaturatedUi;
        private static Material DesaturatedUi => desaturatedUi != null ? desaturatedUi : desaturatedUi = Resources.Load<Material>("UI/Desaturated");
        private int OrderQuantity => useElementalHudFrame ? 1 : trainingQuantity;
        private byte OrderDestination => useElementalHudFrame ? GarrisonTrainingDestination : trainingDestination;

        private void BuildTrainingPanel(ObservatoryUi ui, GameRules gameRules)
        {
            trainingPanel = (RectTransform)train[0].transform.parent;
            Transform legacyRallyButton = trainingPanel.Find("Rally");
            if (legacyRallyButton != null) legacyRallyButton.gameObject.SetActive(false);
            var background = trainingPanel.GetComponent<Image>();
            background.color = ObservatoryUi.Surface;
            background.raycastTarget = true;
            BuildManagementHeading(ui, trainingPanel, "양성");
            for (int index = 0; index < trainingTabs.Length; index++)
            {
                var group = (ElementGroup)index;
                trainingTabs[index] = ui.Button(trainingPanel, group == ElementGroup.Nature ? "자연" : "에너지",
                    12 + index * 164, 39, 160, 30, () => SetTrainingGroup(group));
            }

            int[] nextCell = new int[trainingTabs.Length];
            trainingPrices = new (TMP_Text Label, RectTransform Icon, long DisplayedCost)[train.Length];
            trainingPortraits = new Sprite[train.Length];
            trainingAvailability = new CanvasGroup[train.Length];
            trainingIcons = new Image[train.Length];
            trainingAvailable = new bool[train.Length];
            if (useElementalHudFrame) tacticalTrainingEmblems = new Sprite[train.Length];
            for (int index = 0; index < train.Length; index++)
            {
                Button button = train[index];
                var element = gameRules.Elements[index];
                int cell = nextCell[(int)element.Group]++;
                ObservatoryUi.Place((RectTransform)button.transform, Vector2.up,
                    new Vector2(12 + cell % 4 * 82, -76 - cell / 4 * 65), new Vector2(78, 60));
                ui.StyleButton(button);
                Sprite fallback = ui.Art.Element(element.Id);
                if (useElementalHudFrame)
                {
                    fallback = Resources.Load<Sprite>($"MapTestHud/TrainingEmblems/{element.Id}") ?? fallback;
                    tacticalTrainingEmblems[index] = fallback;
                }
                Sprite portrait = trainingPortraits[index] = BattlePortraits.Element(element.Id) ?? fallback;
                trainingIcons[index] = ui.Icon(button.transform, "Element icon", portrait, 26, 0, 26, 24);
                if (!button.TryGetComponent(out trainingAvailability[index]))
                    trainingAvailability[index] = button.gameObject.AddComponent<CanvasGroup>();
                ObservatoryUi.Place(labels[index].rectTransform, Vector2.up, new Vector2(0, -24), new Vector2(78, 20));
                labels[index].alignment = TextAlignmentOptions.Center;
                labels[index].fontSize = 13;
                labels[index].raycastTarget = false;
                if (!useElementalHudFrame)
                    trainingPrices[index] = BuildTrainingPrice(ui, button.transform, y: 44, width: 78,
                        height: 16, fontSize: 11, iconSize: 12, tint: ObservatoryUi.Gold);
                int elementIndex = index;
                var hover = button.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => { hoveredTrainingElement = elementIndex; RefreshTrainingDetails(); });
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => { hoveredTrainingElement = -1; RefreshTrainingDetails(); });
                hover.triggers.Add(enter);
                hover.triggers.Add(exit);
            }

            if (!useElementalHudFrame) BuildTrainingOrderControls(ui, gameRules);
            composition.transform.SetParent(trainingPanel, false);
            ObservatoryUi.Place(composition.rectTransform, Vector2.up, new Vector2(12, -347), new Vector2(324, 25));
            composition.fontSize = 12;
            composition.raycastTarget = false;
            RectTransform track = ObservatoryUi.Panel(trainingPanel, "Training progress track", 12, 374, 324, 3, ObservatoryUi.Raised);
            trainingProgress = ObservatoryUi.Panel(track, "Training progress", 0, 0, 0, 0, ObservatoryUi.Accent);
            ObservatoryUi.Fill(trainingProgress);

            GameObject queueRoot = RuntimeUiControls.CreateScrollView();
            queueRoot.name = "Training orders";
            queueRoot.transform.SetParent(trainingPanel, false);
            queueRoot.GetComponent<Image>().color = ObservatoryUi.Background;
            trainingQueueScroll = queueRoot.GetComponent<ScrollRect>();
            trainingQueueScroll.horizontalScrollbar.gameObject.SetActive(false);
            trainingQueueScroll.horizontalScrollbar = null;
            trainingQueueScroll.horizontal = false;
            trainingQueueScroll.movementType = ScrollRect.MovementType.Clamped;
            ObservatoryUi.StyleScroll(trainingQueueScroll);
            trainingQueue = ui.Label(trainingQueueScroll.content, "Training queue", "", 12, 6, 0, 300, 20, ObservatoryUi.Muted);
            if (useElementalHudFrame) BuildTacticalTrainingLayout(ui, gameRules);
            ResetTrainingSelection();
        }

        private static (TMP_Text Label, RectTransform Icon, long DisplayedCost) BuildTrainingPrice(
            ObservatoryUi ui, Transform parent, float y, float width, float height, float fontSize, float iconSize, Color tint)
        {
            RectTransform row = ObservatoryUi.Rect(parent, "Training price", 0, y, width, height);
            RectTransform icon = TacticalUiGlyph.Add(row, "Core icon", TacticalGlyph.Core, 0,
                (height - iconSize) * .5f, iconSize, iconSize, tint);

            TMP_Text label = ui.Label(row, "Training cost", "", fontSize, 0, 0, 0, height, tint);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize - 2;
            label.fontSizeMax = fontSize;
            return (label, icon, -1);
        }

        private void BuildTrainingOrderControls(ObservatoryUi ui, GameRules gameRules)
        {
            ui.Label(trainingPanel, "Quantity", "수량", 13, 12, 203, 160, 23, ObservatoryUi.Muted);
            ui.Label(trainingPanel, "Destination", "목적 분대", 13, 176, 203, 160, 23, ObservatoryUi.Muted);
            trainingQuantities = new Button[gameRules.MaxTrainingBatchCount];
            float width = 160f / trainingQuantities.Length;
            for (int index = 0; index < trainingQuantities.Length; index++)
            {
                int count = index + 1;
                trainingQuantities[index] = ui.Button(trainingPanel, count.ToString(), 12 + index * width, 226,
                    width - 4, 30, () => { trainingQuantity = count; RefreshTrainingChoices(); });
                ObservatoryUi.Fill(trainingQuantities[index].GetComponentInChildren<TMP_Text>().rectTransform);
            }
            for (int index = 0; index < trainingDestinations.Length; index++)
            {
                byte squad = (byte)(index + 1);
                trainingDestinations[index] = ui.Button(trainingPanel, squad.ToString(), 176 + index * 41, 226,
                    37, 30, () => { trainingDestination = squad; RefreshTrainingChoices(); });
                ObservatoryUi.Fill(trainingDestinations[index].GetComponentInChildren<TMP_Text>().rectTransform);
            }

            trainingDetail = ui.Label(trainingPanel, "Training detail", "", 12, 12, 257, 268, 50);
            trainingDetailPortrait = ui.Icon(trainingPanel, "Selected portrait", null, 288, 258, 48, 48);
            trainingDetailPortrait.enabled = false;
            trainingConfirm = ui.Button(trainingPanel, "양성 확정", 12, 308, 324, 35, () =>
            {
                if (CurrentPanel == HudPanelKind.Training) RequestTraining(lastTrainingChoice[(int)trainingGroup]);
            }, true);
            trainingConfirmLabel = trainingConfirm.GetComponentInChildren<TMP_Text>();
        }

        private Sprite TrainingEmblem(int element) => tacticalTrainingEmblems[element];

        private void LayoutTrainingQueue(float panelHeight) =>
            ObservatoryUi.Place((RectTransform)trainingQueueScroll.transform, Vector2.up, new Vector2(12, -384), new Vector2(324, panelHeight - 396));

        private void ResetTrainingSelection()
        {
            trainingQuantity = 1;
            trainingDestination = GarrisonTrainingDestination;
            for (int index = 0; index < lastTrainingChoice.Length; index++) lastTrainingChoice[index] = -1;
            pinnedForgeId = TrainingForgeChoice.Auto;
            expandedForges.Clear();
            if (trainingPanel != null) SetTrainingGroup(ElementGroup.Nature);
        }

        private void SetTrainingGroup(ElementGroup group)
        {
            trainingGroup = group;
            hoveredTrainingElement = -1;
            for (int index = 0; index < train.Length; index++)
                train[index].gameObject.SetActive(rules.Elements[index].Group == group);
            RefreshTrainingChoices();
        }

        private void SelectTrainingElement(int element)
        {
            if (CurrentPanel != HudPanelKind.Training || rules.Elements[element].Group != trainingGroup) return;
            lastTrainingChoice[(int)trainingGroup] = element;
            hoveredTrainingElement = -1;
            RefreshTrainingChoices();
            if (useElementalHudFrame) RequestTraining(element);
        }

        private void RefreshTrainingChoices()
        {
            int selected = lastTrainingChoice[(int)trainingGroup];
            for (int index = 0; index < trainingTabs.Length; index++) SetTrainingButtonAccent(trainingTabs[index], index == (int)trainingGroup);
            if (!useElementalHudFrame)
            {
                for (int index = 0; index < trainingQuantities.Length; index++) SetButtonAccent(trainingQuantities[index], index + 1 == trainingQuantity);
                for (int index = 0; index < trainingDestinations.Length; index++) SetButtonAccent(trainingDestinations[index], index + 1 == trainingDestination);
            }
            for (int index = 0; index < train.Length; index++) SetTrainingButtonAccent(train[index], index == selected);
            RefreshTrainingPrices();
            RefreshTrainingDetails();
        }

        private void RefreshTrainingPrices()
        {
            GameplayFrame frame = observation;
            if (frame == null) return;

            int quantity = OrderQuantity;
            for (int index = 0; index < trainingPrices.Length; index++)
            {
                if (rules.Elements[index].Group != trainingGroup) continue;
                ShowTrainingAvailability(index, TryGetTraining(index, out _, out _, out string reason) && reason == null);
                ref var price = ref trainingPrices[index];
                // 다음 1기가 들어갈 양성소의 할인 단계를 따른다. Shift를 누르면 양성소마다 1기씩 넣는 합계다.
                OrderPrice(frame, index, out long cost, out _);
                cost *= quantity;
                if (cost == price.DisplayedCost) continue;
                price.DisplayedCost = cost;
                price.Label.text = cost.ToString("N0");
                // 숫자 자릿수가 바뀔 때 기호와 숫자를 한 묶음으로 가운데에 놓는다.
                RectTransform labelRect = price.Label.rectTransform;
                float rowWidth = ((RectTransform)labelRect.parent).rect.width;
                float iconAndGap = price.Icon.rect.width + TrainingPriceIconGap;
                float labelWidth = Mathf.Min(rowWidth - iconAndGap, Mathf.Ceil(price.Label.GetPreferredValues(price.Label.text).x) + 1);
                float start = (rowWidth - iconAndGap - labelWidth) * .5f;
                price.Icon.anchoredPosition = new Vector2(start, price.Icon.anchoredPosition.y);
                labelRect.anchoredPosition = new Vector2(start + iconAndGap, 0);
                labelRect.sizeDelta = new Vector2(labelWidth, labelRect.sizeDelta.y);
            }
        }

        /// <summary>
        /// 지금 바로 양성할 수 있는 원소 칸은 원래 밝기로, 그렇지 않은 칸(로스터 밖·미해금·핵 부족·인구 상한)은
        /// 칸 전체를 어둡게 하고 그림의 채도를 낮춘다. 판정은 서버가 다시 하며 칸은 계속 눌러 이유를 볼 수 있다.
        /// </summary>
        private void ShowTrainingAvailability(int index, bool available)
        {
            if (trainingAvailable != null) trainingAvailable[index] = available;
            if (trainingAvailability?[index] != null) trainingAvailability[index].alpha = available ? 1 : unavailableTrainingAlpha;
            if (trainingIcons?[index] != null) trainingIcons[index].material = available ? null : DesaturatedUi;
        }

        /// <summary>마지막 갱신에서 그 원소 칸을 밝게(양성 가능) 보였는지.</summary>
        internal bool TrainingChoiceLooksAvailable(int index) => trainingAvailable == null || trainingAvailable[index];

        private void SetTrainingButtonAccent(Button button, bool selected)
        {
            if (useElementalHudFrame) StyleTacticalTrainingButton(button, selected);
            else SetButtonAccent(button, selected);
        }

        private void RefreshTrainingDetails()
        {
            int selected = lastTrainingChoice[(int)trainingGroup];
            int shown = hoveredTrainingElement >= 0 ? hoveredTrainingElement : selected;
            if (useElementalHudFrame)
            {
                bool available = TryGetTraining(shown, out _, out double unitSeconds, out _);
                RefreshTacticalTrainingDetails(available ? shown : -1, unitSeconds);
                return;
            }
            bool found = TryGetTraining(selected, out long cost, out double seconds, out string reason);
            trainingConfirm.interactable = found && (reason == null || reason == TrainingCoreShortage);
            trainingConfirmLabel.text = selected < 0 ? "양성 확정" : $"{names[selected]} {trainingQuantity}기 양성 · {cost:N0}핵";
            if (shown != selected) found = TryGetTraining(shown, out cost, out seconds, out reason);
            trainingDetailPortrait.enabled = found;
            if (!found)
            {
                trainingDetail.text = "양성할 원소를 선택하세요.";
                return;
            }

            trainingDetailPortrait.sprite = trainingPortraits[shown];
            string role = TrainingRole(rules.Elements[shown].Role);
            string detail = $"{names[shown]} · {role} · 총 {cost:N0}핵 · {seconds:0.#}초/기\n{TrainingCombatText(rules, observation, shown)}";
            trainingDetail.text = reason == null ? detail : $"{detail}\n{reason}";
        }

        internal static string TrainingCombatText(GameRules rules, GameplayFrame frame, int element)
        {
            var (heals, power, range) = TrainingCombatValues(rules, frame, element, TrainingForgeChoice.Auto);
            return heals ? $"회복 거리 {range:0.##}m · 회복량 {power:0.##}" : $"사거리 {range:0.##}m · 공격력 {power:0.##}";
        }

        private static (bool Heals, float Power, float Range) TrainingCombatValues(GameRules rules, GameplayFrame frame, int element, int pinned)
        {
            ElementDefinition definition = rules.Elements[element];
            if (definition.Effect == EffectKind.Heal) return (true, definition.Heal, definition.Range);
            float bonus = TryGetTargetLane(rules, frame, definition.Group, pinned, out _, out BuildingView forge, out _) && forge.Id != 0
                ? rules.TrainingAttackBonus(forge.Kind, forge.UpgradeRanks) : 0;
            return (false, definition.Attack * (1 + bonus), definition.Range);
        }

        private static string TrainingRole(UnitRole role) => role switch
        {
            UnitRole.Melee => "근접",
            UnitRole.Mid => "중거리",
            UnitRole.Ranged => "원거리",
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };

        private bool TryGetTraining(int element, out long cost, out double seconds, out string reason)
        {
            cost = 0;
            seconds = 0;
            reason = null;
            GameplayFrame frame = observation;
            int quantity = OrderQuantity;
            if (frame == null || element < 0 || element >= rules.Elements.Count ||
                quantity < 1 || quantity > rules.MaxTrainingBatchCount) return false;

            int forges = OrderPrice(frame, element, out long unitCost, out _);
            cost = unitCost * quantity;
            // Shift 주문은 완공 양성소마다 같은 수량을 넣는다. 인구·수비대·핵은 전체로 판정한다.
            quantity *= Math.Max(1, forges);
            seconds = rules.TrainingSeconds(element, frame.MainElement);
            bool nature = rules.Elements[element].Group == ElementGroup.Nature;
            // 양성 목록은 주력 원소와 전향으로 얻은 원소뿐이다. 판정은 서버가 다시 한다.
            if (!frame.InRoster(element))
                reason = "전향으로 획득 필요";
            else if (!rules.IsUnlocked(frame.BaseLevel, nature ? "forge_nature" : "forge_energy") || forges == 0)
                reason = "미해금 · 양성소 필요";
            else if (frame.Population + frame.ReservedPopulation + quantity > frame.PopulationCap)
                reason = "인구 상한";
            else if (frame.CoreBalance < cost)
                reason = TrainingCoreShortage;
            return true;
        }

        /// <summary>자동 배정 기준으로 다음 1기의 가격이다. 원소 카드처럼 양성 창 밖에서 쓴다.</summary>
        internal static bool TryGetForgePrice(GameRules rules, GameplayFrame frame, int element, out int price)
        {
            bool found = TryGetTargetLane(rules, frame, rules.Elements[element].Group, TrainingForgeChoice.Auto, out _, out BuildingView forge, out _);
            price = rules.TrainingCost(element, frame.MainElement, forge.UpgradeRanks);
            return found;
        }

        /// <summary>
        /// 지금 주문하면 받을 양성소 수와 1회분 가격이다. Shift를 누르면 같은 계열 양성소 전부(각자 할인 적용), 아니면 고정·자동 대상 하나다.
        /// </summary>
        private int OrderPrice(GameplayFrame frame, int element, out long price, out int forgeTarget)
        {
            ElementGroup group = rules.Elements[element].Group;
            price = 0;
            if (ShiftHeld)
            {
                forgeTarget = TrainingForgeChoice.EachForge;
                int forges = 0;
                foreach (TrainingLaneView lane in frame.TrainingLanes)
                {
                    if (lane.Group != group) continue;
                    forges++;
                    price += rules.TrainingCost(element, frame.MainElement, OwnForge(frame, lane.BuildingId).UpgradeRanks);
                }
                if (forges > 0) return forges;
                price = rules.TrainingCost(element, frame.MainElement);
                return 0;
            }
            forgeTarget = PinnedFor(group);
            bool found = TryGetTargetLane(rules, frame, group, forgeTarget, out _, out BuildingView forge, out _);
            price = rules.TrainingCost(element, frame.MainElement, forge.UpgradeRanks);
            return found ? 1 : 0;
        }

        private static float TrainingAmount(long tick, TrainingLaneView lane) =>
            !lane.Active ? 0 : lane.EndTick == lane.StartTick ? 1 : Mathf.Clamp01((float)(tick - lane.StartTick) / (lane.EndTick - lane.StartTick));

        private string TrainingLaneStatus(GameplayFrame frame, ElementGroup group)
        {
            var text = new System.Text.StringBuilder();
            int number = 0;
            foreach (TrainingLaneView lane in frame.TrainingLanes)
            {
                if (lane.Group != group) continue;
                if (text.Length > 0) text.Append("  ");
                text.Append(ForgeName(group, ++number));
                if (!lane.Active) text.Append(" 대기");
                else text.Append(' ').Append(names[lane.Element]).Append('→').Append(TrainingDestination(lane.TargetSquad))
                    .Append(' ').AppendFormat("{0:0.0}초", Math.Max(0, lane.EndTick - frame.Tick) * rules.DeltaTime);
            }
            return number > 0 ? text.ToString() : $"{(group == ElementGroup.Nature ? "응집로" : "점화로")} 없음";
        }

        private void RefreshTraining()
        {
            GameplayFrame frame = observation;
            if (frame == null || trainingPanel != null && CurrentPanel != HudPanelKind.Training) return;
            composition.text = $"{TrainingLaneStatus(frame, ElementGroup.Nature)}   {TrainingLaneStatus(frame, ElementGroup.Energy)}";
            if (trainingPanel == null)
            {
                for (int index = 0; index < train.Length; index++)
                {
                    train[index].interactable = TryGetTraining(index, out long cost, out double seconds, out string reason) &&
                        (reason == null || reason == TrainingCoreShortage);
                    string name = index == frame.MainElement ? $"{names[index]} (주력)" : names[index];
                    labels[index].text = $"{name}\n{TrainingRole(rules.Elements[index].Role)} · 총 {cost:N0}핵 · {seconds:0.#}초/기\n{reason ?? "양성"}";
                }
                return;
            }

            if (useElementalHudFrame)
            {
                if (lastTrainingChoice[(int)ElementGroup.Nature] < 0 && rules.Elements[frame.MainElement].Group == ElementGroup.Nature)
                {
                    lastTrainingChoice[(int)ElementGroup.Nature] = frame.MainElement;
                    if (trainingGroup == ElementGroup.Nature) RefreshTrainingChoices();
                }
            }
            // 기본 패널의 진행 막대는 지금 고른 원소 계열의 양성소를 따른다. 두 시설의 상태는 위 문구에 함께 나온다.
            else trainingProgress.anchorMax = new Vector2(TryGetTargetLane(rules, frame, trainingGroup, PinnedFor(trainingGroup), out TrainingLaneView target, out _, out _)
                ? TrainingAmount(frame.Tick, target) : 0, 1);
            for (int index = 0; index < labels.Length; index++)
                labels[index].text = !useElementalHudFrame && index == frame.MainElement ? $"{names[index]} (주력)" : names[index];
            RefreshTrainingPrices();
            UpdateTrainingQueue(frame.TrainingQueue);
            RefreshTrainingDetails();
        }
    }
}
