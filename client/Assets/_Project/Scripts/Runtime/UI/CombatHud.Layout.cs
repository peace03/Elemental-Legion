using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    public sealed partial class CombatHud
    {
        // 전장 Canvas의 1280 기준에 승인 프리뷰의 1920 기준 폭과 속도를 맞춘다.
        private const float PreviewToBattlefield = SolarFlareWindowEffect.PlayCanvasScale;
        private const float CompactCommandsWidth = 178;
        private const float CompactBaseWidth = 228;
        private const float CompactGap = 8;
        private const float TacticalMapInset = 4.5f;
        private const float TacticalMapHeader = 23;
        private const float TacticalSquadWidth = 526;
        private RectTransform hudHeader, mapPanel, squadPanel, commands, hudRect, basePanel, baseHealthFill, defenseAlertPanel;
        private RectTransform hudFooter;
        private TMP_Text baseFocusLabel;
        private TMP_Text tacticalCores, tacticalPopulation, tacticalTransfer, tacticalBaseLevel;
        private Image tacticalMainElement;
        private Material tacticalBackdrop;
        private int displayedElement = -1, displayedTransferCount = -1;
        private Button dashboardButton;
        private Image baseHealthIndicator;
        private MapTestMinimapResize mapResize;
        private Vector2 layoutSize;
        [Header("전술 HUD")]
        [SerializeField, InspectorName("전술 HUD"), Tooltip("금색 테두리와 배경 흐림 효과를 적용한 전술 HUD를 표시합니다.")]
        private bool useElementalHudFrame;
        [SerializeField, Tooltip("이 전장의 HUD에서 사용할 글꼴 원본입니다.")]
        private Font battlefieldFont;
        private TMP_FontAsset battlefieldFontAsset;
        [SerializeField, Range(48, 72), Tooltip("하단 전술 지휘판의 높이(Canvas 픽셀)입니다.")]
        private float tacticalFooterHeight = 60;
        [SerializeField, Range(8, 26), Tooltip("전술 HUD와 화면 가장자리 사이의 여백(Canvas 픽셀)입니다.")]
        private float tacticalMargin = 22;
        [SerializeField, Tooltip("주력 원소 문장의 크기(Canvas 픽셀)입니다.")]
        private Vector2 tacticalEmblemSize = new Vector2(183, 73);
        [Header("HUD 플레어")]
        [SerializeField, Tooltip("승인한 전장 HUD와 창의 플레어 프리팹입니다.")] private SolarFlareWindowEffect solarFlareEffectPrefab;
        [SerializeField, Range(0, 1), Tooltip("고정 HUD의 테두리 밝기입니다.")] private float hudFlowBrightness = .44f;
        [SerializeField, Min(1), Tooltip("승인 프리뷰 기준의 테두리 폭(UI 단위)입니다.")] private float hudFlowWidth = 42f;
        [SerializeField, Range(0, 1), Tooltip("고정 HUD에서 빛 가닥 주변의 번짐 밝기입니다.")] private float hudFlowHaloStrength = .2f;
        [SerializeField, Min(0), Tooltip("승인 프리뷰 기준의 테두리 이동 속도(UI 단위/초)입니다.")] private float hudFlowSpeed = 110f;
        [Header("전장 HUD 배치")]
        [SerializeField, Range(8, 26), Tooltip("전투 UI를 화면 가장자리에서 띄우는 거리(Canvas 픽셀)입니다.")] private float hudMargin = 16;
        [SerializeField, Range(10, 24), Tooltip("미니맵 분대 번호의 글자 크기(Canvas 픽셀)입니다.")] private float mapNumberSize = 10;
        [SerializeField, Tooltip("미니맵에서 카메라가 보는 영역을 둘러싼 선의 색입니다.")]
        private Color mapCameraOutlineColor = new Color32(210, 248, 255, 255);
        [SerializeField, Range(.75f, 3), Tooltip("미니맵 카메라 시야 테두리의 두께(Canvas 픽셀)입니다.")]
        private float mapCameraOutlineWidth = 1.5f;
        [SerializeField, Range(10, 24), Tooltip("전장 원소 위 분대 번호의 글자 크기(Canvas 픽셀)입니다.")] private float battlefieldNumberSize = 13;
        [SerializeField, Range(0, 360), Tooltip("시설 투영 카드가 미니맵과 분대 조작을 가리지 않도록 아래쪽에 남기는 공간입니다.")] private float buildingCardBottomClearance = 240;
        [SerializeField, Range(0, 200), Tooltip("시설 투영 카드가 상단 자원과 본진 상태를 가리지 않도록 남기는 공간입니다.")] private float buildingCardTopClearance = 88;
        [SerializeField, Min(0.05f), Tooltip("이동 점으로 표시하기 위한 두 서버 관측 사이의 거리(m)입니다.")] private float mapMotionThreshold = 0.2f;
        [SerializeField, Min(0.5f), Tooltip("미니맵 이동 점의 밝기가 반복되는 주기(초)입니다.")] private float mapMotionPeriod = 2.4f;
        internal float BuildingCardBottomClearance => Mathf.Clamp(buildingCardBottomClearance, 0, 360);
        internal float BuildingCardTopClearance => Mathf.Clamp(buildingCardTopClearance, 0, 200);

        internal Rect ElementalMapBounds => useElementalHudFrame && mapPanel != null
            ? new Rect(hudRect.rect.min, mapPanel.anchoredPosition + mapPanel.rect.size)
            : default;

        /// <summary>현황판을 배치할 때 왼쪽, 아래쪽, 오른쪽, 위쪽 HUD에 남길 Canvas 여백이다.</summary>
        internal Vector4 DashboardHudInsets
        {
            get
            {
                if (mapPanel == null || squadPanel == null || hudHeader == null || basePanel == null) return default;
                float padding = 2f * Mathf.Clamp(useElementalHudFrame ? tacticalMargin : hudMargin, 8, 26);
                float topPadding = useElementalHudFrame ? padding * .5f + 4f : padding;
                return new Vector4(mapPanel.rect.width + padding, squadPanel.rect.height + padding, padding,
                    Mathf.Max(hudHeader.rect.height, basePanel.rect.height) + topPadding);
            }
        }
        internal ObservatoryUi TacticalDashboardSkin => useElementalHudFrame ? skin : null;
        internal SolarFlareWindowEffect FlarePrefab => !useElementalHudFrame && solarFlareEffectPrefab != null && solarFlareEffectPrefab.FlareMaterial != null
            ? solarFlareEffectPrefab : null;
        internal RectTransform FlareLayer { get; private set; }
        internal Vector2 DashboardScreenCenter => dashboardButton != null
            ? ScreenCenter((RectTransform)dashboardButton.transform) : hudHeader != null ? ScreenCenter(hudHeader) : Vector2.zero;
        private SolarFlareWindowEffect defenseAccent;

        /// <summary>프리팹의 참조를 유지하고 전투 중 필요한 정보만 화면 가장자리에 배치한다.</summary>
        internal void BuildObservatory(ObservatoryUi ui, GameRules gameRules, ElementalVisuals buildingVisuals)
        {
            if (Map != null) return;
            if (battlefieldFont != null)
            {
                battlefieldFontAsset = TMP_FontAsset.CreateFontAsset(battlefieldFont);
                if (battlefieldFontAsset != null)
                {
                    battlefieldFontAsset.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { ui.Font };
                    ui = new ObservatoryUi(battlefieldFontAsset, ui);
                }
                else Debug.LogWarning("전장 글꼴을 읽지 못해 기본 글꼴을 사용합니다.", this);
            }
            skin = ui;
            visuals = buildingVisuals;
            worldCamera = visuals.TargetCamera;
            scaler = GetComponentInParent<CanvasScaler>();
            hudRect = (RectTransform)content.transform;
            interaction = content.AddComponent<CanvasGroup>();
            foreach (TMP_Text label in GetComponentsInChildren<TMP_Text>(true)) label.font = ui.Font;
            Transform oldAudio = content.transform.Find("AudioControls");
            if (oldAudio != null) oldAudio.gameObject.SetActive(false);

            if (useElementalHudFrame)
            {
                tacticalBackdrop = TacticalHudBackdropRendererFeature.Bind(worldCamera);
                hudFooter = ObservatoryUi.Rect(hudRect, "Command deck", 0, 0, 1, tacticalFooterHeight);
                tacticalMainElement = skin.Icon(hudRect, "Primary element", null, 0, 0, 1, 1);
                tacticalMainElement.enabled = false;
            }
            if (FlarePrefab != null)
            {
                FlareLayer = ObservatoryUi.Rect(hudRect, "HUD flare effects", 0, 0, 0, 0);
                ObservatoryUi.Fill(FlareLayer);
                defenseAccent = SolarFlareWindowEffect.Create(FlarePrefab, FlareLayer, ui.ReduceMotion);
            }
            BuildTopCapsules(ui);
            BuildPing(ui);
            BuildEvacuationControls(ui);
            BuildMap(ui, gameRules);
            BuildManagementPanels(ui, gameRules);
            BuildSquadControls(ui);
            feedback.transform.SetParent(content.transform, false);
            ObservatoryUi.Place(feedback.rectTransform, new Vector2(0.5f, 1),
                new Vector2(0, useElementalHudFrame ? -96 : -76), new Vector2(500, 30));
            feedback.fontSize = 15;
            feedback.alignment = TextAlignmentOptions.Center;
            feedback.color = useElementalHudFrame ? TacticalHudFrame.Text : ObservatoryUi.Gold;
            feedback.raycastTarget = false;
            BuildBattlefieldAlerts(ui);
            buildingTimerLayer = ObservatoryUi.Rect(content.transform, "Building timers", 0, 0, 0, 0);
            ObservatoryUi.Fill(buildingTimerLayer);
            buildingTimerLayer.SetAsFirstSibling();
            BuildBattlefieldSquadBadges(ui);
            if (FlareLayer != null) FlareLayer.SetAsLastSibling();
            RefreshLayout();
        }

        private RectTransform BuildFlowingHudFrame(string name, float width, float height, float phase)
        {
            if (useElementalHudFrame)
                return BuildTacticalPanel(hudRect, name, width, height, 10);
            if (FlarePrefab == null)
                return ObservatoryUi.Panel(hudRect, name, 0, 0, width, height, ObservatoryUi.Surface, true);

            RectTransform rect = ObservatoryUi.Rect(hudRect, name, 0, 0, width, height);
            var frame = rect.gameObject.AddComponent<SolarFlareHudFrame>();
            frame.raycastTarget = true;
            frame.ConfigureFlow(FlarePrefab.FlareMaterial, hudFlowWidth * PreviewToBattlefield, hudFlowBrightness,
                hudFlowHaloStrength, hudFlowSpeed * PreviewToBattlefield, phase);
            frame.SetReducedMotion(skin.ReduceMotion);
            return rect;
        }

        private RectTransform BuildTacticalPanel(Transform parent, string name, float width, float height, float corner,
            bool blocksPointer = true)
        {
            RectTransform panel = ObservatoryUi.Rect(parent, name, 0, 0, width, height);
            var frame = panel.gameObject.AddComponent<TacticalHudFrame>();
            frame.Configure(new Color32(0, 0, 0, tacticalBackdrop != null ? (byte)255 : (byte)0), corner);
            if (tacticalBackdrop != null) frame.material = tacticalBackdrop;
            frame.raycastTarget = blocksPointer;
            return panel;
        }

        private RectTransform ApplyTacticalButtonFrame(Button button, TacticalFrameKind kind)
        {
            var hitArea = (LegionUiFrame)button.targetGraphic;
            hitArea.color = Color.clear;
            hitArea.Style(0, 0, Color.clear);
            hitArea.canvasRenderer.cullTransparentMesh = false;
            RectTransform graphic = BuildTacticalPanel(button.transform, "Gold frame", 0, 0, 10);
            ObservatoryUi.Fill(graphic);
            graphic.SetAsFirstSibling();
            var frame = graphic.GetComponent<TacticalHudFrame>();
            frame.UseShape(kind);
            button.targetGraphic = frame;
            return graphic;
        }

        private Vector2 ScreenCenter(RectTransform rect)
        {
            var canvas = scaler != null ? scaler.GetComponent<Canvas>() : null;
            UnityEngine.Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(uiCamera, rect.TransformPoint(rect.rect.center));
        }

        private static Sprite TacticalIcon(string name) => Resources.Load<Sprite>($"MapTestHud/Tactical/{name}");

        private Button BuildTacticalMapShortcut(ObservatoryUi ui, string name, string glyph, string key, float right,
            System.Action clicked, out TMP_Text keyLabel)
        {
            Button button = ui.Button(mapPanel, name, 0, 0, 40, 21, clicked);
            ObservatoryUi.Place((RectTransform)button.transform, Vector2.one, new Vector2(-right, -4), new Vector2(40, 21));
            var frame = (LegionUiFrame)button.targetGraphic;
            frame.color = Color.clear;
            frame.Style(0, 0, Color.clear);
            frame.canvasRenderer.cullTransparentMesh = false;
            Image icon = ui.Icon(button.transform, $"{glyph} icon", TacticalIcon(glyph), 5, 4, 13, 13);
            icon.color = TacticalHudFrame.Accent;
            button.targetGraphic = icon;
            keyLabel = button.GetComponentInChildren<TMP_Text>();
            keyLabel.text = key;
            keyLabel.color = TacticalHudFrame.Text;
            keyLabel.fontSize = 12;
            keyLabel.enableAutoSizing = true;
            keyLabel.fontSizeMin = 8;
            keyLabel.fontSizeMax = 12;
            keyLabel.textWrappingMode = TextWrappingModes.NoWrap;
            ObservatoryUi.Place(keyLabel.rectTransform, Vector2.up, new Vector2(19, 0), new Vector2(19, 21));
            return button;
        }

        private void LayoutTacticalMapKeys()
        {
            if (!useElementalHudFrame || baseFocusLabel == null || recallLabel == null) return;
            float right = 5;
            LayoutKey(baseFocusLabel);
            LayoutKey(recallLabel);

            void LayoutKey(TMP_Text label)
            {
                float width = Mathf.Clamp(label.GetPreferredValues(label.text).x + 6, 19, 48);
                var button = (RectTransform)label.transform.parent;
                ObservatoryUi.Place(button, Vector2.one, new Vector2(-right, -4), new Vector2(width + 21, 21));
                ObservatoryUi.Place(label.rectTransform, Vector2.up, new Vector2(19, 0), new Vector2(width, 21));
                right += width + 23;
            }
        }

        private void BuildTacticalEconomy()
        {
            corePickupIcon.GetComponent<Image>().enabled = false;
            corePickupIcon.anchoredPosition = new Vector2(27, -14);
            corePickupIcon.sizeDelta = new Vector2(18, 18);
            corePickupGlow.rectTransform.anchoredPosition = corePickupIcon.anchoredPosition;
            corePickupGlow.rectTransform.sizeDelta = new Vector2(22, 22);
            TacticalUiGlyph.Add(corePickupIcon, "Core icon", TacticalGlyph.Core, 0, 0, 18, 18, TacticalHudFrame.Accent);
            TacticalUiGlyph.Add(hudHeader, "Population icon", TacticalGlyph.Population, 15, 32, 24, 17, TacticalHudFrame.Accent);
            TacticalUiGlyph.Add(hudHeader, "Transfer icon", TacticalGlyph.Transfer, 15, 59, 48, 17, TacticalHudFrame.Accent);
            tacticalCores = TacticalResource("핵 개수", 1, 46);
            tacticalPopulation = TacticalResource("인구수", 28, 45);
            tacticalTransfer = TacticalResource("분대 간 이동 유닛", 55, 69);
            for (int row = 1; row <= 3; row++)
                ObservatoryUi.Panel(hudHeader, $"Resource divider {row}", 10, row * 27, 117, .7f, TacticalHudFrame.Divider);
            economy.gameObject.SetActive(false);
        }

        private TMP_Text TacticalResource(string name, float y, float x)
        {
            TMP_Text value = skin.Label(hudHeader, $"{name} value", "", 16, x, y, 125 - x, 26, TacticalHudFrame.Accent);
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.enableAutoSizing = true;
            value.fontSizeMin = 9;
            value.fontSizeMax = 16;
            value.textWrappingMode = TextWrappingModes.NoWrap;
            return value;
        }

        private void RefreshDisplayedEconomy(GameplayFrame frame)
        {
            if (tacticalCores == null)
            {
                economy.text = $"핵 {frame.CoreBalance:N0}  ·  인구 {frame.Population:N0}/{frame.PopulationCap:N0}  ·  예약 {frame.ReservedPopulation:N0}";
                return;
            }
            tacticalCores.text = $"{frame.CoreBalance:N0}";
            tacticalPopulation.text = $"{frame.Population:N0} / {frame.PopulationCap:N0}";
            RefreshTacticalTransferCount();
            RefreshTacticalEmblem(frame.MainElement);
        }

        private void RefreshTacticalTransferCount()
        {
            if (tacticalTransfer == null) return;
            int count = Map?.ObservedTransferUnitCount ?? 0;
            if (count == displayedTransferCount) return;
            displayedTransferCount = count;
            tacticalTransfer.text = $"{count:N0}";
        }

        private void RefreshTacticalEmblem(int index)
        {
            if (tacticalMainElement == null || index == displayedElement) return;
            displayedElement = index;
            tacticalMainElement.sprite = index >= 0 && index < rules.Elements.Count && rules.Elements[index].Group == ElementGroup.Nature
                ? Resources.Load<Sprite>($"MapTestHud/Emblems/{rules.Elements[index].Id}") : null;
            tacticalMainElement.enabled = tacticalMainElement.sprite != null;
        }

        private void BuildTopCapsules(ObservatoryUi ui)
        {
            Transform legacyHeader = economy.transform.parent;
            hudHeader = BuildFlowingHudFrame("Resources", useElementalHudFrame ? 130 : 354, useElementalHudFrame ? 83 : 44, .07f);
            BuildCorePickupFeedback(ui);
            economy.transform.SetParent(hudHeader, false);
            ObservatoryUi.Place(economy.rectTransform, Vector2.up, new Vector2(44, -3), new Vector2(246, 38));
            economy.fontSize = 15;
            economy.alignment = TextAlignmentOptions.MidlineLeft;
            economy.raycastTarget = false;
            if (useElementalHudFrame)
            {
                hudHeader.GetComponent<TacticalHudFrame>().UseShape(TacticalFrameKind.Resources);
                BuildTacticalEconomy();
                basePanel = BuildFlowingHudFrame("Base health", CompactBaseWidth, 62, .32f);
                basePanel.GetComponent<TacticalHudFrame>().UseShape(TacticalFrameKind.Base);
                TacticalUiGlyph.Add(basePanel, "Base icon", TacticalGlyph.Base, 14, 9, 19, 19, TacticalHudFrame.Accent);
                mapStatus = ui.Label(basePanel, "Base status", "", 16, 39, 6, 124, 25, TacticalHudFrame.Text);
                mapStatus.alignment = TextAlignmentOptions.Center;
                mapStatus.enableAutoSizing = true;
                mapStatus.fontSizeMin = 10;
                mapStatus.fontSizeMax = 16;
                mapStatus.textWrappingMode = TextWrappingModes.NoWrap;
                tacticalBaseLevel = ui.Label(basePanel, "Base level", "", 15, 165, 6, 48, 25, TacticalHudFrame.Accent);
                tacticalBaseLevel.alignment = TextAlignmentOptions.MidlineRight;
                BuildBaseHealthBar(14, 35, 200);
                BuildTacticalDefenseRow(ui);
            }
            else BuildLegacyBaseCapsule(ui);

            defenseAlertPanel = useElementalHudFrame
                ? ObservatoryUi.Rect(hudRect, "Defense alert panel", 0, 0, 270, 36)
                : ObservatoryUi.Panel(content.transform, "Defense alert panel", 0, 0, 270, 36, ObservatoryUi.Surface);
            defenseAlert = ui.Label(defenseAlertPanel, "Defense alert", "", 13, 10, 0, 250, 36, ObservatoryUi.Danger);
            defenseAlert.alignment = TextAlignmentOptions.MidlineRight;
            defenseAlert.enableAutoSizing = true;
            defenseAlert.fontSizeMin = 10;
            defenseAlert.fontSizeMax = 13;
            defenseAlert.enabled = !useElementalHudFrame;
            defenseAlertPanel.gameObject.SetActive(false);

            // 예전 머리글 아래에 있던 참조가 비활성화되기 전에 각 새 영역으로 옮긴다.
            if (composition.transform.IsChildOf(legacyHeader)) composition.transform.SetParent(content.transform, false);
            if (feedback.transform.IsChildOf(legacyHeader)) feedback.transform.SetParent(content.transform, false);
            legacyHeader.gameObject.SetActive(false);
        }

        private void BuildLegacyBaseCapsule(ObservatoryUi ui)
        {
            if (FlarePrefab != null)
            {
                economy.color = ObservatoryUi.Accent;
                economy.fontStyle = FontStyles.Bold;
            }
            dashboardButton = ui.PointerButton(hudHeader, "현황", 292, 6, 54, 32,
                point => DashboardRequested?.Invoke(point));
            dashboardButton.GetComponentInChildren<TMP_Text>().fontSize = 13;
            SetButtonAccent(dashboardButton, false, quiet: true);

            basePanel = BuildFlowingHudFrame("Base health", 270, 44, .32f);
            mapStatus = ui.Label(basePanel, "Base status", "", 15, 12, 3, 173, 26, ObservatoryUi.TextColor);
            BuildBaseHealthBar(12, 31, 173);
            BuildBaseFocusButton(ui, basePanel, 193, 6, 68, 32);
        }

        private void BuildBaseHealthBar(float x, float y, float width)
        {
            RectTransform track = ObservatoryUi.Panel(basePanel, "Base health track", x, y, width, useElementalHudFrame ? 6 : 4,
                useElementalHudFrame ? new Color32(89, 70, 53, 235) : ObservatoryUi.Raised);
            baseHealthFill = ObservatoryUi.Panel(track, "Base health fill", 0, 0, 0, 0,
                useElementalHudFrame ? TacticalHudFrame.Accent : ObservatoryUi.Accent);
            baseHealthIndicator = baseHealthFill.GetComponent<Image>();
            ObservatoryUi.Fill(baseHealthFill);
            baseHealthFill.anchorMax = Vector2.up;
        }

        private void BuildBaseFocusButton(ObservatoryUi ui, RectTransform parent, float x, float y, float width, float height)
        {
            Button baseFocusButton = ui.Button(parent, "B", x, y, width, height,
                () => BaseFocusRequested?.Invoke());
            SetButtonAccent(baseFocusButton, false, quiet: true);
            baseFocusLabel = baseFocusButton.GetComponentInChildren<TMP_Text>();
            ObservatoryUi.Fill(baseFocusLabel.rectTransform);
            baseFocusLabel.fontSize = 12;
            baseFocusLabel.enableAutoSizing = true;
            baseFocusLabel.fontSizeMin = 9;
            baseFocusLabel.fontSizeMax = 12;
        }

        [Header("전술 미니맵")]
        [SerializeField, Tooltip("탐색한 곳에 덧입힐 이 전장의 지형 음영입니다. 160×160 읽기 가능 텍스처를 지정하거나 비워 두세요.")]
        private Texture2D tacticalMinimapRelief;
        [SerializeField, Min(1), Tooltip("미니맵을 처음 표시할 때 정사각형 한 변의 길이(Canvas 픽셀)입니다.")]
        private float mapTestInitialSize = 189;
        [SerializeField, Min(148), Tooltip("화면에 여유가 있을 때 사용할 미니맵의 최소 길이(Canvas 픽셀)입니다.")]
        private float mapTestMinimumSize = 166;
        [SerializeField, Min(148), Tooltip("미니맵의 최대 길이(Canvas 픽셀)입니다. 화면 여유에 따라 더 작아질 수 있습니다.")]
        private float mapTestMaximumSize = 336;
        [SerializeField, Tooltip("미니맵의 귀환·본진 단축키 뒤에 채우는 배경색입니다.")]
        private Color32 mapTestHeaderColor = new Color32(31, 27, 24, 255);

        private void BuildMap(ObservatoryUi ui, GameRules gameRules)
        {
            float width = useElementalHudFrame ? mapTestInitialSize : 194;
            float height = useElementalHudFrame ? mapTestInitialSize + TacticalMapHeader : 218;
            mapPanel = BuildFlowingHudFrame("Observatory map", width, height, .57f);
            RectTransform terrain = ObservatoryUi.Rect(mapPanel, "Exploration", 10, 30, 174, 174);
            if (useElementalHudFrame)
            {
                mapPanel.GetComponent<TacticalHudFrame>().UseShape(TacticalFrameKind.Minimap);
                mapPanel.GetComponent<TacticalHudFrame>().Style(0, 1, TacticalHudFrame.Divider);
                ObservatoryUi.Fill(terrain);
                terrain.offsetMin = Vector2.one * TacticalMapInset;
                terrain.offsetMax = new Vector2(-TacticalMapInset, -TacticalMapInset - TacticalMapHeader);
                RectTransform header = ObservatoryUi.Rect(mapPanel, "Shortcut header", 0, 0, 0, 0);
                header.anchorMin = Vector2.up;
                header.anchorMax = Vector2.one;
                header.offsetMin = new Vector2(TacticalMapInset, terrain.offsetMax.y);
                header.offsetMax = new Vector2(-TacticalMapInset, -TacticalMapInset);
                var background = header.gameObject.AddComponent<Image>();
                background.color = new Color32(mapTestHeaderColor.r, mapTestHeaderColor.g, mapTestHeaderColor.b, 255);
                background.raycastTarget = false;
                BuildTacticalMapShortcut(ui, "B", "Base", baseFocusKey, 5, () => BaseFocusRequested?.Invoke(), out baseFocusLabel);
                mapResize = MapTestMinimapResize.Create(mapPanel, mapTestMinimumSize, mapTestMaximumSize,
                    InvalidateHudLayout, TacticalMapHeader);
            }
            else
            {
                ui.Label(mapPanel, "Map north", "북 ↑", 12, 10, 3, 52, 24, ObservatoryUi.Muted);
                Button center = ui.Button(mapPanel, "군단 중심", 96, 3, 88, 24, () => CameraCenterRequested?.Invoke());
                SetButtonAccent(center, false, quiet: true);
                center.GetComponentInChildren<TMP_Text>().fontSize = 12;
            }
            RawImage mapImage = terrain.gameObject.AddComponent<RawImage>();
            mapImage.raycastTarget = false;
            terrain.gameObject.AddComponent<RectMask2D>();
            RectTransform markers = ObservatoryUi.Rect(terrain, "Observed markers", 0, 0, 174, 174);
            ObservatoryUi.Fill(markers);
            Map = markers.gameObject.AddComponent<ObservatoryMap>();
            Map.Initialize(mapImage, gameRules);
            Map.ConfigureCameraOutline(mapCameraOutlineColor, mapCameraOutlineWidth);
            if (useElementalHudFrame) Map.ConfigureTacticalMarkers(TacticalIcon("Base"), tacticalMinimapRelief);
            Map.ConfigureMarkers(ui, mapNumberSize, mapMotionThreshold, mapMotionPeriod);
            Map.SetSelectedSquads(selectedSquadMask);
            Map.FocusRequested += position => MapFocusRequested?.Invoke(position);
            Map.MovePointerChanged += (position, held, pressed) => MapMovePointerChanged?.Invoke(position, held, pressed);
        }

        private void InvalidateHudLayout() => layoutSize = default;

        private void RefreshLayout()
        {
            if (hudRect == null || scaler == null) return;
            Vector2 size = hudRect.rect.size;
            if (size.x <= 0 || size.y <= 0) size = scaler.referenceResolution;
            if (size == layoutSize) return;
            layoutSize = size;
            float margin = Mathf.Clamp(useElementalHudFrame ? tacticalMargin : hudMargin, 8, 26);
            ObservatoryUi.Place(hudHeader, Vector2.up, new Vector2(margin, -margin), hudHeader.sizeDelta);
            ObservatoryUi.Place(defenseAlertPanel, Vector2.one, new Vector2(-margin, -margin - 48), defenseAlertPanel.sizeDelta);
            if (useElementalHudFrame) LayoutTacticalHud(size, margin);
            else
            {
                ObservatoryUi.Place(basePanel, Vector2.one, new Vector2(-margin, -margin), basePanel.sizeDelta);
                ObservatoryUi.Place(mapPanel, Vector2.zero, new Vector2(margin, margin), mapPanel.sizeDelta);
                ObservatoryUi.Place(squadPanel, new Vector2(.5f, 0), new Vector2(0, margin), squadPanel.sizeDelta);
                ObservatoryUi.Place(commands, Vector2.right, new Vector2(-margin, margin), commands.sizeDelta);
            }
            LayoutManagementPanels(size, margin);
        }

        private void LayoutTacticalHud(Vector2 size, float inset)
        {
            float width = size.x - 2f * inset;
            float height = Mathf.Clamp(tacticalFooterHeight, 48, 72);
            const float minSquadWidth = 5 * 40;
            float maxMapWidth = (width - minSquadWidth) * .5f - CompactGap;
            float maxMapHeight = size.y - FieldChat.BottomInset - inset - CompactGap - TacticalMapHeader;
            mapResize.ClampTo(Mathf.Min(maxMapWidth, maxMapHeight));
            float mapWidth = mapPanel.sizeDelta.x;
            var corner = new Vector2(inset, inset);
            ObservatoryUi.Place(hudFooter, Vector2.zero, corner, new Vector2(width, height));
            ObservatoryUi.Place(mapPanel, Vector2.zero, corner, mapPanel.sizeDelta);
            ObservatoryUi.Place(basePanel, Vector2.one, new Vector2(-inset, -inset), basePanel.sizeDelta);
            float squadWidth = Mathf.Clamp(width - 2 * (Mathf.Max(mapWidth, CompactCommandsWidth) + CompactGap), 1, TacticalSquadWidth);
            ObservatoryUi.Place(squadPanel, new Vector2(.5f, 0), Vector2.zero, new Vector2(squadWidth, height));
            ObservatoryUi.Place(commands, Vector2.right, Vector2.zero, new Vector2(CompactCommandsWidth, height));
            ObservatoryUi.Place(tacticalMainElement.rectTransform, new Vector2(.5f, 1),
                new Vector2(0, -inset), new Vector2(Mathf.Max(1, tacticalEmblemSize.x), Mathf.Max(1, tacticalEmblemSize.y)));
        }
    }
}
