using System;
using System.Collections.Generic;
using ElementalLegion.Client.Input;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>연결 없이 고정 예시 데이터로 태양 플레어 UI와 입력을 확인하는 씬이다.</summary>
    public sealed class SolarFlareUiPreview : MonoBehaviour
    {
        private const int TransferLimit = 3;
        private enum Panel { None, Training, Construction, Dashboard, Collector }

        private sealed class PreviewWindow
        {
            internal RectTransform Rect;
            internal CanvasGroup Content;
            internal SolarFlarePreviewButton Close;
        }

        private static readonly Color Ink = new Color32(5, 19, 24, 248);
        private static readonly Color Raised = new Color32(9, 29, 34, 255);
        private static readonly Color Focus = new Color32(12, 66, 70, 255);
        private static readonly Color Line = new Color32(31, 103, 112, 255);
        private static readonly Color SoftLine = new Color32(20, 69, 76, 255);
        private static readonly Color White = new Color32(220, 247, 244, 255);
        private static readonly Color Muted = new Color32(161, 200, 199, 255);
        private static readonly Color Accent = new Color32(107, 248, 243, 255);
        private static readonly Color Danger = new Color32(255, 154, 125, 255);
        private static readonly string[] ElementNames =
        {
            "흙", "얼음", "불", "연기", "물", "바람", "번개",
            "암흑 물질", "자기장", "결정", "중력", "빛", "붕괴", "생명"
        };

        [Header("미리보기 씬")]
        [SerializeField] private Canvas previewCanvas;
        [SerializeField] private UnityEngine.Camera battlefieldCamera;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private SolarFlareWindowEffect windowEffectPrefab;
        [SerializeField, Tooltip("화면 클릭 위치를 확인할 포집기 중심점입니다.")]
        private Transform[] collectors;
        [SerializeField, Min(1), Tooltip("포집기 중심에서 클릭을 받는 반경(UI 기준 픽셀)입니다.")]
        private float collectorPickRadius = 58f;
        [SerializeField, Min(0), Tooltip("현황 레이아웃이 준비될 때까지 기다리는 모의 지연(초)입니다.")]
        private float dashboardLoadDelay = .23f;

        [Header("HUD 플레어")]
        [SerializeField, Range(0, 1), Tooltip("HUD 묶음의 움직이는 테두리 밝기입니다.")]
        private float hudFlowBrightness = .44f;
        [SerializeField, Min(1), Tooltip("HUD 묶음의 움직이는 테두리 폭(UI 기준 단위)입니다.")]
        private float hudFlowWidth = 42f;
        [SerializeField, Range(0, 1), Tooltip("HUD 테두리에서 가는 빛줄기 주변의 번짐을 조정합니다.")]
        private float hudFlowHaloStrength = .2f;
        [SerializeField, Min(0), Tooltip("HUD 테두리의 이동 속도(UI 기준 단위/초)입니다.")]
        private float hudFlowSpeed = 110f;
        [SerializeField, Min(.01f), Tooltip("전송 도착 뒤 대상 분대 칸을 밝히는 시간(초)입니다.")]
        private float transferArrivalSeconds = .42f;

        private readonly List<RaycastResult> pointerHits = new();
        private readonly List<SolarFlareHudFrame> flowingHud = new(5);
        private readonly SolarFlarePreviewButton[] squadButtons = new SolarFlarePreviewButton[5];
        private readonly LegionUiFrame[] squadMarkers = new LegionUiFrame[4];
        private readonly TMP_Text[] dashboardSquadLabels = new TMP_Text[4];
        private readonly int[] squadCounts = { 22, 0, 0, 6 };
        private ObservatoryUi ui;
        private RectTransform canvasRect, hud, windows, foregroundHud, placement, dashboardOverview, dashboardJourney, dashboardMatchups;
        private PreviewWindow training, construction, dashboard, collectorCard, elementCard;
        private SolarFlareWindowEffect windowEffect, hoverEffect, accentEffect, transferEffect;
        private LegionInput squadInput;
        private LegionUiFrame transferArrival;
        private SolarFlarePreviewButton dashboardButton, motionButton, alertButton, latencyButton;
        private SolarFlarePreviewButton upgradeButton, overviewButton, journeyButton, elementsButton;
        private Material emphasisMaterial;
        private TMP_Text status, baseHealth, trainingQuantity, trainingCost, collectorName, collectorState, collectorOutput,
            collectorHealth, elementName, elementDetail, dashboardHint;
        private Image healthFill, elementIcon;
        private GraphicRaycaster raycaster;
        private PointerEventData worldPointer;
        private Panel activePanel;
        private int selectedSquad, hoveredCollector = -1, pinnedCollector = -1, pressedCollector = -1, displayedElement = -1;
        private int dismissedCollector = -1;
        private int upgradedCollectorMask;
        private float dashboardReadyAt = -1;
        private float transferArrivalAt;
        private Vector2 dashboardCanvasSize;
        private bool dashboardHeld, simulateLatency, placing, alert, reducedMotion;

        private void Start()
        {
            if (!previewCanvas || !battlefieldCamera || !font || !windowEffectPrefab || collectors == null
                || collectors.Length < 2 || !collectors[0] || !collectors[1]
                || !previewCanvas.TryGetComponent(out raycaster) || !EventSystem.current)
            {
                Debug.LogError("태양 플레어 미리보기에 Canvas, 카메라, 글꼴, 효과 프리팹, 포집기 두 개, UI 입력을 연결하세요.", this);
                enabled = false;
                return;
            }

            canvasRect = (RectTransform)previewCanvas.transform;
            worldPointer = new PointerEventData(EventSystem.current);
            ui = new ObservatoryUi(font);
            emphasisMaterial = SolarFlareWindowEffect.CreateTitleEmphasis(font.material);
            hud = Layer("HUD");
            windows = Layer("Windows");
            foregroundHud = Layer("HUD Foreground");
            windowEffect = CreateEffect("Window Effect");
            hoverEffect = CreateEffect("Element Hover Effect");
            accentEffect = CreateEffect("HUD Accent Effect");
            transferEffect = CreateEffect("Squad Transfer Effect");
            squadInput = gameObject.AddComponent<LegionInput>();
            squadInput.Apply(new ControlBindings());
            BuildHud();
            BuildTraining();
            BuildConstruction();
            BuildDashboard();
            BuildCards();
            SetSquad(0, false);
        }

        private void Update()
        {
            bool focused = Application.isFocused;
            bool allowSquads = focused && ReadKeys() && activePanel != Panel.Dashboard;
            ReadSquadShortcuts(allowSquads);
            UpdateTransferArrival();
            if (activePanel == Panel.Dashboard && dashboardCanvasSize != canvasRect.rect.size)
                PositionDashboard();
            if (dashboardReadyAt >= 0 && Time.unscaledTime >= dashboardReadyAt)
                RevealDashboard();
            if (focused && Mouse.current != null) ReadWorldPointer(Mouse.current);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || ui == null) return;
            Close();
            accentEffect.Stop();
            squadInput.ResetSquadShortcut();
            StopTransfer();
        }

        private void OnDisable()
        {
            if (hud == null) return;
            Close();
            accentEffect.Stop();
            squadInput.Release();
            StopTransfer();
            hud.gameObject.SetActive(false);
            windows.gameObject.SetActive(false);
            if (foregroundHud != null) foregroundHud.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (hud == null) return;
            hud.gameObject.SetActive(true);
            windows.gameObject.SetActive(true);
            if (foregroundHud != null) foregroundHud.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            if (hud != null) Destroy(hud.gameObject);
            if (windows != null) Destroy(windows.gameObject);
            if (foregroundHud != null) Destroy(foregroundHud.gameObject);
            if (windowEffect != null) Destroy(windowEffect.gameObject);
            if (hoverEffect != null) Destroy(hoverEffect.gameObject);
            if (accentEffect != null) Destroy(accentEffect.gameObject);
            if (transferEffect != null) Destroy(transferEffect.gameObject);
            if (squadInput != null) Destroy(squadInput);
            if (emphasisMaterial != null) Destroy(emphasisMaterial);
        }

        private bool ReadKeys()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null)
            {
                if (dashboardHeld) Close();
                return false;
            }
            if (keys.escapeKey.wasPressedThisFrame)
            {
                Dismiss();
                StopTransfer();
                return false;
            }
            if (keys.tabKey.wasPressedThisFrame && keys.tabKey.isPressed) RequestDashboard(dashboardButton.ScreenCenter, held: true);
            else if (dashboardHeld && !keys.tabKey.isPressed) Close();

            if (keys.bKey.wasPressedThisFrame) ToggleAlert();
            return true;
        }

        private void ReadSquadShortcuts(bool allowed)
        {
            SquadShortcutResult shortcut = squadInput.ReadSquadShortcut(allowed);
            while (shortcut.SelectionMask != 0 || shortcut.TargetSquad != 0)
            {
                int selection = shortcut.SelectionMask switch { 1 => 0, 2 => 1, 4 => 2, 8 => 3, 7 => 4, _ => -1 };
                if (selection >= 0) SetSquad(selection);
                else if (shortcut.TargetSquad != 0) TransferSquad(shortcut.FromSquad, shortcut.TargetSquad);
                shortcut = squadInput.ReadSquadShortcut(allowed);
            }
        }

        private void ReadWorldPointer(Mouse mouse)
        {
            Vector2 pointer = mouse.position.ReadValue();
            if (placing)
            {
                PositionAt(placement, pointer + new Vector2(22, 22) * previewCanvas.scaleFactor);
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    EndPlacement("배치가 취소되었습니다.");
                    return;
                }
            }

            worldPointer.position = pointer;
            pointerHits.Clear();
            raycaster.Raycast(worldPointer, pointerHits);
            bool blocked = pointerHits.Count > 0;
            int target = blocked || placing || activePanel == Panel.Dashboard ? -1 : PickCollector(pointer);
            if (mouse.leftButton.wasPressedThisFrame) pressedCollector = target;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                int pressed = pressedCollector;
                pressedCollector = -1;
                if (target >= 0 && target == pressed)
                {
                    PinCollector(target, pointer);
                    return;
                }
            }
            if (target != dismissedCollector) dismissedCollector = -1;

            if (pinnedCollector >= 0)
            {
                if (TryCollectorPosition(pinnedCollector, out Vector2 position)) PositionCollector(position);
                else Close();
                return;
            }
            if (activePanel != Panel.None) return;
            bool overCard = blocked && collectorCard.Rect.gameObject.activeSelf
                && pointerHits[0].gameObject.transform.IsChildOf(collectorCard.Rect);
            if (target < 0 && overCard) return;
            HoverCollector(target == dismissedCollector ? -1 : target);
        }

        private int PickCollector(Vector2 pointer)
        {
            int nearest = -1;
            float radius = collectorPickRadius * previewCanvas.scaleFactor;
            float bestDistance = radius * radius;
            for (int index = 0; index < collectors.Length; index++)
            {
                if (!TryCollectorPosition(index, out Vector2 center)) continue;
                float distance = (center - pointer).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                nearest = index;
            }
            return nearest;
        }

        private bool TryCollectorPosition(int index, out Vector2 point)
        {
            point = default;
            Transform target = collectors[index];
            if (!target || !target.gameObject.activeInHierarchy) return false;
            Vector3 projected = battlefieldCamera.WorldToScreenPoint(target.position);
            point = projected;
            return projected.z > 0 && previewCanvas.pixelRect.Contains(point);
        }

        private void HoverCollector(int target)
        {
            if (target == hoveredCollector) return;
            hoveredCollector = target;
            if (target < 0)
            {
                windowEffect.Stop();
                collectorCard.Rect.gameObject.SetActive(false);
                return;
            }
            UpdateCollector(target, fixedCard: false);
            collectorCard.Rect.gameObject.SetActive(true);
            windowEffect.ShowStatic(collectorCard.Rect, collectorCard.Content, compact: true);
        }

        private void PinCollector(int target, Vector2 pointer)
        {
            if (target == pinnedCollector) return;
            Close();
            activePanel = Panel.Collector;
            pinnedCollector = target;
            UpdateCollector(target, fixedCard: true);
            OpenWindow(collectorCard, pointer, compact: true);
        }

        private void UpdateCollector(int target, bool fixedCard)
        {
            bool upgraded = (upgradedCollectorMask & (1 << target)) != 0;
            collectorName.text = $"포집기 {target + 1}";
            collectorState.text = upgraded ? "강화 완료" : target == 0 ? "가동 중" : "마지막 관측";
            collectorState.color = target == 0 || upgraded ? Accent : Muted;
            collectorOutput.text = upgraded ? "6초마다 핵 2개" : "6초마다 핵 1개";
            collectorHealth.text = $"체력 {(target == 0 ? 400 : 320)}/400";
            upgradeButton.gameObject.SetActive(fixedCard && !upgraded && target == 0);
            collectorCard.Close.gameObject.SetActive(fixedCard);
            if (TryCollectorPosition(target, out Vector2 position)) PositionCollector(position);
        }

        private void PositionCollector(Vector2 position)
        {
            Vector2 center = ToCanvas(position);
            Vector2 size = collectorCard.Rect.sizeDelta;
            float gap = collectorPickRadius + 18;
            float left = center.x + gap;
            if (left + size.x > canvasRect.rect.xMax - 24) left = center.x - gap - size.x;
            PlaceWithinCanvas(collectorCard.Rect, new Vector2(left, center.y + size.y * .45f));
        }

        private void RequestPanel(Panel kind, PreviewWindow window, Vector2 pointer)
        {
            bool toggleOff = activePanel == kind;
            Close();
            if (toggleOff) return;
            activePanel = kind;
            OpenWindow(window, pointer);
        }

        private void RequestDashboard(Vector2 pointer, bool held)
        {
            bool toggleOff = activePanel == Panel.Dashboard && !held;
            Close();
            if (toggleOff) return;
            activePanel = Panel.Dashboard;
            dashboardHeld = held;
            PositionDashboard();
            dashboardHint.text = held ? "Tab 키를 떼면 닫힙니다." : "Esc 키로 닫을 수 있습니다.";
            SetDashboardPage(dashboardOverview);
            Stage(dashboard);
            windowEffect.BeginOpen(pointer);
            if (!simulateLatency || reducedMotion || dashboardLoadDelay <= 0)
            {
                RevealDashboard();
                return;
            }
            SetButtonText(dashboardButton, "현황 읽는 중");
            dashboardReadyAt = Time.unscaledTime + dashboardLoadDelay;
        }

        private void RevealDashboard()
        {
            dashboardReadyAt = -1;
            SetButtonText(dashboardButton, "현황 [Tab]");
            windowEffect.RevealWindow(dashboard.Rect, dashboard.Content);
        }

        private void OpenWindow(PreviewWindow window, Vector2 pointer, bool compact = false)
        {
            Stage(window);
            windowEffect.BeginOpen(pointer, compact);
            windowEffect.RevealWindow(window.Rect, window.Content, compact: compact);
        }

        private static void Stage(PreviewWindow window)
        {
            window.Content.alpha = 0;
            window.Content.interactable = false;
            window.Content.blocksRaycasts = false;
            window.Rect.gameObject.SetActive(true);
        }

        private void Close()
        {
            activePanel = Panel.None;
            hoveredCollector = pinnedCollector = pressedCollector = -1;
            dashboardReadyAt = -1;
            dashboardHeld = false;
            windowEffect.Stop();
            SetButtonText(dashboardButton, "현황 [Tab]");
            training.Rect.gameObject.SetActive(false);
            construction.Rect.gameObject.SetActive(false);
            dashboard.Rect.gameObject.SetActive(false);
            collectorCard.Rect.gameObject.SetActive(false);
            HideElement();
            if (placing) EndPlacement("배치가 취소되었습니다.");
        }

        private void Dismiss()
        {
            // 포집기에서 포인터를 떼기 전까지 방금 닫은 안내가 다시 열리지 않게 한다.
            if (Mouse.current != null && (pinnedCollector >= 0 || hoveredCollector >= 0))
                dismissedCollector = PickCollector(Mouse.current.position.ReadValue());
            Close();
        }

        private void ToggleMotion()
        {
            reducedMotion = !reducedMotion;
            ui.ReduceMotion = reducedMotion;
            ui.ApplyMotion(canvasRect);
            windowEffect.SetReducedMotion(reducedMotion);
            hoverEffect.SetReducedMotion(reducedMotion);
            accentEffect.SetReducedMotion(reducedMotion);
            transferEffect.SetReducedMotion(reducedMotion);
            foreach (SolarFlareHudFrame frame in flowingHud)
                frame.SetReducedMotion(reducedMotion);
            if (reducedMotion && transferArrival.gameObject.activeSelf)
                transferArrival.canvasRenderer.SetAlpha(1);
            SetButtonText(motionButton, reducedMotion ? "UI 동작 줄이기 켜짐" : "UI 동작 줄이기 꺼짐");
            StyleButton(motionButton, reducedMotion, quiet: true);
            if (reducedMotion && dashboardReadyAt >= 0) RevealDashboard();
        }

        private void ToggleLatency()
        {
            simulateLatency = !simulateLatency;
            SetButtonText(latencyButton, simulateLatency ? "지연 시험 켜짐" : "지연 시험 꺼짐");
            StyleButton(latencyButton, simulateLatency, quiet: true);
            if (!simulateLatency && dashboardReadyAt >= 0) RevealDashboard();
        }

        private void SetSquad(int index, bool showStatus = true)
        {
            selectedSquad = index;
            for (int i = 0; i < squadButtons.Length; i++)
                StyleButton(squadButtons[i], i == index, quiet: true);
            for (int i = 0; i < squadMarkers.Length; i++)
                ObservatoryUi.StyleSquadBadge(squadMarkers[i], index == i || (index == 4 && i < 3));
            if (showStatus) status.text = index == 4 ? "전장 분대 전체 선택" : $"분대 {index + 1} 선택";
        }

        private void TransferSquad(int from, int to)
        {
            if (from < 1 || from > squadCounts.Length || to < 1 || to > squadCounts.Length || from == to) return;
            int sourceIndex = from - 1;
            int destinationIndex = to - 1;
            int count = Mathf.Min(TransferLimit, squadCounts[sourceIndex]);
            if (count == 0)
            {
                status.text = $"{from}번 분대에 보낼 병력이 없습니다.";
                return;
            }

            StopTransfer();
            squadCounts[sourceIndex] -= count;
            squadCounts[destinationIndex] += count;
            RefreshSquadCount(sourceIndex);
            RefreshSquadCount(destinationIndex);
            status.text = $"{from}번 → {to}번  ·  {count}기 전송";
            var source = (RectTransform)squadButtons[sourceIndex].transform;
            var destination = (RectTransform)squadButtons[destinationIndex].transform;
            transferEffect.PlayTransfer(source, destination, () => ShowTransferArrival(destination));
        }

        private void RefreshSquadCount(int index)
        {
            int count = squadCounts[index];
            string hudCount = index == 3 ? $"{index + 1} 수비 {count}기" : $"{index + 1}  {count}기";
            string dashboardCount = index == 3 ? $"{index + 1}번    수비대 {count}기" : $"{index + 1}번    {count}기";
            SetButtonText(squadButtons[index], hudCount);
            dashboardSquadLabels[index].text = dashboardCount;
        }

        private void ShowTransferArrival(RectTransform destination)
        {
            RectTransform rect = transferArrival.rectTransform;
            rect.SetParent(destination, false);
            ObservatoryUi.Fill(rect);
            rect.SetAsFirstSibling();
            transferArrivalAt = Time.unscaledTime;
            transferArrival.gameObject.SetActive(true);
            transferArrival.canvasRenderer.SetAlpha(1);
        }

        private void UpdateTransferArrival()
        {
            if (!transferArrival.gameObject.activeSelf) return;
            float elapsed = Time.unscaledTime - transferArrivalAt;
            float duration = Mathf.Max(.01f, transferArrivalSeconds);
            if (elapsed >= duration) transferArrival.gameObject.SetActive(false);
            else if (!reducedMotion) transferArrival.canvasRenderer.SetAlpha(1f - elapsed / duration);
        }

        private void StopTransfer()
        {
            transferEffect.Stop();
            if (transferArrival != null) transferArrival.gameObject.SetActive(false);
        }

        private void ToggleAlert()
        {
            alert = !alert;
            baseHealth.text = alert ? "!  본진 피격  1,420/2,000" : "본진  2,000/2,000";
            baseHealth.color = alert ? Danger : White;
            healthFill.color = alert ? Danger : Accent;
            healthFill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, alert ? 175 : 246);
            if (alert) accentEffect.PlayAccent(alertButton.ScreenCenter);
        }

        private void BeginPlacement(string name)
        {
            placing = true;
            placement.gameObject.SetActive(true);
            status.text = $"{name} 배치 미리보기   ·   우클릭 또는 Esc로 취소";
        }

        private void EndPlacement(string feedback)
        {
            placing = false;
            placement.gameObject.SetActive(false);
            status.text = feedback;
        }

        private void BuildHud()
        {
            RectTransform resources = HudFrame("Resources", 530, 68);
            ObservatoryUi.Place(resources, Vector2.up, new Vector2(24, -24), resources.sizeDelta);
            ui.Icon(resources, "Core icon", ui.Art.Building(BuildingKind.Base), 13, 12, 44, 44);
            Emphasize(Text(resources, "핵 128 · 인구 28/100", 24, 64, 12, 306, 44, Accent, strong: true));
            dashboardButton = Button(resources, "현황 [Tab]", 370, 10, 148, 48, p => RequestDashboard(p, held: false), quiet: true);

            RectTransform core = HudFrame("Base status", 405, 68);
            ObservatoryUi.Place(core, Vector2.one, new Vector2(-24, -24), core.sizeDelta);
            baseHealth = Text(core, "본진  2,000/2,000", 23, 17, 5, 264, 39, White, strong: true);
            Emphasize(baseHealth);
            Bar(core, "Health track", 17, 49, 246, 5, SoftLine);
            healthFill = Bar(core, "Health", 17, 49, 246, 5, Accent);
            alertButton = Button(core, "본진 [B]", 293, 10, 102, 48, _ => ToggleAlert(), quiet: true);

            // 좁은 화면에서도 모서리의 빛이 조작 설정 글자 위를 지나지 않게 한다.
            RectTransform tools = HudFrame("Preview controls", 405, 44, layer: foregroundHud, flow: false);
            ObservatoryUi.Place(tools, Vector2.one, new Vector2(-24, -101), tools.sizeDelta);
            latencyButton = Button(tools, "지연 시험", 2, 0, 162, 44, _ => ToggleLatency(), quiet: true);
            motionButton = Button(tools, "UI 동작 줄이기", 172, 0, 233, 44, _ => ToggleMotion(), quiet: true);
            SetButtonText(latencyButton, "지연 시험 꺼짐");
            SetButtonText(motionButton, "UI 동작 줄이기 꺼짐");

            status = Text(hud, "포집기를 가리켜 정보를 보고, 클릭해 카드를 고정하세요.", 18, 0, 0, 780, 42, White);
            status.alignment = TextAlignmentOptions.Center;
            ObservatoryUi.Place(status.rectTransform, new Vector2(.5f, 1), new Vector2(0, -92), status.rectTransform.sizeDelta);

            BuildMinimap();
            RectTransform squads = HudFrame("Squads", 620, 76);
            ObservatoryUi.Place(squads, new Vector2(.5f, 0), new Vector2(0, 22), squads.sizeDelta);
            string[] names = { "1  22기", "2  0기", "3  0기", "4 수비 6기", "5  전체" };
            for (int index = 0; index < names.Length; index++)
            {
                int squad = index;
                squadButtons[index] = Button(squads, names[index], 12 + 120 * index, 10, 116, 56, _ => SetSquad(squad), quiet: true);
            }
            RectTransform arrival = ObservatoryUi.Panel(squads, "Transfer Arrival", 0, 0, 116, 56,
                new Color32(35, 120, 126, 95), blocksInput: false);
            transferArrival = arrival.GetComponent<LegionUiFrame>();
            transferArrival.Style(11f, 2.5f, new Color32(145, 255, 251, 245));
            arrival.gameObject.SetActive(false);

            RectTransform commands = HudFrame("Commands", 318, 76);
            ObservatoryUi.Place(commands, Vector2.right, new Vector2(-24, 22), commands.sizeDelta);
            SolarFlarePreviewButton train = Button(commands, "양성", 10, 10, 146, 56, p => RequestPanel(Panel.Training, training, p), quiet: true);
            SolarFlarePreviewButton build = Button(commands, "건설", 162, 10, 146, 56, p => RequestPanel(Panel.Construction, construction, p), quiet: true);
            Bar(commands, "Command divider", 158, 20, 1, 36, SoftLine);
            ui.ButtonIcon(train, ui.Art.Element("water"));
            ui.ButtonIcon(build, ui.Art.Building(BuildingKind.Collector));
        }

        private void BuildMinimap()
        {
            RectTransform map = HudFrame("Minimap", 254, 236, blocksInput: false, layer: foregroundHud);
            ObservatoryUi.Place(map, Vector2.zero, new Vector2(24, 22), map.sizeDelta);
            Text(map, "북 ↑", 17, 14, 4, 52, 33, Accent);
            Text(map, "군단 중심", 17, 132, 4, 104, 33, Muted).alignment = TextAlignmentOptions.Right;
            Divider(map, 10, 38, 234);
            for (int i = 1; i <= 3; i++)
            {
                Bar(map, "Grid", 10 + i * 58, 51, 1, 169, SoftLine);
                Bar(map, "Grid", 10, 51 + i * 42, 234, 1, SoftLine);
            }
            RectTransform extent = Frame(map, "Camera extent", 79, 100, 94, 75, blocksInput: false);
            extent.GetComponent<LegionUiFrame>().color = new Color32(21, 99, 103, 110);
            ui.Icon(map, "Base marker", ui.Art.Building(BuildingKind.Base), 107, 122, 33, 33);
            for (int i = 0; i < squadMarkers.Length; i++)
            {
                LegionUiFrame marker = ObservatoryUi.Panel(map, "Squad marker", 35 + i * 51, 161 - (i % 2) * 83,
                    26, 23, Raised).GetComponent<LegionUiFrame>();
                Text(marker.transform, (i + 1).ToString(), 15, 0, 0, 26, 23, White).alignment = TextAlignmentOptions.Center;
                squadMarkers[i] = marker;
            }
        }

        private void BuildTraining()
        {
            training = CreateWindow("Training Window", 456, 338);
            ObservatoryUi.Place(training.Rect, Vector2.right, new Vector2(-24, 114), training.Rect.sizeDelta);
            Transform content = training.Content.transform;
            Title(content, "원소 양성", 37, 22, 13, 300, 55);
            Divider(content, 22, 72, 412);
            var water = Button(content, "물", 22, 88, 93, 52, null);
            var waterRect = (RectTransform)water.transform;
            ui.ButtonIcon(water, ui.Art.Element("water"), 29);
            water.Hovered = hovered => ElementHover(hovered, 4, waterRect);
            water.Pressed = _ => ShowElement(4, waterRect);
            Text(content, "자연 원소   ·   1기당 핵 8개   ·   6초", 19, 128, 88, 306, 52, Muted);
            trainingQuantity = Text(content, "양성 수량  1기", 20, 22, 157, 190, 34, White);
            trainingCost = Text(content, "필요 핵  8", 20, 232, 157, 202, 34, Accent);
            trainingCost.alignment = TextAlignmentOptions.Right;
            Slider quantity = ui.Slider(content, 0, 22, 196, 412);
            quantity.minValue = 1;
            quantity.maxValue = 12;
            quantity.wholeNumbers = true;
            quantity.SetValueWithoutNotify(1);
            quantity.onValueChanged.AddListener(value =>
            {
                trainingQuantity.text = $"양성 수량  {(int)value}기";
                trainingCost.text = $"필요 핵  {(int)value * 8}";
            });
            Text(content, "목적 분대는 하단 분대 버튼에서 선택", 17, 22, 232, 412, 32, Muted);
            Button(content, "양성 요청", 22, 273, 412, 45, _ =>
            {
                int destination = selectedSquad == 4 ? 1 : selectedSquad + 1;
                status.text = $"물 양성 미리보기  ·  {(int)quantity.value}기  ·  분대 {destination}";
            }, primary: true);
            training.Rect.gameObject.SetActive(false);
        }

        private void BuildConstruction()
        {
            construction = CreateWindow("Construction Window", 456, 328);
            ObservatoryUi.Place(construction.Rect, Vector2.right, new Vector2(-24, 114), construction.Rect.sizeDelta);
            Transform content = construction.Content.transform;
            Title(content, "시설 건설", 37, 22, 13, 300, 55);
            Divider(content, 22, 72, 412);
            BuildFacilityRow(content, "포집기", "6초마다 핵 1개", BuildingKind.Collector, 84);
            BuildFacilityRow(content, "응집로", "자연 원소 양성", BuildingKind.NatureForge, 150);
            BuildFacilityRow(content, "수호 위성", "사거리 6  ·  원소당 공격력 2/초", BuildingKind.NatureTower, 216);
            Text(content, "배치 미리보기 중 우클릭으로 취소", 17, 22, 285, 412, 26, Muted);
            placement = Frame(hud, "Placement", 0, 0, 151, 41, blocksInput: false);
            Text(placement, "배치 미리보기", 18, 12, 0, 127, 41, Accent).alignment = TextAlignmentOptions.Center;
            placement.gameObject.SetActive(false);
            construction.Rect.gameObject.SetActive(false);
        }

        private void BuildFacilityRow(Transform parent, string name, string detail, BuildingKind kind, float y)
        {
            ui.Icon(parent, name + " Icon", ui.Art.Building(kind), 22, y + 8, 40, 40);
            Text(parent, name, 23, 71, y, 224, 33, White, strong: true);
            Text(parent, detail, 17, 71, y + 30, 224, 28, Muted);
            Button(parent, "배치", 323, y + 7, 111, 44, _ => BeginPlacement(name));
            Divider(parent, 22, y + 63, 412);
        }

        private void BuildDashboard()
        {
            dashboard = CreateWindow("Dashboard Window", 1360, 704);
            PositionDashboard();
            Transform root = dashboard.Content.transform;
            Title(root, "현황", 50, 39, 13, 360, 78);
            dashboardHint = Text(root, "", 18, 800, 25, 410, 44, Muted);
            dashboardHint.alignment = TextAlignmentOptions.Right;
            Divider(root, 39, 95, 1282);
            dashboardOverview = ObservatoryUi.Rect(root, "Overview", 43, 186, 1274, 476);
            dashboardJourney = ObservatoryUi.Rect(root, "Journey", 43, 186, 1274, 476);
            dashboardMatchups = ObservatoryUi.Rect(root, "Matchups", 43, 186, 1274, 476);
            overviewButton = Button(root, "내 군단", 39, 108, 152, 52, _ => SetDashboardPage(dashboardOverview), primary: true, quiet: true);
            journeyButton = Button(root, "여정 기록", 201, 108, 152, 52, _ => SetDashboardPage(dashboardJourney), quiet: true);
            elementsButton = Button(root, "원소 안내", 1125, 108, 196, 52, _ => SetDashboardPage(dashboardMatchups), quiet: true);
            Divider(root, 39, 172, 1282);

            Text(dashboardOverview, "주력 원소   물", 22, 0, 0, 250, 36, White);
            Emphasize(Text(dashboardOverview, "핵 128   ·   인구 28/100", 24, 0, 33, 600, 44, Accent, strong: true));
            Title(dashboardOverview, "분대 현황", 27, 0, 90, 400, 42);
            string[] squads = { "1번    22기", "2번    0기", "3번    0기", "4번    수비대 6기" };
            string[] states = { "대기", "이동", "이동", "본진 대기" };
            for (int index = 0; index < squads.Length; index++)
            {
                float y = 134 + index * 41;
                Divider(dashboardOverview, 0, y, 642);
                dashboardSquadLabels[index] = Text(dashboardOverview, squads[index], 21, 8, y, 360, 40, index == 0 ? Accent : White);
                Text(dashboardOverview, states[index], 19, 390, y, 244, 40, Muted).alignment = TextAlignmentOptions.Right;
            }
            Divider(dashboardOverview, 0, 298, 642);
            Title(dashboardOverview, "원소 구성", 27, 0, 312, 400, 42);
            AddElementTiles(dashboardOverview, 357, showCount: true);

            Bar(dashboardOverview, "Vertical rule", 672, 1, 1, 485, SoftLine);
            Title(dashboardOverview, "세력 현황", 29, 705, 0, 420, 45);
            Text(dashboardOverview, "순위        닉네임", 19, 706, 58, 365, 34, Muted);
            Text(dashboardOverview, "총점", 19, 1155, 58, 115, 34, Muted).alignment = TextAlignmentOptions.Right;
            BuildRank(dashboardOverview, "1", "별의씨앗_01", "176", 99, current: true);
            BuildRank(dashboardOverview, "2", "새벽의파수꾼", "64", 150, current: false);
            Divider(dashboardOverview, 705, 201, 566);

            Title(dashboardJourney, "여정 기록", 29, 0, 0, 500, 49);
            BuildHistory("00:00", "원시핵에 도착", 68);
            BuildHistory("00:42", "첫 포집기 가동", 119);
            BuildHistory("02:18", "4번 수비대 편성", 170);
            Title(dashboardMatchups, "원소 안내", 29, 0, 0, 500, 49);
            Text(dashboardMatchups, "원소의 기본 정보를 확인하려면 아이콘에 포인터를 올리거나 선택하세요.", 20,
                0, 54, 840, 40, Muted);
            AddElementTiles(dashboardMatchups, 114, showCount: false);
            SetDashboardPage(dashboardOverview);
            dashboard.Rect.gameObject.SetActive(false);
        }

        private void PositionDashboard()
        {
            dashboardCanvasSize = canvasRect.rect.size;
            Vector2 size = dashboard.Rect.sizeDelta;
            // 조작 버튼과 큰 창 사이의 여백을 확보하면서 창 중심을 유지한다.
            float scale = Mathf.Min((dashboardCanvasSize.x - 480f) / size.x, (dashboardCanvasSize.y - 238f) / size.y);
            dashboard.Rect.localScale = Vector3.one * Mathf.Clamp(scale, .5f, 1f);
            ObservatoryUi.Place(dashboard.Rect, Vector2.one * .5f, new Vector2(0f, -10f), size);
        }

        private void BuildRank(Transform parent, string number, string name, string points, float y, bool current)
        {
            if (current) Bar(parent, "Player highlight", 705, y, 566, 51, new Color32(13, 55, 59, 197));
            Divider(parent, 705, y, 566);
            if (current) Bar(parent, "Player accent", 705, y + 7, 3, 37, Accent);
            Color color = current ? Accent : White;
            Text(parent, number, 21, 719, y, 60, 51, color);
            Text(parent, name, 23, 799, y, 320, 51, color);
            TMP_Text score = Text(parent, points, 23, 1155, y, 115, 51, color, strong: true);
            score.alignment = TextAlignmentOptions.Right;
            if (current) Emphasize(score);
        }

        private void BuildHistory(string time, string description, float y)
        {
            Divider(dashboardJourney, 0, y, 660);
            Text(dashboardJourney, time, 20, 8, y, 119, 51, Accent);
            Text(dashboardJourney, description, 22, 137, y, 512, 51, White);
        }

        private void AddElementTiles(Transform parent, float y, bool showCount)
        {
            for (int index = 0; index < ElementNames.Length; index++)
            {
                int element = index;
                string name = ElementNames[element];
                SolarFlarePreviewButton tile = Button(parent, name, (index % 7) * 92, y + (index / 7) * 64, 89, 59, null, quiet: true);
                var rect = (RectTransform)tile.transform;
                ui.Icon(rect, "Element icon", ui.Art.Element(name), 29, 1, 31, 31);
                TMP_Text label = tile.GetComponentInChildren<TMP_Text>();
                label.text = showCount ? $"{name} 2" : name;
                label.fontSizeMin = 12f;
                label.fontSizeMax = 17f;
                ObservatoryUi.Place(label.rectTransform, Vector2.up, new Vector2(1, -30), new Vector2(87, 26));
                tile.Hovered = hovered => ElementHover(hovered, element, rect);
                tile.Pressed = _ => ShowElement(element, rect);
            }
        }

        private void SetDashboardPage(RectTransform page)
        {
            dashboardOverview.gameObject.SetActive(page == dashboardOverview);
            dashboardJourney.gameObject.SetActive(page == dashboardJourney);
            dashboardMatchups.gameObject.SetActive(page == dashboardMatchups);
            StyleButton(overviewButton, page == dashboardOverview, quiet: true);
            StyleButton(journeyButton, page == dashboardJourney, quiet: true);
            StyleButton(elementsButton, page == dashboardMatchups, quiet: true);
            HideElement();
        }

        private void BuildCards()
        {
            collectorCard = CreateWindow("Collector Card", 336, 234);
            Transform content = collectorCard.Content.transform;
            ui.Icon(content, "Collector icon", ui.Art.Building(BuildingKind.Collector), 17, 18, 52, 52);
            collectorName = Title(content, "", 32, 78, 16, 151, 47);
            collectorState = Text(content, "", 19, 78, 60, 205, 28, Accent, strong: true);
            Divider(content, 22, 100, 292);
            collectorOutput = Text(content, "", 21, 22, 108, 292, 33, White);
            collectorHealth = Text(content, "", 19, 22, 142, 292, 30, Muted);
            upgradeButton = Button(content, "강화", 22, 178, 292, 43, _ =>
            {
                if (pinnedCollector != 0) return;
                upgradedCollectorMask |= 1 << pinnedCollector;
                UpdateCollector(pinnedCollector, fixedCard: true);
            }, primary: true);
            collectorCard.Rect.gameObject.SetActive(false);

            elementCard = CreateWindow("Element Card", 271, 108, blocksInput: false);
            elementCard.Close.gameObject.SetActive(false);
            elementIcon = ui.Icon(elementCard.Content.transform, "Element icon", null, 17, 17, 52, 52);
            elementName = Title(elementCard.Content.transform, "", 26, 78, 15, 175, 40);
            elementDetail = Text(elementCard.Content.transform, "", 17, 78, 58, 175, 30, Muted);
            elementCard.Rect.gameObject.SetActive(false);
        }

        private void ElementHover(bool hovered, int element, RectTransform anchor)
        {
            if (hovered) ShowElement(element, anchor);
            else if (displayedElement == element) HideElement();
        }

        private void ShowElement(int element, RectTransform anchor)
        {
            if (displayedElement == element) return;
            displayedElement = element;
            string name = ElementNames[element];
            elementName.text = name;
            elementIcon.sprite = ui.Art.Element(name);
            elementDetail.text = activePanel == Panel.Training ? "공격력 9  ·  사거리 6" : "보유 2기";
            Vector2 point = canvasRect.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.xMax, anchor.rect.yMax)));
            PlaceWithinCanvas(elementCard.Rect, point + new Vector2(11, 0));
            elementCard.Rect.gameObject.SetActive(true);
            hoverEffect.ShowStatic(elementCard.Rect, elementCard.Content, compact: true);
        }

        private void HideElement()
        {
            if (displayedElement < 0) return;
            displayedElement = -1;
            hoverEffect.Stop();
            elementCard.Rect.gameObject.SetActive(false);
        }

        private PreviewWindow CreateWindow(string name, float width, float height, bool blocksInput = true)
        {
            RectTransform rect = ObservatoryUi.Rect(windows, name, 0, 0, width, height);
            Image blocker = rect.gameObject.AddComponent<Image>();
            blocker.color = Color.clear;
            blocker.raycastTarget = blocksInput;
            blocker.canvasRenderer.cullTransparentMesh = false;
            RectTransform content = ObservatoryUi.Rect(rect, "Content", 0, 0, width, height);
            ObservatoryUi.Fill(content);
            CanvasGroup group = content.gameObject.AddComponent<CanvasGroup>();
            SolarFlarePreviewButton close = Button(content, "닫기", width - 88, 12, 74, 42, _ => Dismiss(), quiet: true);
            return new PreviewWindow { Rect = rect, Content = group, Close = close };
        }

        private RectTransform Layer(string name)
        {
            RectTransform layer = ObservatoryUi.Rect(canvasRect, name, 0, 0, 0, 0);
            ObservatoryUi.Fill(layer);
            return layer;
        }

        private SolarFlareWindowEffect CreateEffect(string name)
        {
            SolarFlareWindowEffect effect = Instantiate(windowEffectPrefab, canvasRect);
            effect.name = name;
            ObservatoryUi.Fill((RectTransform)effect.transform);
            return effect;
        }

        private Vector2 ToCanvas(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
            return local;
        }

        private void PositionAt(RectTransform rect, Vector2 screen) => PlaceWithinCanvas(rect, ToCanvas(screen));

        private void PlaceWithinCanvas(RectTransform rect, Vector2 topLeft)
        {
            Rect bounds = canvasRect.rect;
            Vector2 size = rect.sizeDelta;
            topLeft.x = Mathf.Clamp(topLeft.x, bounds.xMin + 18, bounds.xMax - size.x - 18);
            topLeft.y = Mathf.Clamp(topLeft.y, bounds.yMin + size.y + 18, bounds.yMax - 18);
            Vector2 offset = topLeft - new Vector2(bounds.xMin, bounds.yMax);
            ObservatoryUi.Place(rect, Vector2.up, offset, size);
        }

        private RectTransform Frame(Transform parent, string name, float x, float y, float width, float height, bool blocksInput = true)
        {
            RectTransform rect = ObservatoryUi.Panel(parent, name, x, y, width, height, Ink, blocksInput);
            rect.GetComponent<LegionUiFrame>().Style(12, 1.5f, Line);
            return rect;
        }

        private RectTransform HudFrame(string name, float width, float height, bool blocksInput = true, Transform layer = null,
            bool flow = true)
        {
            RectTransform rect = ObservatoryUi.Rect(layer != null ? layer : hud, name, 0, 0, width, height);
            var frame = rect.gameObject.AddComponent<SolarFlareHudFrame>();
            frame.raycastTarget = blocksInput;
            if (flow)
            {
                frame.ConfigureFlow(windowEffectPrefab.FlareMaterial, hudFlowWidth, hudFlowBrightness, hudFlowHaloStrength, hudFlowSpeed,
                    flowingHud.Count / 5f);
                flowingHud.Add(frame);
            }
            return rect;
        }

        private static Image Bar(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            Image bar = ObservatoryUi.Rect(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            bar.color = color;
            bar.raycastTarget = false;
            return bar;
        }

        private static void Divider(Transform parent, float x, float y, float width) =>
            Bar(parent, "Rule", x, y, width, 1, SoftLine);

        private SolarFlarePreviewButton Button(Transform parent, string caption, float x, float y, float width, float height,
            Action<Vector2> pressed, bool primary = false, bool quiet = false)
        {
            RectTransform rect = ObservatoryUi.Panel(parent, caption, x, y, width, height, Raised, true);
            var button = rect.gameObject.AddComponent<SolarFlarePreviewButton>();
            button.targetGraphic = rect.GetComponent<LegionUiFrame>();
            button.Pressed = pressed;
            Text(rect, caption, 20, 6, 0, width - 12, height, White, strong: true).alignment = TextAlignmentOptions.Center;
            ui.StyleButton(button, primary);
            StyleButton(button, primary, quiet);
            return button;
        }

        private static void StyleButton(SolarFlarePreviewButton button, bool primary, bool quiet = false)
        {
            var frame = (LegionUiFrame)button.targetGraphic;
            frame.color = primary ? Focus : Raised;
            frame.Style(11, primary ? 2 : 1.2f, primary ? Accent : Line);
            frame.canvasRenderer.cullTransparentMesh = false;
            ColorBlock colors = button.colors;
            colors.normalColor = quiet && !primary ? new Color(1, 1, 1, 0) : Color.white;
            button.colors = colors;
            button.GetComponentInChildren<TMP_Text>(true).color = primary ? Accent : White;
        }

        private static void SetButtonText(Button button, string value) => button.GetComponentInChildren<TMP_Text>(true).text = value;

        private TMP_Text Title(Transform parent, string value, float size, float x, float y, float width, float height)
        {
            TMP_Text label = Text(parent, value, size, x, y, width, height, Accent, strong: true);
            label.characterSpacing = 2.1f * windowEffect.TitleEmphasis;
            if (size >= 32f) Emphasize(label);
            return label;
        }

        private void Emphasize(TMP_Text label)
        {
            if (emphasisMaterial != null) label.fontSharedMaterial = emphasisMaterial;
        }

        private TMP_Text Text(Transform parent, string value, float size, float x, float y, float width, float height,
            Color color, bool strong = false)
        {
            TMP_Text label = ui.Label(parent, value, value, size, x, y, width, height, color);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .84f;
            label.fontSizeMax = size;
            if (strong) label.fontStyle = FontStyles.Bold;
            return label;
        }
    }
}
