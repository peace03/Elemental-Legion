using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>
    /// 응집로·점화로가 여러 채일 때 건물별 대기열, 다음 1기가 들어갈 양성소(자동·고정), 맵의 건물별 진행 표식을 다룬다.
    /// 시간은 받은 대기열과 공유 규칙으로 계산해 표시만 한다. 주문을 어느 건물에 넣을지는 서버가 정한다.
    /// </summary>
    public sealed partial class CombatHud
    {
        private const int ForgeIconsCollapsed = 7, ForgeIconsPerLine = 8;
        private const float ForgeRowWidth = 470, ForgeRowHeight = 112, ForgeRowGap = 6, ForgeIconStride = 44, ForgeIconSize = 40;
        private static readonly Color32 ForgeShortage = new Color32(255, 128, 104, 255);
        private static Sprite forgeRingSprite;
        private int pinnedForgeId;
        private bool shiftWasHeld;
        private readonly HashSet<int> expandedForges = new();
        private readonly List<ForgeRow> forgeRows = new();
        private readonly List<ForgeBadge> forgeBadges = new();
        private readonly List<Rect> placedForgeBadges = new();
        private readonly List<TrainingOrderView> forgeOrders = new();

        private sealed class ForgeRow
        {
            public RectTransform Root, Track, Bar, Tag;
            public LegionUiFrame Frame;
            public TMP_Text Name, TagLabel, Total, Remaining, Waiting, MoreLabel;
            public Image Emblem;
            public Button More;
            public int BuildingId;
        }

        private sealed class ForgeBadge
        {
            public RectTransform Root, Tag;
            public Image Fill, Emblem;
            public TMP_Text Name, Time, More, TagLabel;
        }

        private static bool ShiftHeld => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;

        /// <summary>같은 계열 안에서 먼저 지은 순서로 매긴 화면 번호다(1부터).</summary>
        internal static int ForgeNumber(GameplayFrame frame, TrainingLaneView lane)
        {
            int number = 0;
            foreach (TrainingLaneView other in frame.TrainingLanes)
            {
                if (other.Group != lane.Group) continue;
                number++;
                if (other.BuildingId == lane.BuildingId) break;
            }
            return number;
        }

        internal static string ForgeName(ElementGroup group, int number) =>
            $"{(group == ElementGroup.Nature ? "응집로" : "점화로")} {number}";

        private static int ForgeCount(GameplayFrame frame, ElementGroup group)
        {
            int count = 0;
            foreach (TrainingLaneView lane in frame.TrainingLanes) if (lane.Group == group) count++;
            return count;
        }

        /// <summary>그 양성소의 대기분까지 모두 끝나기까지 남은 틱이다. 서버 자동 배정의 첫 기준과 같다.</summary>
        internal static long LaneRemainingTicks(GameRules rules, GameplayFrame frame, TrainingLaneView lane)
        {
            if (!lane.Active) return 0;
            long ticks = Math.Max(0, lane.EndTick - frame.Tick);
            foreach (TrainingOrderView order in frame.TrainingQueue)
                if (order.BuildingId == lane.BuildingId)
                    ticks += TrainingForgeChoice.TrainingTicks(rules, order.Element, frame.MainElement);
            return ticks;
        }

        private static BuildingView OwnForge(GameplayFrame frame, int id)
        {
            foreach (BuildingView building in frame.Buildings)
                if (building.Id == id && building.OwnerId == frame.PlayerId) return building;
            return default;
        }

        /// <summary>
        /// 다음 1기가 들어갈 양성소다. 같은 계열에 고정한 양성소가 있으면 그것을, 없으면 서버와 같은 자동 규칙으로 고른다.
        /// </summary>
        internal static bool TryGetTargetLane(GameRules rules, GameplayFrame frame, ElementGroup group, int pinned,
            out TrainingLaneView target, out BuildingView forge, out long remaining)
        {
            target = default;
            forge = default;
            remaining = 0;
            bool found = false;
            foreach (TrainingLaneView lane in frame.TrainingLanes)
                if (lane.Group == group && lane.BuildingId == pinned)
                {
                    target = lane;
                    forge = OwnForge(frame, lane.BuildingId);
                    remaining = LaneRemainingTicks(rules, frame, lane);
                    return true;
                }
            foreach (TrainingLaneView lane in frame.TrainingLanes)
            {
                if (lane.Group != group) continue;
                BuildingView building = OwnForge(frame, lane.BuildingId);
                long ticks = LaneRemainingTicks(rules, frame, lane);
                if (found && !TrainingForgeChoice.Prefers(ticks, building.UpgradeRanks, lane.BuildingId,
                        remaining, forge.UpgradeRanks, target.BuildingId)) continue;
                target = lane;
                forge = building;
                remaining = ticks;
                found = true;
            }
            return found;
        }

        /// <summary>이 계열에 고정한 양성소 ID다. 다른 계열을 고정했으면 자동이다.</summary>
        private int PinnedFor(ElementGroup group)
        {
            GameplayFrame frame = observation;
            if (frame == null || pinnedForgeId == TrainingForgeChoice.Auto) return TrainingForgeChoice.Auto;
            foreach (TrainingLaneView lane in frame.TrainingLanes)
                if (lane.BuildingId == pinnedForgeId) return lane.Group == group ? pinnedForgeId : TrainingForgeChoice.Auto;
            return TrainingForgeChoice.Auto;
        }

        /// <summary>패널 칸이나 맵에서 고른 양성소를 고정한다. 이미 고정한 양성소를 다시 고르면 자동으로 돌아간다.</summary>
        internal void TogglePinnedForge(int buildingId)
        {
            GameplayFrame frame = observation;
            if (frame == null) return;
            foreach (TrainingLaneView lane in frame.TrainingLanes)
            {
                if (lane.BuildingId != buildingId) continue;
                pinnedForgeId = pinnedForgeId == buildingId ? TrainingForgeChoice.Auto : buildingId;
                if (lane.Group != trainingGroup) SetTrainingGroup(lane.Group);
                else RefreshTrainingChoices();
                RefreshTraining();
                return;
            }
        }

        /// <summary>시설 카드의 "여기서 양성": 양성 창을 열고 그 양성소를 고정한다.</summary>
        internal void TrainAtForge(int buildingId)
        {
            SetPanel(HudPanelKind.Training);
            pinnedForgeId = TrainingForgeChoice.Auto;
            TogglePinnedForge(buildingId);
        }

        private bool TryGetGarrisonSeats(GameplayFrame frame, out int used, out int cap)
        {
            used = cap = 0;
            if (frame.BaseLevel < 1 || frame.BaseLevel > rules.MaxBaseLevel || frame.Squads.Length != 4) return false;
            SquadView garrison = frame.Squads[3];
            used = garrison.JoinedCount + garrison.ReinforcingCount + garrison.ReservedPopulation;
            cap = rules.GarrisonCap(frame.BaseLevel);
            return true;
        }

        // 4분대(본진)는 일반 분대가 되어 인원 상한이 없다. 이전 화면 경로와의 호환을 위해 항상 false다.
        private bool GarrisonFull(GameplayFrame frame) => false;

        private void TickForgeShift()
        {
            bool held = ShiftHeld;
            if (held == shiftWasHeld) return;
            shiftWasHeld = held;
            if (CurrentPanel == HudPanelKind.Training && trainingPanel != null) RefreshTrainingChoices();
        }

        private static long Seconds(GameRules rules, long ticks) => (long)Math.Ceiling(ticks * rules.DeltaTime);

        /// <summary>원소 아래 한 줄: 자동·고정 대상과 지금 누르면 완성되는 시각, Shift를 누르는 동안은 건물마다 1기씩 넣을 때 가장 늦는 시각.</summary>
        private string ForgeSummary(int shown, out bool alert)
        {
            alert = false;
            GameplayFrame frame = observation;
            if (frame == null) return "원소 선택";
            string kind = trainingGroup == ElementGroup.Nature ? "응집로" : "점화로";
            int forges = ForgeCount(frame, trainingGroup);
            if (forges == 0) return $"{kind} 없음 · 건설 창에서 지으면 양성할 수 있습니다";
            if (GarrisonFull(frame))
            {
                alert = true;
                return "수비대 자리 없음 · 예약을 취소하거나 병력을 내보내야 주문 가능";
            }
            int element = shown;
            if (element < 0 || element >= rules.Elements.Count || rules.Elements[element].Group != trainingGroup)
                for (element = 0; element < rules.Elements.Count; element++)
                    if (rules.Elements[element].Group == trainingGroup && element != frame.MainElement) break;
            if (element >= rules.Elements.Count) return "원소 선택";
            long unit = TrainingForgeChoice.TrainingTicks(rules, element, frame.MainElement);
            if (ShiftHeld)
            {
                long slowest = 0;
                foreach (TrainingLaneView lane in frame.TrainingLanes)
                    if (lane.Group == trainingGroup) slowest = Math.Max(slowest, LaneRemainingTicks(rules, frame, lane) + unit);
                return $"Shift · {forges}기 모두 <b>{Seconds(rules, slowest)}초</b> 뒤 완성";
            }
            int pinned = PinnedFor(trainingGroup);
            TryGetTargetLane(rules, frame, trainingGroup, pinned, out TrainingLaneView target, out _, out long remaining);
            string name = ForgeName(trainingGroup, ForgeNumber(frame, target));
            string head = forges == 1 ? name : $"{(pinned != TrainingForgeChoice.Auto ? "고정" : "자동")} → {name}";
            string text = $"{head} · 지금 누르면 <b>{Seconds(rules, remaining + unit)}초</b> 뒤 완성";
            int main = frame.MainElement;
            if (element != main && main >= 0 && main < rules.Elements.Count && rules.Elements[main].Group == trainingGroup)
                text += $" <size=80%>(주력 {names[main]} {Seconds(rules, remaining + TrainingForgeChoice.TrainingTicks(rules, main, main))}초)</size>";
            return text;
        }

        private void RefreshForgeSummary(int shown)
        {
            if (trainingUnitTime == null) return;
            trainingUnitTime.text = ForgeSummary(shown, out bool alert);
            trainingUnitTime.color = alert ? ForgeShortage : (Color)TrainingMuted;
            if (observation == null) return;
            bool dim = alert || ForgeCount(observation, trainingGroup) == 0;
            for (int index = 0; index < train.Length; index++)
            {
                if (!train[index].TryGetComponent(out CanvasGroup group)) group = train[index].gameObject.AddComponent<CanvasGroup>();
                // 양성소 부족으로 흐리게 하는 것과 칸마다 양성할 수 없어 흐리게 하는 것(ShowTrainingAvailability)을 함께 지킨다.
                group.alpha = dim || !TrainingChoiceLooksAvailable(index) ? unavailableTrainingAlpha : 1;
            }
            for (int index = 0; index < trainingTabs.Length; index++)
            {
                var tabGroup = (ElementGroup)index;
                trainingTabs[index].GetComponentInChildren<TMP_Text>().text =
                    $"{(tabGroup == ElementGroup.Nature ? "자연 원소 · 응집로" : "에너지 원소 · 점화로")} {ForgeCount(observation, tabGroup)}";
            }
        }

        private void BuildForgeQueueLayout(ObservatoryUi ui)
        {
            MoveTrainingRect(trainingUnitTime.rectTransform, tacticalTrainingContent, 36, 618, 492, 38);
            trainingUnitTime.alignment = TextAlignmentOptions.MidlineLeft;
            trainingUnitTime.fontSize = 20;
            trainingUnitTime.richText = true;
            trainingUnitTime.textWrappingMode = TextWrappingModes.NoWrap;
            trainingUnitTime.enableAutoSizing = true;
            trainingUnitTime.fontSizeMin = 12;
            trainingUnitTime.fontSizeMax = 20;
            foreach (Button tab in trainingTabs) tab.GetComponentInChildren<TMP_Text>().fontSize = 19;
            MoveTrainingRect((RectTransform)trainingQueueScroll.transform, tacticalTrainingContent, 36, 662,
                492, TacticalTrainingDesignHeight - 662 - 28);
            // 예약 수와 수비대 자리는 제목 줄 오른쪽에 둔다.
            MoveTrainingRect(trainingQueue.rectTransform, tacticalTrainingContent, 250, 106, 216, 36);
            trainingQueue.alignment = TextAlignmentOptions.MidlineRight;
            trainingQueue.fontSize = 18;
        }

        private ForgeRow TakeForgeRow(int index)
        {
            while (forgeRows.Count <= index)
            {
                RectTransform parent = trainingQueueScroll.content;
                var row = new ForgeRow();
                row.Root = ObservatoryUi.Panel(parent, "Forge queue", 0, 0, ForgeRowWidth, ForgeRowHeight, TrainingCard, true);
                // 대기 주문 버튼이 칸 위에 그려지도록 칸은 앞쪽 형제에 둔다.
                row.Root.SetSiblingIndex(forgeRows.Count);
                row.Frame = row.Root.GetComponent<LegionUiFrame>();
                var pin = row.Root.gameObject.AddComponent<Button>();
                pin.targetGraphic = row.Frame;
                pin.transition = Selectable.Transition.None;
                pin.onClick.AddListener(() => TogglePinnedForge(row.BuildingId));
                row.Name = RowLabel(row.Root, "Forge name", 21, 12, 4, 130, 30, TrainingGold);
                row.Tag = ObservatoryUi.Panel(row.Root, "Forge tag", 0, 8, 50, 24, TrainingGold);
                row.Tag.GetComponent<Graphic>().raycastTarget = false;
                row.TagLabel = RowLabel(row.Tag, "Tag", 16, 0, 0, 50, 24, new Color32(37, 30, 22, 255));
                row.TagLabel.alignment = TextAlignmentOptions.Center;
                row.Total = RowLabel(row.Root, "Total time", 18, 190, 4, 268, 30, TrainingMuted);
                row.Total.alignment = TextAlignmentOptions.MidlineRight;
                row.Emblem = skin.Icon(row.Root, "Active emblem", null, 12, 34, 32, 32);
                row.Emblem.raycastTarget = false;
                row.Track = ObservatoryUi.Panel(row.Root, "Progress bar", 56, 44, 320, 12, new Color32(24, 22, 20, 255));
                row.Track.GetComponent<LegionUiFrame>().Style(6, 1.2f, TrainingBronze);
                row.Track.GetComponent<Graphic>().raycastTarget = false;
                row.Bar = ObservatoryUi.Panel(row.Track, "Training progress", 6, 3.5f, 0, 5, new Color32(244, 191, 110, 255));
                row.Bar.GetComponent<Graphic>().raycastTarget = false;
                row.Remaining = RowLabel(row.Root, "Time remaining", 21, 382, 34, 76, 32, TrainingPaper);
                row.Remaining.alignment = TextAlignmentOptions.MidlineRight;
                row.Waiting = RowLabel(row.Root, "Waiting", 17, 12, 68, 44, 40, TrainingMuted);
                row.Waiting.text = "대기";
                row.More = skin.Button(row.Root, "", ForgeRowWidth - 62, 72, 52, 32, () =>
                {
                    if (!expandedForges.Remove(row.BuildingId)) expandedForges.Add(row.BuildingId);
                    LayoutForgeQueues();
                });
                row.More.name = "More waiting orders";
                StyleTacticalTrainingButton(row.More, false);
                row.MoreLabel = row.More.GetComponentInChildren<TMP_Text>();
                ObservatoryUi.Fill(row.MoreLabel.rectTransform);
                row.MoreLabel.fontSize = 17;
                row.MoreLabel.alignment = TextAlignmentOptions.Center;
                forgeRows.Add(row);
            }
            return forgeRows[index];
        }

        private TMP_Text RowLabel(Transform parent, string name, float size, float x, float y, float width, float height, Color color)
        {
            TMP_Text label = skin.Label(parent, name, "", size, x, y, width, height, color);
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            return label;
        }

        /// <summary>현재 탭 계열의 양성소마다 한 칸을 그리고, 대기 주문 취소 버튼을 그 칸 아래에 놓는다.</summary>
        private void LayoutForgeQueues()
        {
            GameplayFrame frame = observation;
            RectTransform content = trainingQueueScroll.content;
            int shown = 0;
            float top = 0;
            // 다른 계열의 대기 주문은 그 탭에서만 보인다.
            foreach (var order in trainingOrders.Values) order.Button.gameObject.SetActive(false);
            if (frame != null)
            {
                int pinned = PinnedFor(trainingGroup);
                if (pinnedForgeId != TrainingForgeChoice.Auto && pinned == TrainingForgeChoice.Auto && !HasLane(frame, pinnedForgeId))
                    pinnedForgeId = TrainingForgeChoice.Auto;
                bool hasTarget = TryGetTargetLane(rules, frame, trainingGroup, pinned, out TrainingLaneView target, out _, out _);
                bool shift = ShiftHeld;
                int number = 0;
                foreach (TrainingLaneView lane in frame.TrainingLanes)
                {
                    if (lane.Group != trainingGroup) continue;
                    ForgeRow row = TakeForgeRow(shown++);
                    row.BuildingId = lane.BuildingId;
                    row.Root.gameObject.SetActive(true);
                    row.Name.text = ForgeName(lane.Group, ++number);
                    bool isPinned = lane.BuildingId == pinned;
                    bool next = shift || hasTarget && target.BuildingId == lane.BuildingId;
                    row.Tag.gameObject.SetActive(next);
                    if (next)
                    {
                        row.TagLabel.text = isPinned ? "고정" : "다음";
                        row.Tag.anchoredPosition = new Vector2(16 + row.Name.GetPreferredValues(row.Name.text).x, -8);
                    }
                    row.Frame.color = isPinned ? TrainingSelected : TrainingCard;
                    row.Frame.Style(7, isPinned ? 1.8f : 1f, isPinned ? TrainingGold : TrainingBronze);

                    forgeOrders.Clear();
                    foreach (TrainingOrderView order in frame.TrainingQueue)
                        if (order.BuildingId == lane.BuildingId) forgeOrders.Add(order);
                    long total = LaneRemainingTicks(rules, frame, lane);
                    row.Total.text = lane.Active ? $"{1 + forgeOrders.Count}기 · 전부 {Seconds(rules, total)}초" : "비어 있음";
                    row.Emblem.enabled = lane.Active;
                    if (lane.Active) row.Emblem.sprite = trainingPortraits[lane.Element];
                    row.Remaining.text = lane.Active ? $"{Seconds(rules, Math.Max(0, lane.EndTick - frame.Tick))}초" : string.Empty;
                    float width = (row.Track.sizeDelta.x - 12) * TrainingAmount(frame.Tick, lane);
                    row.Bar.sizeDelta = new Vector2(width, 5);

                    bool expanded = expandedForges.Contains(lane.BuildingId);
                    int visible = expanded ? forgeOrders.Count : Math.Min(forgeOrders.Count, ForgeIconsCollapsed);
                    int hidden = forgeOrders.Count - visible;
                    row.Waiting.gameObject.SetActive(forgeOrders.Count > 0);
                    row.More.gameObject.SetActive(hidden > 0 || expanded && forgeOrders.Count > ForgeIconsCollapsed);
                    row.MoreLabel.text = hidden > 0 ? $"+{hidden}" : "접기";
                    for (int index = 0; index < forgeOrders.Count; index++)
                    {
                        if (!trainingOrders.TryGetValue(forgeOrders[index].Id, out var order)) continue;
                        var rect = (RectTransform)order.Button.transform;
                        bool show = index < visible;
                        order.Button.gameObject.SetActive(show);
                        if (!show) continue;
                        rect.SetAsLastSibling();
                        ObservatoryUi.Place(rect, Vector2.up, new Vector2(56 + index % ForgeIconsPerLine * ForgeIconStride,
                            -(top + 68 + index / ForgeIconsPerLine * ForgeIconStride)), new Vector2(ForgeIconSize, ForgeIconSize));
                    }
                    int lines = Math.Max(1, (visible + ForgeIconsPerLine - 1) / ForgeIconsPerLine);
                    float height = ForgeRowHeight + (lines - 1) * ForgeIconStride;
                    ObservatoryUi.Place(row.Root, Vector2.up, new Vector2(0, -top), new Vector2(ForgeRowWidth, height));
                    top += height + ForgeRowGap;
                }
            }
            for (int index = shown; index < forgeRows.Count; index++) forgeRows[index].Root.gameObject.SetActive(false);
            content.sizeDelta = new Vector2(0, Mathf.Max(0, top - ForgeRowGap));
            trainingQueueScroll.verticalScrollbar.gameObject.SetActive(content.sizeDelta.y > trainingQueueScroll.viewport.rect.height);

            int waiting = frame?.TrainingQueue.Count ?? 0;
            if (frame != null && GarrisonFull(frame) && TryGetGarrisonSeats(frame, out int used, out int cap))
            {
                trainingQueue.text = $"수비대 자리 {used}/{cap}";
                trainingQueue.color = ForgeShortage;
            }
            else
            {
                trainingQueue.text = $"예약 {waiting}기";
                trainingQueue.color = TrainingMuted;
            }
        }

        private static bool HasLane(GameplayFrame frame, int id)
        {
            foreach (TrainingLaneView lane in frame.TrainingLanes) if (lane.BuildingId == id) return true;
            return false;
        }

        /// <summary>맵의 각 양성소 아래에 지금 만드는 원소·남은 초·대기 수를 링으로 그린다. 패널을 닫아도 보인다.</summary>
        private void RefreshForgeBadges()
        {
            int count = 0;
            GameplayFrame frame = observation;
            placedForgeBadges.Clear();
            if (frame != null && frame.SpatialReady && visuals != null && useElementalHudFrame)
            {
                bool panelOpen = CurrentPanel == HudPanelKind.Training;
                // 열린 양성 창 아래에 깔리는 표식은 창 테두리로 비쳐 보이므로 그리지 않는다.
                Rect covered = default;
                if (panelOpen && trainingPanel != null)
                {
                    var corners = new Vector3[4];
                    trainingPanel.GetWorldCorners(corners);
                    Vector3 min = buildingTimerLayer.InverseTransformPoint(corners[0]), max = buildingTimerLayer.InverseTransformPoint(corners[2]);
                    covered = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                }
                foreach (TrainingLaneView lane in frame.TrainingLanes)
                {
                    if (!lane.Active && !panelOpen) continue;
                    BuildingView building = OwnForge(frame, lane.BuildingId);
                    if (building.Id == 0) continue;
                    Vector3 point = worldCamera.WorldToScreenPoint(new Vector3(building.Position.X, 0, building.Position.Y));
                    if (point.z <= 0 || !worldCamera.pixelRect.Contains(point) ||
                        !RectTransformUtility.ScreenPointToLocalPointInRectangle(buildingTimerLayer, point, null, out Vector2 local)) continue;
                    ForgeBadge badge = TakeForgeBadge(count++);
                    int waiting = lane.Active ? lane.WaitingCount : 0;
                    badge.Name.text = ForgeName(lane.Group, ForgeNumber(frame, lane));
                    badge.Time.text = lane.Active ? $"{Seconds(rules, Math.Max(0, lane.EndTick - frame.Tick))}초" : "비어 있음";
                    badge.More.text = waiting > 0 ? $"+{waiting}" : string.Empty;
                    badge.Emblem.enabled = lane.Active;
                    if (lane.Active) badge.Emblem.sprite = trainingPortraits[lane.Element];
                    badge.Fill.fillAmount = TrainingAmount(frame.Tick, lane);
                    bool pinned = lane.BuildingId == pinnedForgeId && panelOpen;
                    bool next = !pinned && panelOpen && lane.Group == trainingGroup &&
                        TryGetTargetLane(rules, frame, lane.Group, PinnedFor(lane.Group), out TrainingLaneView target, out _, out _) &&
                        target.BuildingId == lane.BuildingId;
                    badge.Tag.gameObject.SetActive(pinned || next);
                    badge.TagLabel.text = pinned ? "고정" : "다음";
                    // 가까이 지은 양성소끼리 표식이 겹치면 아래로 비켜 놓는다.
                    Vector2 size = badge.Root.sizeDelta;
                    var rect = new Rect(local.x - size.x * .5f, local.y - 34 - size.y, size.x, size.y);
                    for (int attempt = 0; attempt < 6 && Overlaps(rect); attempt++) rect.y -= size.y + 4;
                    if (covered.Overlaps(rect))
                    {
                        count--;
                        continue;
                    }
                    placedForgeBadges.Add(rect);
                    badge.Root.anchoredPosition = new Vector2(rect.x, rect.yMax);
                    badge.Root.gameObject.SetActive(true);
                }
            }
            for (int index = count; index < forgeBadges.Count; index++) forgeBadges[index].Root.gameObject.SetActive(false);
        }

        private bool Overlaps(Rect rect)
        {
            foreach (Rect placed in placedForgeBadges) if (placed.Overlaps(rect)) return true;
            return false;
        }

        private ForgeBadge TakeForgeBadge(int index)
        {
            while (forgeBadges.Count <= index)
            {
                var badge = new ForgeBadge();
                badge.Root = ObservatoryUi.Panel(buildingTimerLayer, "Forge badge", 0, 0, 150, 46, new Color32(24, 23, 23, 230));
                badge.Root.anchorMin = badge.Root.anchorMax = buildingTimerLayer.pivot;
                badge.Root.pivot = Vector2.up;
                var frame = badge.Root.GetComponent<LegionUiFrame>();
                frame.Style(7, 1.2f, TrainingBronze);
                frame.raycastTarget = false;
                Image track = skin.Icon(badge.Root, "Ring track", RingSprite(), 5, 5, 36, 36);
                track.color = new Color32(99, 83, 62, 255);
                badge.Fill = skin.Icon(badge.Root, "Ring progress", RingSprite(), 5, 5, 36, 36);
                badge.Fill.color = new Color32(244, 191, 110, 255);
                badge.Fill.type = Image.Type.Filled;
                badge.Fill.fillMethod = Image.FillMethod.Radial360;
                badge.Fill.fillOrigin = (int)Image.Origin360.Top;
                badge.Fill.fillClockwise = true;
                badge.Emblem = skin.Icon(badge.Root, "Active emblem", null, 12, 12, 22, 22);
                foreach (Image image in new[] { track, badge.Fill, badge.Emblem }) image.raycastTarget = false;
                badge.Name = RowLabel(badge.Root, "Forge name", 14, 47, 3, 98, 20, TrainingPaper);
                badge.Time = RowLabel(badge.Root, "Time remaining", 14, 47, 23, 60, 20, TrainingGold);
                badge.More = RowLabel(badge.Root, "Waiting", 13, 100, 23, 44, 20, TrainingMuted);
                badge.More.alignment = TextAlignmentOptions.MidlineRight;
                badge.Tag = ObservatoryUi.Panel(badge.Root, "Forge tag", 104, 4, 40, 17, TrainingGold);
                badge.Tag.GetComponent<Graphic>().raycastTarget = false;
                badge.TagLabel = RowLabel(badge.Tag, "Tag", 12, 0, 0, 40, 17, new Color32(37, 30, 22, 255));
                badge.TagLabel.alignment = TextAlignmentOptions.Center;
                forgeBadges.Add(badge);
            }
            return forgeBadges[index];
        }

        /// <summary>진행 링에 쓰는 고리 모양 스프라이트다. UI 키트에 원형 스프라이트가 없어 한 번 만들어 공유한다.</summary>
        private static Sprite RingSprite()
        {
            if (forgeRingSprite != null) return forgeRingSprite;
            const int size = 64;
            const float outer = 31, inner = 26;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Forge ring", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            float center = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    float alpha = Mathf.Clamp01(Mathf.Min(outer - distance, distance - inner) + .5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            forgeRingSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100);
            forgeRingSprite.hideFlags = HideFlags.DontSave;
            return forgeRingSprite;
        }
    }
}
