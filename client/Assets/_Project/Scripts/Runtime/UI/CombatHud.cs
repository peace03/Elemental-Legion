using System;
using System.Collections.Generic;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using ElementalLegion.Client.Input;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>관측 상태를 표시하고 양성·집결·건설 의도를 전달하는 전장 HUD다.</summary>
    [DefaultExecutionOrder(20)]
    public sealed partial class CombatHud : MonoBehaviour
    {
        [SerializeField,Tooltip("접속 중에만 표시하는 전투 패널입니다.")] private GameObject content;
        [SerializeField,Tooltip("핵·현재/예약/최대 인구·수비대 표시입니다.")] private TMP_Text economy;
        [SerializeField,Tooltip("원소 구성과 양성 진행 표시입니다.")] private TMP_Text composition;
        [SerializeField,Tooltip("명령 처리 결과 표시입니다.")] private TMP_Text feedback;
        [SerializeField,Tooltip("14종 양성 버튼입니다. 공유 원소 순서를 따릅니다.")] private UnityEngine.UI.Button[] train;
        [SerializeField,Tooltip("이름·전투 역할·비용·시간·잠금 이유 표시입니다.")] private TMP_Text[] labels;
        [SerializeField, Min(1), Tooltip("본진 피격 경보를 화면에 유지할 시간(초)입니다.")] private float defenseAlertSeconds = 6;
        [SerializeField, Range(.2f, 5), Tooltip("전향 후보 안내를 지면 위에 배치할 높이(m)입니다.")] private float candidateLabelHeight = 1.6f;
        [SerializeField, Tooltip("전향 후보 안내의 가로·세로 크기(Canvas 픽셀)입니다.")] private Vector2 candidateLabelSize = new Vector2(280, 48);
        private TMP_Text defenseAlert;
        private double defenseAlertUntil;
        private string baseFocusKey = "B";
        private GameRules rules;
        private string[] names;
        private bool subscribed;
        /// <summary>도감·튜토리얼 시너지 패널이 읽는 현재 규칙과 원소 표시 이름이다.</summary>
        internal GameRules CodexRules => rules;
        internal string[] CodexNames => names;
        private TMP_Text mapStatus;
        private string lastRallyNotice;
        private TMP_Text trainingQueue;
        private UnityEngine.UI.ScrollRect trainingQueueScroll;
        private readonly Dictionary<ulong, (UnityEngine.UI.Button Button, TMP_Text Label)> trainingOrders = new();
        private readonly HashSet<ulong> visibleOrders = new();
        private readonly List<ulong> obsoleteOrders = new();
        private CanvasScaler scaler;
        private CanvasGroup interaction;
        private RectTransform trainingPanel;
        private ConstructionPanel construction;
        private ObservatoryUi skin;
        private ElementalVisuals visuals;
        private UnityEngine.Camera worldCamera;
        private RectTransform buildingTimerLayer;
        private GameplayFrame observation;
        private bool openingHidden;
        private readonly List<TMP_Text> buildingTimers = new List<TMP_Text>();
        internal Action<string> PlayUiCue { get; set; }
        internal ObservatoryMap Map { get; private set; }
        private void OnValidate()
        {
            candidateLabelHeight = Mathf.Clamp(candidateLabelHeight, .2f, 5);
            candidateLabelSize = CandidateLabelSize;
            ValidateMainWorldPresentation();
            layoutSize = default;
        }
        private Vector2 CandidateLabelSize => new Vector2(Mathf.Clamp(candidateLabelSize.x, 190, 600), Mathf.Clamp(candidateLabelSize.y, 48, 120));
        internal void ConfigureWorld(GameRules rules)
        {
            this.rules = rules;
            Map?.ConfigureWorld(rules);
            construction?.ConfigureWorld(rules);
        }
        /// <summary>원소, 수량, 목적 분대, 양성소 지정값(TrainingForgeChoice)이다.</summary>
        public event Action<int, int, byte, int> TrainRequested;
        internal event Action<ulong> TrainingCancelRequested;
        internal event Action<Vector2> DashboardRequested;
        internal event Action<BuildingKind, int, int, int> BuildRequested;
        internal event Action UpgradeRequested;
        internal event Action<int, FacilityUpgradeBranch, byte> FacilityUpgradeRequested;
        internal event Action<int> FacilityDemolishRequested;
        internal event Action<System.Numerics.Vector2> MapFocusRequested;
        internal event Action<System.Numerics.Vector2?, bool, bool> MapMovePointerChanged;
        internal event Action CameraCenterRequested;
        internal event Action BaseFocusRequested;


        internal void ApplyPreferences(ControlBindings controls, int percent)
        {
            if (scaler != null) ObservatoryUi.SetScale(scaler, percent);
            RefreshLayout();
            ApplySquadBindings(controls);
            ApplyEvacuationBinding(controls);
            ApplyManagementBindings(controls);
            baseFocusKey = controls.Label(ControlBindings.BaseFocus);
            RefreshDefenseAlertText();
            if (baseFocusLabel != null) baseFocusLabel.text = useElementalHudFrame ? baseFocusKey : $"[{baseFocusKey}]";
            LayoutTacticalMapKeys();
        }

        internal void BlockInput(bool blocked)
        {
            if (interaction != null && interaction.interactable == blocked) interaction.interactable = !blocked;
            Map?.SetPointerBlocked(blocked);
            if (!blocked) return;
            construction?.CancelPlacement();
            construction?.HideWorldInfo();
            if (CurrentPanel != HudPanelKind.None && CanShowWorldInfo(CurrentPanel)) SetPanel(HudPanelKind.None);
        }

        internal void SetOpeningHidden(bool hidden)
        {
            openingHidden = hidden;
            if (content != null) content.SetActive(!hidden && observation != null);
        }

        internal bool CancelConstruction() => construction?.CancelPlacement() == true;
        internal CombatCursorIcon TickBuildingPointer(bool inputAllowed, bool moving)
        {
            if (construction == null) return CombatCursorIcon.System;
            bool infoAllowed = CanShowWorldInfo(CurrentPanel);
            (CombatCursorIcon world, Transform uiTarget) = construction.TickPointer(visuals, inputAllowed, infoAllowed);
            // 양성 창이 열린 동안 맵에서 자기 양성소를 누르면 그 양성소를 고정하고, 다시 누르면 푼다.
            if (CurrentPanel == HudPanelKind.Training && construction.ClickedBuilding.Id != 0 &&
                construction.ClickedBuilding.OwnerId == observation?.PlayerId)
                TogglePinnedForge(construction.ClickedBuilding.Id);
            if ((infoAllowed || CurrentPanel == HudPanelKind.Construction && construction.WorldInfoKind == HudPanelKind.BuildingInfo) &&
                CurrentPanel != construction.WorldInfoKind) SetPanel(construction.WorldInfoKind);
            bool overMap = Map != null && uiTarget == Map.transform;
            return CombatCursorStyle.Select(world, uiTarget != null, overMap, moving && (!overMap || Map.RightHeld));
        }
        internal void ConstructionResult(string result, bool pending = false, bool announce = false)
        {
            construction?.SetResult(result, pending);
            if (announce) ShowHudFeedback(result);
        }

        internal void ShowMigrationNotice(bool visible, bool defeatedHost = false)
        {
            const string notice = "연결 복구 중…";
            const string defeatNotice = "본진 파괴 · 서버 인계 중…";
            if (visible)
            {
                string message = defeatedHost ? defeatNotice : notice;
                if (feedback.text != message) ShowHudFeedback(message, transient: false);
            }
            else if (feedback.text == notice || feedback.text == defeatNotice) ShowHudFeedback(string.Empty);
        }


        private void LateUpdate()
        {
            double now = Time.unscaledTimeAsDouble;
            TickDefenseAlert(now);
            TickHudFeedback(now);
            RefreshBattlefieldAlert(now);
            TickTacticalDefenseRow(now);
            TickQuickTransferFeedback(now);
            TickQuickTransferArrival(now);
            TickCorePickupFeedback(now);
            RefreshLayout();
            // HUD의 LateUpdate는 전장 카메라가 이번 프레임의 위치를 정한 뒤 실행된다.
            if (Map != null) Map.ObserveCamera(worldCamera);
            RefreshTacticalTransferCount();
            RefreshBattlefieldSquadBadges();
            TickForgeShift();
            if (buildingTimerLayer == null || worldCamera == null) return;
            RefreshForgeBadges();
            int limit = Mathf.Clamp(maxWorldTimers, 1, 128);
            while (buildingTimers.Count > limit)
            {
                TMP_Text removed = buildingTimers[buildingTimers.Count - 1];
                buildingTimers.RemoveAt(buildingTimers.Count - 1);
                removed.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(removed.gameObject); else DestroyImmediate(removed.gameObject);
            }
            int count = 0;
            int omitted = 0;
            RenderCandidateTimers(true, limit, ref count, ref omitted);
            if (observation != null && observation.SpatialReady)
                foreach (BuildingView building in observation.Buildings)
                {
                    if (count >= limit) break;
                    bool constructing = building.IsUnderConstruction;
                    bool ghost = building.Kind == BuildingKind.Base && building.GhostEndTick > observation.Tick;
                    if (!constructing && !ghost) continue;
                    Vector3 point = worldCamera.WorldToScreenPoint(visuals.VisualBuildingTop(building) + Vector3.up * 1.2f);
                    if (point.z <= 0 || !worldCamera.pixelRect.Contains(point)) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(buildingTimerLayer, point, null, out Vector2 local)) continue;
                    TMP_Text timer = TakeWorldTimer(count++, local, new Vector2(190, 26));
                    if (constructing)
                    {
                        timer.color = ObservatoryUi.Accent;
                        float seconds = (float)(Math.Max(0, building.ConstructionEndTick - observation.Tick) * rules.DeltaTime);
                        timer.SetText("건설 중   {0:1}초", seconds);
                    }
                    else
                    {
                        timer.color = ObservatoryUi.Gold;
                        int seconds = (int)Math.Ceiling((building.GhostEndTick - observation.Tick) * rules.DeltaTime);
                        timer.SetText("표류 행성   {0:00}:{1:00}", (float)(seconds / 60), seconds % 60);
                    }
                }
            RenderCandidateTimers(false, limit, ref count, ref omitted);
            if (worldTimerSummary != null)
            {
                worldTimerSummary.gameObject.SetActive(omitted > 0);
                if (omitted > 0 && omitted != lastOmittedCandidates)
                    worldTimerSummary.text = $"추가 후보 {omitted:N0}개 · 전장 표식으로 확인";
                lastOmittedCandidates = omitted;
            }
            for (int index = count; index < buildingTimers.Count; index++) buildingTimers[index].gameObject.SetActive(false);
        }

        private void RenderCandidateTimers(bool own, int limit, ref int count, ref int omitted)
        {
            if (observation == null || !observation.SpatialReady) return;
            foreach (ConversionCandidateView candidate in observation.Candidates)
            {
                if (candidate.EndTick <= observation.Tick || (candidate.Role != RecoveryRole.Observer) != own) continue;
                Vector3 point = worldCamera.WorldToScreenPoint(new Vector3(candidate.Position.X,
                    Mathf.Clamp(candidateLabelHeight, .2f, 5), candidate.Position.Y));
                if (point.z <= 0 || !worldCamera.pixelRect.Contains(point) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(buildingTimerLayer, point, null, out Vector2 local)) continue;
                if (count >= limit) { omitted++; continue; }
                TMP_Text timer = TakeWorldTimer(count++, local, CandidateLabelSize);
                timer.color = candidate.Role == RecoveryRole.Observer ? ObservatoryUi.Gold : ObservatoryUi.Accent;
                float remaining = (float)((candidate.EndTick - observation.Tick) * rules.DeltaTime);
                if (candidate.Role == RecoveryRole.Observer)
                    timer.SetText("전향 후보 · 만료 {0:1}초", remaining);
                else
                {
                    float progress = (float)(Math.Min(candidate.ProgressTicks, rules.PvpRecoverySecureTicks) * rules.DeltaTime);
                    float required = (float)(rules.PvpRecoverySecureTicks * rules.DeltaTime);
                    timer.SetText(candidate.Role == RecoveryRole.Secure ?
                        "확보 {0:1}/{1:1}초\n만료 {2:1}초" : "구출 {0:1}/{1:1}초\n만료 {2:1}초", progress, required, remaining);
                }
            }
        }

        private TMP_Text TakeWorldTimer(int index, Vector2 position, Vector2 size)
        {
            if (index == buildingTimers.Count)
            {
                TMP_Text label = skin.Label(buildingTimerLayer, "Observed timer", "", 16, 0, 0, size.x, size.y, ObservatoryUi.Gold);
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                ObservatoryUi.Place(label.rectTransform, buildingTimerLayer.pivot, Vector2.zero, size);
                label.rectTransform.pivot = new Vector2(.5f, .5f);
                buildingTimers.Add(label);
            }
            TMP_Text timer = buildingTimers[index];
            timer.gameObject.SetActive(true);
            timer.rectTransform.sizeDelta = size;
            timer.rectTransform.anchoredPosition = position;
            return timer;
        }

        internal void ShowRallyNotice(string notice, bool replay = false)
        {
            if (notice != null && (replay || notice != lastRallyNotice)) ShowHudFeedback(notice, transient: false);
            else if (notice == null && lastRallyNotice != null && feedback.text == lastRallyNotice) ShowHudFeedback(string.Empty);
            lastRallyNotice = notice;
        }

        internal void ShowBaseUnderAttack(double now)
        {
            if (defenseAlert == null) return;
            defenseAlertUntil = now + Mathf.Max(1, defenseAlertSeconds);
            RefreshDefenseAlertText();
            defenseAlert.transform.parent.gameObject.SetActive(true);
            if (defenseAccent != null)
            {
                if (Application.isPlaying) defenseAccent.PlayAccent(ScreenCenter(baseFocusLabel.rectTransform));
            }
            else basePanel?.GetComponent<LegionUiFrame>()?.Pulse(skin.ReduceMotion);
            if (baseHealthIndicator != null) baseHealthIndicator.color = ObservatoryUi.Danger;
            Map?.SetBaseAlert(true);
            RefreshBattlefieldAlert(now, replay: true);
        }

        private void RefreshDefenseAlertText()
        {
            if (defenseAlert != null) defenseAlert.text = $"본진 구역 피격 · [{baseFocusKey}] 본진 확인";
        }

        internal void TickDefenseAlert(double now)
        {
            if (defenseAlert != null && defenseAlert.transform.parent.gameObject.activeSelf && now >= defenseAlertUntil)
            {
                defenseAlert.transform.parent.gameObject.SetActive(false);
                if (baseHealthIndicator != null) baseHealthIndicator.color = useElementalHudFrame ? TacticalHudFrame.Accent : ObservatoryUi.Accent;
                Map?.SetBaseAlert(false);
            }
        }
        public void Configure(GameDataDocument document,GameRules gameRules)
        {
            if(content==null||economy==null||composition==null||feedback==null||train.Length!=gameRules.Elements.Count||labels.Length!=train.Length)
                throw new InvalidOperationException("CombatHud 필수 참조가 없습니다.");
            rules=gameRules;names=new string[train.Length];
            for(int index=0;index<train.Length;index++)
            {
                int element=index;names[index]=(string)document.Root["elements"][index]["displayName"];
                if (!subscribed) train[index].onClick.AddListener(() =>
                {
                    if (trainingPanel == null) RequestTraining(element);
                    else SelectTrainingElement(element);
                });
            }
            subscribed = true;
            ResetHud();
        }
        public void Apply(GameplayFrame frame) => Apply(frame, Time.unscaledTimeAsDouble);

        internal void Apply(GameplayFrame frame, double now)
        {
            content.SetActive(!openingHidden);
            observation = frame;
            ObserveBattlefieldCombat(frame, now);
            RefreshBaseHealth();
            RefreshTacticalDefenseRow(frame, now);
            RefreshSquads();
            construction?.Observe(frame);
            RefreshDisplayedEconomy(frame);
            ObserveCorePickups(frame, now);
            RefreshTraining();
        }

        private void RequestTraining(int element)
        {
            if (!TryGetTraining(element, out _, out _, out string reason)) return;
            if (reason != null)
            {
                if (reason == TrainingCoreShortage) ShowInsufficientCores();
                else if (useElementalHudFrame) ShowHudFeedback(reason);
                return;
            }
            OrderPrice(observation, element, out _, out int forge);
            TrainRequested?.Invoke(element, OrderQuantity, OrderDestination, forge);
        }

        private static string TrainingDestination(byte target) => target == 4 ? "4분대(본진)" : $"{target}분대";

        private void UpdateTrainingQueue(IReadOnlyList<TrainingOrderView> orders)
        {
            if (trainingQueue == null) return;
            const int rowHeight = 28, headerHeight = 20, rowWidth = 302;
            bool tactical = tacticalTrainingContent != null;
            if (!tactical) trainingQueue.text = orders.Count == 0 ? "양성 예약 없음" : $"양성 예약 {orders.Count}기";
            visibleOrders.Clear();
            for (int index = 0; index < orders.Count; index++)
            {
                TrainingOrderView order = orders[index];
                visibleOrders.Add(order.Id);
                if (!trainingOrders.TryGetValue(order.Id, out var row))
                {
                    ulong orderId = order.Id;
                    void Cancel() => TrainingCancelRequested?.Invoke(orderId);
                    UnityEngine.UI.Button button = tactical
                        ? skin.PointerButton(trainingQueueScroll.content, "", 0, 0, ForgeIconSize, ForgeIconSize, _ => Cancel())
                        : skin.Button(trainingQueueScroll.content, "", 0, 0, rowWidth, 25, Cancel);
                    var label = button.GetComponentInChildren<TMP_Text>();
                    label.fontSize = 12;
                    if (tactical)
                    {
                        button.name = $"Cancel training order {orderId}";
                        StyleTacticalTrainingButton(button, false);
                        var frame = (LegionUiFrame)button.targetGraphic;
                        // 40px 칸의 1px 테두리는 축소된 캔버스에서 위·아래 변이 사라져 잘려 보이므로 조금 두껍게 그린다.
                        frame.Style(7, 1.6f, TrainingBronze);
                        var queueButton = (SolarFlarePreviewButton)button;
                        queueButton.Hovered = hovering => { if (hovering) frame.Pulse(skin.ReduceMotion, TrainingGold); };
                        queueButton.Focused = () => frame.Pulse(skin.ReduceMotion, TrainingGold);
                        var icon = skin.Icon(button.transform, "Waiting element", TrainingEmblem(order.Element), 4, 4, 32, 32);
                        button.targetGraphic = icon;
                        var colors = button.colors;
                        colors.normalColor = new Color(.74f, .71f, .64f);
                        colors.highlightedColor = new Color(1f, .97f, .86f);
                        colors.selectedColor = colors.highlightedColor;
                        colors.pressedColor = new Color(.92f, .83f, .62f);
                        button.colors = colors;
                        label.enabled = false;
                    }
                    else skin.ButtonIcon(button, skin.Art.Element(rules.Elements[order.Element].Id), 21);
                    row = (button, label);
                    trainingOrders.Add(orderId, row);
                }
                if (!tactical)
                    ObservatoryUi.Place((RectTransform)row.Button.transform, Vector2.up,
                        new Vector2(6, -headerHeight - index * rowHeight), new Vector2(rowWidth, 25));
                row.Label.text = $"{index + 1}. {names[order.Element]} → {TrainingDestination(order.TargetSquad)} · 취소";
            }
            obsoleteOrders.Clear();
            foreach (var item in trainingOrders)
                if (!visibleOrders.Contains(item.Key)) obsoleteOrders.Add(item.Key);
            foreach (ulong id in obsoleteOrders)
            {
                GameObject button = trainingOrders[id].Button.gameObject;
                button.SetActive(false);
                if (Application.isPlaying) Destroy(button); else DestroyImmediate(button);
                trainingOrders.Remove(id);
            }
            // 전술 창은 대기 주문을 양성소 칸 아래에 나눠 놓는다.
            if (tactical) LayoutForgeQueues();
            else trainingQueueScroll.content.sizeDelta = new Vector2(0, headerHeight + orders.Count * rowHeight);
        }

        internal static string FailureMessage(CommandFailure failure) => failure switch
        {
            CommandFailure.InsufficientCores => InsufficientCoresMessage,
            CommandFailure.PopulationCap => "인구 상한에 도달했습니다.",
            CommandFailure.Busy => "이미 양성 중입니다.",
            CommandFailure.NotUnlocked => "원소 또는 시설이 해금되지 않았습니다.",
            CommandFailure.InvalidPlacement => "이 위치에는 건설할 수 없습니다.",
            CommandFailure.BuildingLimit => "시설 또는 타워 슬롯이 가득 찼습니다.",
            CommandFailure.MaxLevel => "최고 본진 레벨입니다.",
            CommandFailure.TrainingNotWaiting => "이미 양성이 시작됐거나 취소된 예약입니다.",
            CommandFailure.RecallInterrupted => "이동 명령, 피격 또는 본진 상태 변화로 양자 이동을 취소했습니다.",
            CommandFailure.WaypointLimit => $"경유점은 현재 목적지를 포함해 {SquadView.MaxRoutePoints}개까지 지정할 수 있습니다.",
            CommandFailure.NotInRoster => "아직 얻지 못한 원소입니다. 전향으로 얻으면 양성할 수 있습니다.",
            CommandFailure.SplitUnavailable => "분열을 쓸 수 없습니다(해금·무장·재사용 대기·대장 확인).",
            _ => "명령 실패"
        };
        public void CommandFailed(CommandFailure failure)
        {
            if (failure == CommandFailure.InsufficientCores) ShowInsufficientCores();
            else ShowHudFeedback(FailureMessage(failure));
        }
        internal void TrainingCanceled() => ShowHudFeedback("양성 예약 취소 · 핵 반환");
        public void Admission(CommandAdmission admission) =>
            ShowHudFeedback(admission == CommandAdmission.Accepted ? string.Empty : $"명령 접수 실패: {admission}");
        public void ResetHud()
        {
            ClearQuickTransferEffect();
            defenseAccent?.Stop();
            if(content!=null)content.SetActive(false);
            ResetCorePickupFeedback();
            ShowHudFeedback(string.Empty);
            defenseAlertUntil = 0;
            if (defenseAlert != null) defenseAlert.transform.parent.gameObject.SetActive(false);
            lastRallyNotice = null;
            SetPanel(HudPanelKind.None);
            UpdateTrainingQueue(Array.Empty<TrainingOrderView>());
            if (Map != null) Map.ResetMap();
            observation = null;
            RefreshTacticalEmblem(-1);
            RefreshTacticalTransferCount();
            ResetTacticalDefenseRow();
            if (tacticalBaseLevel != null) tacticalBaseLevel.text = string.Empty;
            baseHealthText = useElementalHudFrame ? "확인 중" : "본진 HP 확인 중";
            RefreshMapStatus();
            if (baseHealthFill != null) baseHealthFill.anchorMax = Vector2.up;
            if (baseHealthIndicator != null) baseHealthIndicator.color = useElementalHudFrame ? TacticalHudFrame.Accent : ObservatoryUi.Accent;
            ResetBattlefieldAlerts();
            if (worldTimerSummary != null) worldTimerSummary.gameObject.SetActive(false);
            foreach (TMP_Text timer in buildingTimers) timer.gameObject.SetActive(false);
            ResetTrainingSelection();
            SetQuickTransferSource(0);
            SetQuickTransferFeedback(0, 0, string.Empty);
            RefreshRecall();
            construction?.Clear();
        }
        private void OnDestroy()
        {
            if (train != null) foreach (var button in train) if (button != null) button.onClick.RemoveAllListeners();
            if (battlefieldFontAsset != null)
            {
                foreach (var atlas in battlefieldFontAsset.atlasTextures) Destroy(atlas);
                Destroy(battlefieldFontAsset.material);
                Destroy(battlefieldFontAsset);
            }
        }
    }
}
