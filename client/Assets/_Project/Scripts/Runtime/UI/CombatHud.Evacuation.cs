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
        private WorldMapLayout battlefieldLayout;
        private RectTransform evacuationPanel;
        private TMP_Text evacuationLabel, evacuationStatus;
        private Button evacuationStart;
        private bool evacuationUsed, evacuationObserved;
        private bool evacuationCancelPending, evacuationShowsCancel;
        private double evacuationNoticeUntil;
        private string evacuationNotice, evacuationPending;
        private string evacuationStartText = "양자 철수 [T]", evacuationCancelText = "철수 취소 [T]";
        internal event Action EvacuationRequested;

        private void BuildEvacuationControls(ObservatoryUi ui)
        {
            evacuationPanel = ObservatoryUi.Rect(hudHeader, "Evacuation", 0, 0, 326, 38);
            ObservatoryUi.Place(evacuationPanel, Vector2.up, new Vector2(0, -hudHeader.sizeDelta.y - 6), evacuationPanel.sizeDelta);
            evacuationStart = ui.Button(evacuationPanel, evacuationStartText, 0, 0, 132, 32, () =>
            {
                if (evacuationStart.IsInteractable()) EvacuationRequested?.Invoke();
            });
            evacuationLabel = evacuationStart.GetComponentInChildren<TMP_Text>();
            evacuationLabel.enableAutoSizing = true;
            evacuationLabel.fontSizeMin = 10;
            evacuationLabel.fontSizeMax = 15;
            evacuationLabel.textWrappingMode = TextWrappingModes.NoWrap;
            evacuationStatus = ui.Label(evacuationPanel, "Evacuation status", "", 14, 140, 0, 186, 34, ObservatoryUi.TextColor);
            evacuationStatus.enableAutoSizing = true;
            evacuationStatus.fontSizeMin = 11;
            evacuationStatus.fontSizeMax = 14;
            evacuationPanel.gameObject.SetActive(false);
        }

        private void ApplyEvacuationBinding(ControlBindings controls)
        {
            string key = controls.Label(ControlBindings.Evacuation);
            evacuationStartText = $"양자 철수 [{key}]";
            evacuationCancelText = $"철수 취소 [{key}]";
            if (evacuationLabel != null) evacuationLabel.text = evacuationShowsCancel ? evacuationCancelText : evacuationStartText;
        }

        internal bool CanRequestEvacuation(GameplayFrame frame) => rules.EvacuationMinimumDistance > 0 &&
            frame.SpatialReady && frame.BaseLevel > 0 && frame.RecallSquad == 0 &&
            !frame.Evacuation.IsCasting && !frame.Evacuation.Used;

        internal void SetBattlefieldLayout(WorldMapLayout layout)
        {
            if (battlefieldLayout != layout) ResetEvacuation();
            battlefieldLayout = layout;
            Map?.SetPublicLayout(layout);
        }

        internal void MarkEvacuationPending(string message, bool canceling = false)
        {
            evacuationPending = message;
            evacuationCancelPending = canceling;
            evacuationNoticeUntil = 0;
            ShowEvacuationAction(cancel: true, interactable: !canceling);
            if (evacuationStatus != null) evacuationStatus.text = message;
        }

        internal void ShowEvacuationResult(string message, GameplayFrame frame, bool waitingForCast = false)
        {
            evacuationPending = waitingForCast ? "철수 요청 확인 중…" : null;
            evacuationCancelPending = false;
            evacuationNotice = message;
            evacuationNoticeUntil = message == null ? 0 : Time.unscaledTimeAsDouble + defenseAlertSeconds;
            if (evacuationStatus != null) evacuationStatus.text = message ?? string.Empty;
            RefreshEvacuationAction(frame);
        }

        internal bool ObserveEvacuation(GameplayFrame frame)
        {
            EvacuationView state = frame.Evacuation;
            bool moved = evacuationObserved && state.Used && !evacuationUsed;
            evacuationObserved = true;
            evacuationUsed = state.Used;
            if (moved) ShowEvacuationResult("양자 철수 완료", frame);
            if (state.IsCasting && !evacuationCancelPending) evacuationPending = null;
            if (evacuationPanel == null) return moved;
            bool notice = Time.unscaledTimeAsDouble < evacuationNoticeUntil;
            evacuationPanel.gameObject.SetActive(rules.EvacuationMinimumDistance > 0 && frame.SpatialReady && frame.BaseLevel > 0);
            RefreshEvacuationAction(frame);
            string text = notice ? evacuationNotice : evacuationPending ??
                (state.IsCasting ? $"양자 철수 중 · {Math.Max(0, state.EndTick - frame.Tick) * rules.DeltaTime:0.0}초" :
                    state.Used ? "철수 사용 완료" : frame.RecallSquad != 0 ? "분대 귀환 시전 중" :
                    state.WarningEndTick > frame.Tick ? $"공성 예고 · {(state.WarningEndTick - frame.Tick) * rules.DeltaTime:0.0}초" :
                    state.SiegeEndTick > frame.Tick ? "원시핵 공성 중" : string.Empty);
            if (evacuationStatus.text != text) evacuationStatus.text = text;
            return moved;
        }

        private void RefreshEvacuationAction(GameplayFrame frame)
        {
            bool canCancel = !frame.Evacuation.Used && (frame.Evacuation.IsCasting || evacuationPending != null);
            ShowEvacuationAction(canCancel, !evacuationCancelPending && (canCancel || CanRequestEvacuation(frame)));
        }

        private void ShowEvacuationAction(bool cancel, bool interactable)
        {
            evacuationShowsCancel = cancel;
            if (evacuationStart == null) return;
            evacuationStart.interactable = interactable;
            string label = cancel ? evacuationCancelText : evacuationStartText;
            if (evacuationLabel.text != label) evacuationLabel.text = label;
        }

        internal void ResetEvacuation()
        {
            evacuationUsed = evacuationObserved = false;
            evacuationCancelPending = evacuationShowsCancel = false;
            evacuationNoticeUntil = 0;
            evacuationNotice = evacuationPending = null;
            if (evacuationPanel != null) evacuationPanel.gameObject.SetActive(false);
        }
    }
}
