using System;
using ElementalLegion.Client.Input;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        internal event Action<byte> SquadSelected;
        private readonly Button[] squadButtons = new Button[5];
        private readonly TMP_Text[] squadLabels = new TMP_Text[5];
        private readonly TMP_Text[] tacticalRomanLabels = new TMP_Text[5];
        private readonly TMP_Text[] tacticalSquadKeys = new TMP_Text[5];
        private readonly LegionUiFrame[] battlefieldSquadBadges = new LegionUiFrame[4];
        private byte selectedSquadMask = 1;
        private readonly string[] squadHotkeys = { "1", "2", "3", "4", "5" };
        [SerializeField, Min(.01f), Tooltip("유닛 전송 빛이 닿은 칸을 밝히는 시간(초)입니다.")] private float transferArrivalSeconds = .42f;
        private SolarFlareWindowEffect quickTransferFlare;
        private LegionUiFrame quickTransferArrival;
        private double quickTransferArrivedAt;
        [Header("양자 이동 표시")]
        [SerializeField, Min(24), Tooltip("귀환 버튼과 상태 표시의 행 높이(화면 단위)입니다.")] private float recallRowHeight = 40;
        [SerializeField, Min(0), Tooltip("귀환 버튼과 상태 표시 사이의 간격(화면 단위)입니다.")] private float recallRowSpacing = 6;
        [SerializeField, Min(8), Tooltip("귀환 버튼과 상태 표시의 글자 크기입니다.")] private float recallFontSize = 11;
        private Button recall;
        private TMP_Text recallLabel, recallStatus;
        private string recallKey = "R";
        private string moveDestinationFeedback;
        internal event Action RecallRequested;

        private void BuildBattlefieldSquadBadges(ObservatoryUi ui)
        {
            RectTransform layer = ObservatoryUi.Rect(hudRect, "Battlefield squad badges", 0, 0, 0, 0);
            ObservatoryUi.Fill(layer);
            layer.SetAsFirstSibling();
            for (int index = 0; index < battlefieldSquadBadges.Length; index++)
                battlefieldSquadBadges[index] = ui.SquadBadge(layer, index + 1, battlefieldNumberSize);
            RefreshBattlefieldBadgeStyle();
        }

        private void RefreshBattlefieldBadgeStyle()
        {
            for (int index = 0; index < battlefieldSquadBadges.Length; index++)
                if (battlefieldSquadBadges[index] != null)
                    ObservatoryUi.StyleSquadBadge(battlefieldSquadBadges[index], (selectedSquadMask & (1 << index)) != 0);
        }

        internal void RefreshBattlefieldSquadBadges()
        {
            if (battlefieldSquadBadges[0] == null || worldCamera == null) return;
            Vector2 size = hudRect.rect.size;
            var bounds = new Rect(-size * .5f, size);
            Span<Rect> occupied = stackalloc Rect[4];
            int visibleCount = 0;
            for (int index = 0; index < battlefieldSquadBadges.Length; index++)
            {
                LegionUiFrame badge = battlefieldSquadBadges[index];
                Rect position = default;
                bool visible = visuals.TryGetSquadBadgeAnchor(index, out Vector3 anchor) &&
                    TryPlaceBattlefieldBadge(anchor, bounds, badge.rectTransform.sizeDelta.x, occupied[..visibleCount], out position);
                if (badge.gameObject.activeSelf != visible) badge.gameObject.SetActive(visible);
                if (!visible) continue;
                occupied[visibleCount++] = position;
                if (badge.rectTransform.anchoredPosition != position.center)
                    badge.rectTransform.anchoredPosition = position.center;
            }
        }

        private bool TryPlaceBattlefieldBadge(Vector3 anchor, Rect bounds, float size, ReadOnlySpan<Rect> occupied, out Rect badge)
        {
            badge = default;
            Vector3 view = worldCamera.WorldToViewportPoint(anchor);
            if (view.z <= worldCamera.nearClipPlane || view.z >= worldCamera.farClipPlane ||
                view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1 || size > bounds.width || size > bounds.height) return false;
            Rect viewport = worldCamera.rect;
            Vector2 point = Rect.NormalizedToPoint(bounds, Rect.NormalizedToPoint(viewport, new Vector2(view.x, view.y)));
            float y = Mathf.Clamp(point.y, bounds.yMin, bounds.yMax - size);
            // 분대들이 가까우면 번호판을 좌우의 빈 자리로 옮긴다.
            for (int attempt = 0; attempt <= occupied.Length * 2; attempt++)
            {
                int shift = (attempt + 1) / 2 * (attempt % 2 == 0 ? -1 : 1);
                float x = point.x - size * .5f + shift * (size + 4);
                badge = new Rect(Mathf.Clamp(x, bounds.xMin, bounds.xMax - size), y, size, size);
                bool overlaps = false;
                foreach (Rect previous in occupied) overlaps |= badge.Overlaps(previous);
                if (!overlaps) return true;
            }
            return false;
        }

        private void BuildSquadControls(ObservatoryUi ui)
        {
            bool compact = useElementalHudFrame;
            float rowHeight = Mathf.Clamp(recallRowHeight, 34, 44);
            float statusTop = rowHeight + Mathf.Clamp(recallRowSpacing, 0, 8);
            const float statusHeight = 34;
            RectTransform panel = squadPanel = compact
                ? ObservatoryUi.Rect(hudFooter, "Squad commands", 0, 0, 526, tacticalFooterHeight)
                : BuildFlowingHudFrame("Squad commands", 526, statusTop + statusHeight + 3, .78f);
            if (compact)
            {
                BuildTacticalSquadRail(panel, "Squad rail top", 1, -8);
                BuildTacticalSquadRail(panel, "Squad rail bottom", 0, 2);
            }
            for (int index = 0; index < 5; index++)
            {
                byte mask = index == 4 ? (byte)7 : (byte)(1 << index);
                squadButtons[index] = ui.Button(panel, "", 8 + index * 68, 7, 64, rowHeight + 15,
                    () => SquadSelected?.Invoke(mask));
                squadLabels[index] = squadButtons[index].GetComponentInChildren<TMP_Text>();
                ObservatoryUi.Fill(squadLabels[index].rectTransform);
                squadLabels[index].enableAutoSizing = true;
                squadLabels[index].fontSizeMin = 9;
                squadLabels[index].fontSizeMax = compact ? 14 : 12;
                if (compact)
                {
                    ApplyTacticalButtonFrame(squadButtons[index], index == 4 ? TacticalFrameKind.AllSquads : TacticalFrameKind.SquadSlot);
                    RectTransform slot = (RectTransform)squadButtons[index].transform;
                    slot.anchorMin = new Vector2(index / 5f, 0);
                    slot.anchorMax = new Vector2((index + 1) / 5f, 1);
                    slot.offsetMin = new Vector2(index == 4 ? 4 : 0, 3);
                    slot.offsetMax = new Vector2(0, -8);
                    squadLabels[index].rectTransform.anchorMax = new Vector2(1, .45f);
                    squadLabels[index].rectTransform.offsetMin = new Vector2(3, 0);
                    squadLabels[index].rectTransform.offsetMax = new Vector2(-3, 0);
                    squadLabels[index].textWrappingMode = TextWrappingModes.NoWrap;

                    TMP_Text roman = tacticalRomanLabels[index] = ui.Label(slot, "Squad numeral", TacticalUiGlyph.Roman(index + 1),
                        20, 0, 0, 48, 24, TacticalHudFrame.Accent);
                    roman.alignment = TextAlignmentOptions.Center;
                    ObservatoryUi.Fill(roman.rectTransform);
                    roman.rectTransform.anchorMin = new Vector2(0, .42f);
                    TMP_Text key = tacticalSquadKeys[index] = ui.Label(slot, "Squad key", "", 10, 0, 0, 65, 14, TacticalHudFrame.Text);
                    key.alignment = TextAlignmentOptions.Center;
                    key.textWrappingMode = TextWrappingModes.NoWrap;
                    key.enableAutoSizing = true;
                    key.fontSizeMin = 7;
                    key.fontSizeMax = 10;
                    ObservatoryUi.Place(key.rectTransform, new Vector2(.5f, 1), new Vector2(0, 14), new Vector2(65, 14));
                    key.gameObject.SetActive(false);
                }
            }

            void RequestRecall()
            {
                if (TryGetRecall(out _)) RecallRequested?.Invoke();
            }
            if (compact)
            {
                recall = BuildTacticalMapShortcut(ui, "Recall", "Recall", recallKey, 47, RequestRecall, out recallLabel);
                recallStatus = ui.Label(mapPanel, "Recall status", "", Mathf.Max(11, recallFontSize), 0, 0, 230,
                    statusHeight, TacticalHudFrame.Text);
                ObservatoryUi.Place(recallStatus.rectTransform, Vector2.up, new Vector2(4, statusHeight + 5),
                    new Vector2(230, statusHeight));
            }
            else
            {
                recall = ui.Button(panel, "", 352, 7, 166, rowHeight - 7, RequestRecall);
                SetButtonAccent(recall, false, quiet: true);
                recallLabel = recall.GetComponentInChildren<TMP_Text>();
                recallLabel.fontSize = Mathf.Max(11, recallFontSize);
                recallLabel.enableAutoSizing = true;
                recallLabel.fontSizeMin = 9;
                recallLabel.fontSizeMax = recallLabel.fontSize;
                recallStatus = ui.Label(panel, "Recall status", "", Mathf.Max(11, recallFontSize), 352,
                    statusTop, 166, statusHeight, ObservatoryUi.Accent);
                recallStatus.alignment = TextAlignmentOptions.Center;
            }
            recallStatus.enableAutoSizing = true;
            recallStatus.fontSizeMin = 10;
            recallStatus.fontSizeMax = recallStatus.fontSize;
            RectTransform quick = ObservatoryUi.Panel(panel, "Quick transfer", 0, 0, 380, 32, ObservatoryUi.Surface);
            ObservatoryUi.Place(quick, new Vector2(.5f, 1), new Vector2(0, FlarePrefab != null ? 66 : 39), quick.sizeDelta);
            quickTransferFeedback = ui.Label(quick, "Quick transfer feedback", "", 14, 8, 0, 364, 32, ObservatoryUi.Accent);
            quickTransferFeedback.alignment = TextAlignmentOptions.Center;
            quick.gameObject.SetActive(false);
            quickTransferFlare = SolarFlareWindowEffect.Create(FlarePrefab, FlareLayer, ui.ReduceMotion);
            if (quickTransferFlare != null)
            {
                quickTransferFlare.name = "Squad Transfer Effect";
                RectTransform arrival = ObservatoryUi.Panel(panel, "Transfer Arrival", 0, 0, 64, rowHeight + 15,
                    new Color32(35, 120, 126, 95));
                quickTransferArrival = arrival.GetComponent<LegionUiFrame>();
                quickTransferArrival.Style(11f * PreviewToBattlefield, 2.5f * PreviewToBattlefield, new Color32(145, 255, 251, 245));
                arrival.gameObject.SetActive(false);
            }
            RefreshSquads();
            RefreshSquadButtonAccents();
        }

        private static void BuildTacticalSquadRail(RectTransform panel, string name, float anchorY, float offset)
        {
            RectTransform line = ObservatoryUi.Panel(panel, name, 0, 0, 1, 1, TacticalHudFrame.Divider);
            line.anchorMin = new Vector2(0, anchorY);
            line.anchorMax = new Vector2(.8f, anchorY);
            line.offsetMin = new Vector2(0, offset);
            line.offsetMax = new Vector2(0, offset + .9f);
        }

        /// <summary>서버가 유닛 전송을 확정한 두 분대 칸을 실제 화면 위치로 연결한다.</summary>
        internal void PlayQuickTransfer(byte from, byte to)
        {
            if (quickTransferFlare == null || from < 1 || from > 4 || to < 1 || to > 4 || from == to) return;
            ClearQuickTransferEffect();
            var source = (RectTransform)squadButtons[from - 1].transform;
            var destination = (RectTransform)squadButtons[to - 1].transform;
            quickTransferFlare.PlayTransfer(source, destination, () => ShowQuickTransferArrival(destination));
        }

        internal void ClearQuickTransferEffect()
        {
            quickTransferFlare?.Stop();
            if (quickTransferArrival != null) quickTransferArrival.gameObject.SetActive(false);
        }

        private void ShowQuickTransferArrival(RectTransform destination)
        {
            RectTransform rect = quickTransferArrival.rectTransform;
            rect.SetParent(destination, false);
            ObservatoryUi.Fill(rect);
            rect.SetAsFirstSibling();
            quickTransferArrivedAt = Time.unscaledTimeAsDouble;
            quickTransferArrival.gameObject.SetActive(true);
            quickTransferArrival.canvasRenderer.SetAlpha(1f);
        }

        private void TickQuickTransferArrival(double now)
        {
            if (quickTransferArrival == null || !quickTransferArrival.gameObject.activeSelf) return;
            float time = (float)((now - quickTransferArrivedAt) / Mathf.Max(.01f, transferArrivalSeconds));
            if (time >= 1f) quickTransferArrival.gameObject.SetActive(false);
            else quickTransferArrival.canvasRenderer.SetAlpha(skin.ReduceMotion ? 1f : 1f - time);
        }

        private void ApplySquadBindings(ControlBindings controls)
        {
            for (int index = 0; index < squadHotkeys.Length; index++)
            {
                int binding = ControlBindings.Squad1 + index;
                squadHotkeys[index] = controls.Label(binding);
                if (tacticalSquadKeys[index] == null) continue;
                tacticalSquadKeys[index].text = squadHotkeys[index];
                var defaultKey = (UnityEngine.InputSystem.Key)((int)UnityEngine.InputSystem.Key.Digit1 + index);
                tacticalSquadKeys[index].gameObject.SetActive(controls[binding] != defaultKey);
            }
            recallKey = controls.Label(ControlBindings.Recall);
            RefreshSquads();
        }

        /// <summary>입력은 선택한 야전 분대 하나만 허용하고 실제 판정은 서버에 맡긴다.</summary>
        internal bool TryGetRecall(out byte squad)
        {
            squad = selectedSquadMask == 1 ? (byte)1 : selectedSquadMask == 2 ? (byte)2 : selectedSquadMask == 4 ? (byte)3 : (byte)0;
            return squad != 0 && observation != null && observation.Tick >= 0 && observation.Squads.Length == 4 &&
                observation.Squads[squad - 1].JoinedCount > 0 && observation.RecallSquad == 0 && observation.RecallReadyTick <= observation.Tick &&
                observation.Evacuation.TargetSiteId == 0;
        }

        private void RefreshRecall()
        {
            if (recall == null) return;
            recallLabel.text = useElementalHudFrame ? recallKey : $"양자 이동 · 본진 귀환 [{recallKey}]";
            recall.interactable = TryGetRecall(out _);
            if (useElementalHudFrame) recallLabel.color = recall.interactable ? TacticalHudFrame.Text : ObservatoryUi.Muted;
            if (observation == null || observation.Tick < 0) recallStatus.text = "";
            else if (observation.Evacuation.TargetSiteId != 0) recallStatus.text = "원시핵 철수 시전 중";
            else if (observation.RecallSquad != 0)
                recallStatus.text = $"{observation.RecallSquad}번 귀환 시전 · {Math.Max(0, observation.RecallEndTick - observation.Tick) * rules.DeltaTime:0.0}초\n이동 입력·피격 시 취소";
            else if (observation.RecallReadyTick > observation.Tick)
                recallStatus.text = $"공유 대기 · {(observation.RecallReadyTick - observation.Tick) * rules.DeltaTime:0.0}초";
            else if (selectedSquadMask != 1 && selectedSquadMask != 2 && selectedSquadMask != 4)
                recallStatus.text = "귀환할 야전 분대 하나를 선택하세요.";
            else recallStatus.text = recall.interactable ? "선택 분대의 합류 원소가 본진으로 귀환" : "합류한 원소가 없습니다.";
            if (useElementalHudFrame)
            {
                bool running = observation != null && observation.Tick >= 0 && (observation.RecallSquad != 0 ||
                    observation.RecallReadyTick > observation.Tick || observation.Evacuation.TargetSiteId != 0);
                recallStatus.gameObject.SetActive(running);
            }
        }

        internal void RecallFailed(CommandFailure failure) => feedback.SetText(failure switch
        {
            CommandFailure.Busy => "양자 이동 시전 또는 공유 대기 중입니다.",
            CommandFailure.InvalidPlacement => "귀환 공간이 부족해 양자 이동을 취소했습니다.",
            _ => FailureMessage(failure)
        });

        internal void SelectSquad(byte mask)
        {
            bool changed = selectedSquadMask != mask;
            if (changed) squadPanel?.GetComponent<LegionUiFrame>()?.Pulse(skin.ReduceMotion);
            selectedSquadMask = mask;
            Map?.SetSelectedSquads(mask);
            RefreshBattlefieldBadgeStyle();
            RefreshSquads();
            RefreshSquadButtonAccents();
        }

        internal void ShowMoveDestination(byte mask, System.Numerics.Vector2 destination)
        {
            moveDestinationFeedback = mask == 7 ? $"야전 전체 이동 → {destination.X:0}, {destination.Y:0}" :
                $"선택 분대 이동 → {destination.X:0}, {destination.Y:0}";
            if (feedback.text == moveDestinationFeedback) return;
            feedback.SetText(moveDestinationFeedback);
            RefreshGuidance();
        }

        internal void HideMoveDestination()
        {
            if (moveDestinationFeedback == null) return;
            if (feedback.text == moveDestinationFeedback)
            {
                feedback.SetText(string.Empty);
                RefreshGuidance();
            }
            moveDestinationFeedback = null;
        }

        private void RefreshSquads()
        {
            RefreshRecall();
            if (squadButtons[0] == null) return;
            int total = 0;
            for (int index = 0; index < 4; index++)
            {
                SquadView squad = observation != null && observation.Squads.Length == 4 ? observation.Squads[index] : default;
                SetSquadCaption(index, squad.MemberCount);
                if (index < 3) total += squad.MemberCount;
            }
            SetSquadCaption(4, total);
        }

        private void SetSquadCaption(int index, int count)
        {
            if (useElementalHudFrame)
            {
                squadLabels[index].SetText("{0}기", count);
            }
            else
            {
                string title = index == 4 ? "전체" : index == 3 ? "수비" : (index + 1) + "번";
                squadLabels[index].text = $"[{squadHotkeys[index]}]\n{title} {count}기";
            }
        }

        private void RefreshSquadButtonAccents()
        {
            for (int index = 0; index < squadButtons.Length; index++)
            {
                if (squadButtons[index] == null) break;
                bool selected = index == 4 ? selectedSquadMask == 7 : selectedSquadMask == 1 << index;
                bool awaitingDestination = FlarePrefab == null && quickTransferSource == index + 1;
                Color transfer = useElementalHudFrame ? TacticalHudFrame.Accent : ObservatoryUi.Gold;
                SetButtonAccent(squadButtons[index], selected, awaitingDestination ? transfer : null, quiet: true);
                if (useElementalHudFrame)
                {
                    tacticalRomanLabels[index].color = selected || awaitingDestination ? TacticalHudFrame.Accent : TacticalHudFrame.Text;
                    squadLabels[index].color = tacticalRomanLabels[index].color;
                }
                else squadLabels[index].color = awaitingDestination ? transfer : selected && FlarePrefab != null
                    ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
            }
        }

    }
}
