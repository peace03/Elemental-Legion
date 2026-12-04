using ElementalLegion.Client.Input;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal enum HudPanelKind { None, Training, Construction, BuildingInfo, ElementInfo }

    /// <summary>전장 오른쪽 영역에 표시할 창 하나를 관리한다.</summary>
    public sealed partial class CombatHud
    {
        private const float ManagementWidth = 348;
        private const float ManagementHeight = 468;
        private const float TacticalConstructionWidth = 369;
        private const float TacticalConstructionHeight = 435;
        private const float TacticalWindowGap = 20;
        private readonly Button[] managementButtons = new Button[2];
        private readonly TMP_Text[] tacticalActionKeys = new TMP_Text[2];
        private static readonly int[] ManagementShortcutSlots = { ControlBindings.Training, ControlBindings.Construction };
        private ControlBindings managementControls = new ControlBindings();
        private SolarFlareWindowEffect managementFlare;
        private TMP_Text quickTransferFeedback;
        private byte quickTransferSource, quickTransferTarget;
        private double quickTransferFeedbackUntil;
        [SerializeField, Range(1, 8), Tooltip("빠른 전송 요청과 서버 결과를 표시할 시간(초)입니다.")]
        private float quickTransferFeedbackSeconds = 3;
        internal HudPanelKind CurrentPanel { get; private set; }

        private void BuildManagementPanels(ObservatoryUi ui, ElementalLegion.Shared.Data.GameRules gameRules)
        {
            commands = useElementalHudFrame
                ? ObservatoryUi.Rect(hudFooter, "Observatory commands", 0, 0, CompactCommandsWidth, tacticalFooterHeight)
                : BuildFlowingHudFrame("Observatory commands", 152, 36, .92f);
            string[] captions = { "양성", "건설" };
            for (int index = 0; index < managementButtons.Length; index++)
            {
                HudPanelKind panel = (HudPanelKind)(index + 1);
                managementButtons[index] = ui.PointerButton(commands, captions[index], 80 * index, 0, 72, 36,
                    origin => SetPanel(CurrentPanel == panel ? HudPanelKind.None : panel, origin));
                managementButtons[index].GetComponentInChildren<TMP_Text>().fontSize = 15;
                if (useElementalHudFrame)
                {
                    RectTransform slot = (RectTransform)managementButtons[index].transform;
                    slot.anchorMin = new Vector2(.5f * index, 0);
                    slot.anchorMax = new Vector2(.5f * (index + 1), 1);
                    slot.offsetMin = new Vector2(index == 0 ? 0 : 2, 0);
                    slot.offsetMax = new Vector2(index == 0 ? -2 : 0, 0);
                    RectTransform frame = ApplyTacticalButtonFrame(managementButtons[index],
                        index == 0 ? TacticalFrameKind.TrainingAction : TacticalFrameKind.ConstructionAction);
                    ObservatoryUi.Place(frame, new Vector2(.5f, .5f), new Vector2(-20, -2), new Vector2(36, 36));
                    TacticalUiGlyph.Add(frame, "Action icon", index == 0 ? TacticalGlyph.Grow : TacticalGlyph.Build,
                        7, 7, 22, 22, TacticalHudFrame.Accent);
                    TMP_Text key = tacticalActionKeys[index] = managementButtons[index].GetComponentInChildren<TMP_Text>();
                    key.name = "Action key";
                    key.text = managementControls.Label(ManagementShortcutSlots[index]);
                    key.enableAutoSizing = true;
                    key.fontSizeMin = 8;
                    key.fontSizeMax = 16;
                    key.textWrappingMode = TextWrappingModes.NoWrap;
                    key.alignment = TextAlignmentOptions.Center;
                    ObservatoryUi.Place(key.rectTransform, new Vector2(.5f, .5f), new Vector2(20, -2), new Vector2(42, 24));
                    SetButtonAccent(managementButtons[index], false, quiet: true);
                }
            }

            managementFlare = SolarFlareWindowEffect.Create(FlarePrefab, FlareLayer, ui.ReduceMotion);
            BuildTrainingPanel(ui, gameRules);
            construction = new ConstructionPanel(ui, content.transform, gameRules, names,
                (kind, x, z, element) => BuildRequested?.Invoke(kind, x, z, element), () => UpgradeRequested?.Invoke(),
                () => ClosePanel(), (id, branch, rank) => FacilityUpgradeRequested?.Invoke(id, branch, rank),
                FlarePrefab, tactical: useElementalHudFrame, playUiCue: cue => PlayUiCue?.Invoke(cue),
                demolishFacility: id => FacilityDemolishRequested?.Invoke(id), reportInsufficientCores: ShowInsufficientCores,
                reportBaseLevelLock: ShowBaseLevelLock, trainAtForge: TrainAtForge);
            if (managementFlare != null)
            {
                ObservatoryUi.PrepareFlareSurface(trainingPanel);
                managementFlare.StyleTitle(construction.Window.Find("Heading")?.GetComponent<TMP_Text>());
            }
            SetPanel(HudPanelKind.None);
        }

        private void ApplyManagementBindings(ControlBindings controls)
        {
            if (!useElementalHudFrame) return;
            managementControls = controls;
            for (int index = 0; index < tacticalActionKeys.Length; index++)
            {
                if (tacticalActionKeys[index] != null)
                    tacticalActionKeys[index].text = controls.Label(ManagementShortcutSlots[index]);
            }
        }

        internal void HandleManagementShortcuts()
        {
            if (!useElementalHudFrame) return;
            for (int index = 0; index < managementButtons.Length; index++)
            {
                Button button = managementButtons[index];
                if (!managementControls.Pressed(ManagementShortcutSlots[index]) ||
                    button == null || !button.isActiveAndEnabled || !button.IsInteractable()) continue;
                button.onClick.Invoke();
                break;
            }
        }

        private void LayoutManagementPanels(Vector2 canvasSize, float margin)
        {
            float height = canvasSize.y;
            float panelHeight = Mathf.Min(ManagementHeight, height - 156);
            float bottom = margin + squadPanel.rect.height + 8;
            Vector2 position = new Vector2(-margin, bottom + panelHeight - height);
            Vector2 size = new Vector2(ManagementWidth, panelHeight);
            construction.LayoutWorldInfo(size.x, size.y, position, margin + commands.rect.height + 8 - height);
            if (useElementalHudFrame)
            {
                bottom = margin + commands.rect.height + TacticalWindowGap;
                float defenseHeight = tacticalAttackedBuildingRow != null && tacticalAttackedBuildingRow.gameObject.activeSelf
                    ? -tacticalAttackedBuildingRow.anchoredPosition.y + tacticalAttackedBuildingRow.rect.height
                    : basePanel.rect.height;
                float top = margin + defenseHeight + CompactGap;
                float width = Mathf.Clamp(canvasSize.x - 2 * margin, 1, TacticalConstructionWidth);
                float availableHeight = Mathf.Max(1, height - top - bottom);
                panelHeight = Mathf.Min(panelHeight, availableHeight);
                Vector2 windowBottom = new Vector2(-margin, bottom);
                float trainingScale = Mathf.Min(width / TacticalTrainingDesignWidth, availableHeight / TacticalTrainingDesignHeight);
                var trainingSize = new Vector2(TacticalTrainingDesignWidth, TacticalTrainingDesignHeight) * trainingScale;
                ObservatoryUi.Place(trainingPanel, Vector2.right, windowBottom, trainingSize);
                tacticalTrainingContent.localScale = Vector3.one * trainingScale;
                construction.Layout(width, Mathf.Min(availableHeight, TacticalConstructionHeight), position);
                ObservatoryUi.Place(construction.Window, Vector2.right, windowBottom, construction.Window.sizeDelta);
            }
            else
            {
                ObservatoryUi.Place(trainingPanel, Vector2.one, position, size);
                construction.Layout(size.x, size.y, position);
                LayoutTrainingQueue(panelHeight);
            }
        }

        private void BuildManagementHeading(ObservatoryUi ui, RectTransform panel, string heading)
        {
            TMP_Text title = ui.Label(panel, "Heading", heading, 20, 12, 5, ManagementWidth - 62, 29, ObservatoryUi.Gold);
            managementFlare?.StyleTitle(title);
            Button close = ui.Button(panel, "닫기", ManagementWidth - 62, 5, 50, 29, () => ClosePanel());
            close.GetComponentInChildren<TMP_Text>().fontSize = 12;
        }

        internal void SetPanel(HudPanelKind panel, Vector2? screenOrigin = null)
        {
            HudPanelKind before = CurrentPanel;
            bool changed = before != panel;
            CurrentPanel = panel;
            if (trainingPanel == null || construction == null) return;
            if (changed) managementFlare?.Stop();
            if (panel != HudPanelKind.Training)
            {
                hoveredTrainingElement = -1;
                // 양성 창을 닫으면 고정을 풀고 자동 배정으로 돌아간다.
                pinnedForgeId = TrainingForgeChoice.Auto;
                expandedForges.Clear();
            }
            trainingPanel.gameObject.SetActive(panel == HudPanelKind.Training);
            bool constructionOpen = panel == HudPanelKind.Construction;
            if (construction.IsOpen != constructionOpen) construction.SetOpen(constructionOpen);
            if (!CanShowWorldInfo(panel)) construction.HideWorldInfo();
            for (int index = 0; index < managementButtons.Length; index++)
                SetButtonAccent(managementButtons[index], (int)panel == index + 1, quiet: true);
            if (panel == HudPanelKind.Training) RefreshTraining();
            if (!changed) return;
            if (panel is HudPanelKind.Training or HudPanelKind.Construction)
                PlayUiCue?.Invoke("hud_panel_open");
            else if (panel == HudPanelKind.None && before is HudPanelKind.Training or HudPanelKind.Construction)
                PlayUiCue?.Invoke("hud_panel_close");
            RectTransform window = panel == HudPanelKind.Training ? trainingPanel : constructionOpen ? construction.Window : null;
            if (window == null || managementFlare == null) return;
            if (screenOrigin.HasValue && Application.isPlaying)
            {
                managementFlare.BeginOpen(screenOrigin.Value);
                managementFlare.RevealExistingWindow(window);
            }
            else managementFlare.ShowStatic(window);
        }

        internal bool ClosePanel()
        {
            if (CurrentPanel == HudPanelKind.None) return false;
            if (CanShowWorldInfo(CurrentPanel)) construction?.CloseWorldInfo();
            SetPanel(HudPanelKind.None);
            return true;
        }

        private static bool CanShowWorldInfo(HudPanelKind panel) =>
            panel == HudPanelKind.None || panel == HudPanelKind.BuildingInfo || panel == HudPanelKind.ElementInfo;

        private void SetButtonAccent(Button button, bool selected, Color? outline = null, bool quiet = false)
        {
            if (button.targetGraphic is TacticalHudFrame tactical)
            {
                tactical.Style(tactical.CornerLength, selected ? 1.5f : 1, outline ?? (selected ? TacticalHudFrame.Accent : TacticalHudFrame.Divider));
                button.GetComponentInChildren<TMP_Text>(true).color = selected ? TacticalHudFrame.Accent : TacticalHudFrame.Text;
                ColorBlock colors = button.colors;
                colors.highlightedColor = TacticalHudFrame.Accent;
                colors.pressedColor = TacticalHudFrame.Divider;
                colors.selectedColor = colors.highlightedColor;
                button.colors = colors;
                return;
            }
            var frame = (LegionUiFrame)button.targetGraphic;
            if (FlarePrefab != null)
            {
                frame.color = selected ? new Color32(12, 66, 70, 255) : new Color32(9, 29, 34, 255);
                frame.Style(11f * PreviewToBattlefield, (selected ? 2f : 1.2f) * PreviewToBattlefield, outline ??
                    (selected ? new Color32(107, 248, 243, 255) : new Color32(31, 103, 112, 255)));
                if (!quiet) return;
                frame.canvasRenderer.cullTransparentMesh = false;
                ColorBlock colors = button.colors;
                colors.normalColor = !selected && !outline.HasValue ? new Color(1f, 1f, 1f, 0f) : Color.white;
                button.colors = colors;
                return;
            }

            frame.color = selected ? new Color32(12, 66, 77, 255) : ObservatoryUi.Raised;
            frame.Style(skin.Art.CornerCut, skin.Art.LineWidth, outline ?? (selected ? ObservatoryUi.Accent : ObservatoryUi.Gold));
        }

        internal void SetQuickTransferSource(byte squad)
        {
            if (quickTransferSource == squad) return;
            quickTransferSource = squad;
            RefreshSquadButtonAccents();
        }

        internal void SetQuickTransferFeedback(byte from, byte to, string message)
        {
            quickTransferTarget = string.IsNullOrEmpty(message) ? (byte)0 : to;
            quickTransferFeedbackUntil = Time.unscaledTimeAsDouble + Mathf.Clamp(quickTransferFeedbackSeconds, 1, 8);
            if (quickTransferFeedback != null)
            {
                quickTransferFeedback.text = quickTransferTarget == 0 ? string.Empty : $"{from} → {to} · {message}";
                quickTransferFeedback.transform.parent.gameObject.SetActive(quickTransferTarget != 0);
            }
        }

        private void TickQuickTransferFeedback(double now)
        {
            if (quickTransferTarget != 0 && now >= quickTransferFeedbackUntil)
                SetQuickTransferFeedback(0, 0, string.Empty);
        }
    }
}
