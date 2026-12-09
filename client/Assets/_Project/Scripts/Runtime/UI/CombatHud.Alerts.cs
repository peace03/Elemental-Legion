using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        private const string InsufficientCoresMessage = "원소핵이 부족합니다.";
        private const string BaseLevelLockMessage = "원시핵을 업그레이드하세요.";
        private const string BaseUnderAttackMessage = "기지가 공격받고 있습니다.";
        private const string CombatStartedMessage = "전투가 발생했습니다.";

        [Header("전장 알림과 타이머")]
        [SerializeField, Min(.5f), Tooltip("짧은 명령 결과와 교전 시작 알림을 표시할 시간(초)입니다.")]
        private float battlefieldAlertSeconds = 3;
        [SerializeField, Range(.05f, .5f), Tooltip("전장 상단 문구가 나타나는 데 걸리는 시간(초)입니다.")]
        private float messageRevealSeconds = .18f;
        [SerializeField, Min(1), Tooltip("이 시간(초) 동안 새 공격이 없으면 같은 분대의 다음 공격을 새 교전으로 표시합니다.")]
        private float combatAlertQuietSeconds = 6;
        [SerializeField, Range(12, 28), Tooltip("전장 상단 알림의 글자 크기입니다.")]
        private float battlefieldAlertFontSize = 18;
        [SerializeField, Tooltip("전장 상단 알림 상자의 가로·세로 크기(Canvas 픽셀)입니다.")]
        private Vector2 battlefieldAlertSize = new Vector2(328, 38);
        [SerializeField, FormerlySerializedAs("guidanceTop"), Range(76, 300), Tooltip("화면 위쪽부터 경고까지의 최소 거리(Canvas 픽셀)입니다.")]
        private float battlefieldAlertTop = 76;
        [SerializeField, Range(1, 128), Tooltip("건물·후보에 동시에 표시할 세계 타이머 개수 상한입니다. 본인 후보를 우선합니다.")]
        private int maxWorldTimers = 32;
        [SerializeField, FormerlySerializedAs("guidanceWidth"), Range(300, 900), Tooltip("생략한 타이머 요약의 너비(Canvas 픽셀)입니다.")]
        private float timerSummaryWidth = 650;
        [SerializeField, FormerlySerializedAs("guidanceFontSize"), Range(12, 24), Tooltip("생략한 타이머 요약의 글자 크기입니다.")]
        private float timerSummaryFontSize = 14;
        [SerializeField, FormerlySerializedAs("guidanceHeight"), Range(36, 100), Tooltip("경고 줄과 타이머 요약 사이의 거리(Canvas 픽셀)입니다.")]
        private float timerSummaryOffset = 64;

        private readonly long[] squadCombatTicks = new long[4];
        private double commandAlertUntil, combatAlertUntil;
        private double battlefieldAlertShownAt, feedbackShownAt;
        private double feedbackUntil = double.PositiveInfinity;
        private string commandAlertMessage = string.Empty;
        private RectTransform battlefieldAlertPanel;
        private CanvasGroup battlefieldAlertOpacity, feedbackOpacity;
        private TMP_Text battlefieldAlert, worldTimerSummary;
        private int lastOmittedCandidates = -1;
        private string baseHealthText = "본진 HP 확인 중";

        private void ValidateMainWorldPresentation()
        {
            battlefieldAlertSeconds = Mathf.Max(.5f, battlefieldAlertSeconds);
            messageRevealSeconds = Mathf.Clamp(messageRevealSeconds, .05f, .5f);
            combatAlertQuietSeconds = Mathf.Max(1, combatAlertQuietSeconds);
            battlefieldAlertFontSize = Mathf.Clamp(battlefieldAlertFontSize, 12, 28);
            battlefieldAlertSize = new Vector2(Mathf.Clamp(battlefieldAlertSize.x, 240, 650),
                Mathf.Clamp(battlefieldAlertSize.y, battlefieldAlertFontSize + 10, 64));
            battlefieldAlertTop = Mathf.Clamp(battlefieldAlertTop, 76, 300);
            maxWorldTimers = Mathf.Clamp(maxWorldTimers, 1, 128);
            timerSummaryWidth = Mathf.Clamp(timerSummaryWidth, 300, 900);
            timerSummaryFontSize = Mathf.Clamp(timerSummaryFontSize, 12, 24);
            timerSummaryOffset = Mathf.Clamp(timerSummaryOffset, 36, 100);
        }

        private void BuildBattlefieldAlerts(ObservatoryUi ui)
        {
            ValidateMainWorldPresentation();
            var anchor = new Vector2(.5f, 1);
            battlefieldAlertPanel = ObservatoryUi.Panel(content.transform, "Battlefield alert", 0, 0,
                battlefieldAlertSize.x, battlefieldAlertSize.y, ObservatoryUi.Surface);
            battlefieldAlertOpacity = battlefieldAlertPanel.gameObject.AddComponent<CanvasGroup>();
            if (!feedback.TryGetComponent(out feedbackOpacity))
                feedbackOpacity = feedback.gameObject.AddComponent<CanvasGroup>();
            ObservatoryUi.Place(battlefieldAlertPanel, anchor, new Vector2(0, -battlefieldAlertTop), battlefieldAlertSize);
            battlefieldAlert = ui.Label(battlefieldAlertPanel, "Alert message", string.Empty, battlefieldAlertFontSize,
                0, 0, battlefieldAlertSize.x, battlefieldAlertSize.y, ObservatoryUi.Gold);
            battlefieldAlert.alignment = TextAlignmentOptions.Center;
            battlefieldAlertPanel.gameObject.SetActive(false);

            var summarySize = new Vector2(timerSummaryWidth, timerSummaryFontSize * 2);
            worldTimerSummary = ui.Label(content.transform, "World timer summary", string.Empty, timerSummaryFontSize,
                0, 0, summarySize.x, summarySize.y, ObservatoryUi.Gold);
            worldTimerSummary.alignment = TextAlignmentOptions.Center;
            ObservatoryUi.Place(worldTimerSummary.rectTransform, anchor,
                new Vector2(0, -battlefieldAlertTop - timerSummaryOffset), summarySize);
            worldTimerSummary.gameObject.SetActive(false);
        }

        internal void ShowInsufficientCores() => ShowInsufficientCores(Time.unscaledTimeAsDouble);

        internal void ShowInsufficientCores(double now) => ShowCommandAlert(InsufficientCoresMessage, now);

        private void ShowBaseLevelLock() => ShowCommandAlert(BaseLevelLockMessage, Time.unscaledTimeAsDouble);

        /// <summary>대장 사망·분열 해금 같은 규칙 알림을 전장 상단에 띄운다.</summary>
        internal void ShowRuleAlert(string message) => ShowCommandAlert(message, Time.unscaledTimeAsDouble);

        private void ShowCommandAlert(string message, double now)
        {
            commandAlertMessage = message;
            commandAlertUntil = now + battlefieldAlertSeconds;
            RefreshBattlefieldAlert(now, replay: now >= defenseAlertUntil);
        }

        private void ObserveBattlefieldCombat(GameplayFrame frame, double now)
        {
            bool started = false;
            double quietTicks = combatAlertQuietSeconds * rules.TickRate;
            double recentTicks = battlefieldAlertSeconds * rules.TickRate;
            for (int index = 0; index < frame.Squads.Length; index++)
            {
                long previous = squadCombatTicks[index];
                long latest = frame.Squads[index].LastCombatTick;
                if (latest <= previous) continue;
                squadCombatTicks[index] = latest;
                // 복귀한 플레이어에게 이미 지난 교전 알림이 다시 뜨지 않도록 현재 틱과 비교한다.
                if (frame.Tick - latest < recentTicks && (previous == 0 || latest - previous >= quietTicks))
                    started = true;
            }
            if (!started) return;
            combatAlertUntil = now + battlefieldAlertSeconds;
            RefreshBattlefieldAlert(now, replay: now >= defenseAlertUntil && now >= commandAlertUntil);
        }

        internal void RefreshBattlefieldAlert(double now, bool replay = false)
        {
            if (battlefieldAlertPanel == null) return;
            string message = now < defenseAlertUntil ? BaseUnderAttackMessage
                : now < commandAlertUntil ? commandAlertMessage
                : now < combatAlertUntil ? CombatStartedMessage : string.Empty;
            bool changed = battlefieldAlert.text != message;
            if (changed)
            {
                battlefieldAlert.text = message;
                battlefieldAlert.color = message == BaseUnderAttackMessage ? ObservatoryUi.Danger : ObservatoryUi.Gold;
            }

            bool visible = message.Length > 0;
            bool wasVisible = battlefieldAlertPanel.gameObject.activeSelf;
            if (visible != wasVisible)
                battlefieldAlertPanel.gameObject.SetActive(visible);
            if (visible)
            {
                if (replay || changed || !wasVisible) battlefieldAlertShownAt = now;
                battlefieldAlertOpacity.alpha = MessageOpacity(now, battlefieldAlertShownAt);
            }
            if (visible || worldTimerSummary.gameObject.activeSelf)
                LayoutBattlefieldAlerts();
        }

        private void ShowHudFeedback(string message, bool transient = true)
        {
            if (feedback == null) return;
            feedback.SetText(message);
            double now = Time.unscaledTimeAsDouble;
            feedbackShownAt = now;
            feedbackUntil = transient && !string.IsNullOrEmpty(message) ? now + battlefieldAlertSeconds : double.PositiveInfinity;
            TickHudFeedback(now);
        }

        internal void TickHudFeedback(double now)
        {
            if (feedback == null) return;
            if (now >= feedbackUntil)
            {
                feedback.SetText(string.Empty);
                feedbackUntil = double.PositiveInfinity;
            }
            if (feedbackOpacity != null)
                feedbackOpacity.alpha = string.IsNullOrEmpty(feedback.text) ? 1 : MessageOpacity(now, feedbackShownAt);
        }

        private float MessageOpacity(double now, double shownAt)
        {
            if (skin.ReduceMotion) return 1;
            float progress = Mathf.Clamp01((float)((now - shownAt) / messageRevealSeconds));
            return Mathf.SmoothStep(.25f, 1, progress);
        }

        private void LayoutBattlefieldAlerts()
        {
            float top = battlefieldAlertTop;
            if (useElementalHudFrame)
                top = Mathf.Max(top, tacticalMargin + tacticalEmblemSize.y + 8);
            if (!string.IsNullOrEmpty(feedback.text))
                top = Mathf.Max(top, -feedback.rectTransform.anchoredPosition.y + feedback.rectTransform.sizeDelta.y + 4);
            if (!useElementalHudFrame && defenseAlertPanel.gameObject.activeSelf)
                top = Mathf.Max(top, 150);
            var position = new Vector2(0, -top);
            if (battlefieldAlertPanel.anchoredPosition != position)
                battlefieldAlertPanel.anchoredPosition = position;
            var summaryPosition = new Vector2(0, -top - Mathf.Max(timerSummaryOffset, battlefieldAlertPanel.sizeDelta.y + 4));
            if (worldTimerSummary.rectTransform.anchoredPosition != summaryPosition)
                worldTimerSummary.rectTransform.anchoredPosition = summaryPosition;
        }

        private void ResetBattlefieldAlerts()
        {
            commandAlertUntil = 0;
            commandAlertMessage = string.Empty;
            ResetBattlefieldCombat(0);
        }

        internal void ResetBattlefieldCombat(double now)
        {
            combatAlertUntil = 0;
            Array.Clear(squadCombatTicks, 0, squadCombatTicks.Length);
            RefreshBattlefieldAlert(now);
        }

        private void RefreshBaseHealth()
        {
            baseHealthText = useElementalHudFrame ? "확인 중" : "본진 HP 확인 중";
            float healthRatio = 0;
            if (observation.SpatialReady)
                foreach (BuildingView building in observation.Buildings)
                    if (building.OwnerId == observation.PlayerId && building.Kind == BuildingKind.Base && building.MaxHealth > 0)
                    {
                        baseHealthText = useElementalHudFrame
                            ? $"{building.Health:N0} / {building.MaxHealth:N0}"
                            : $"본진 HP {building.Health:N0}/{building.MaxHealth:N0}";
                        healthRatio = Mathf.Clamp01(building.Health / building.MaxHealth);
                        break;
                    }
            RefreshMapStatus();
            if (tacticalBaseLevel != null)
                tacticalBaseLevel.text = observation.BaseLevel > 0 ? $"Lv. {observation.BaseLevel}" : string.Empty;
            if (baseHealthFill != null) baseHealthFill.anchorMax = new Vector2(healthRatio, 1);
        }

        private void RefreshMapStatus()
        {
            if (mapStatus != null) mapStatus.text = baseHealthText;
        }
    }
}
