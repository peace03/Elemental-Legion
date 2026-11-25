using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>클릭 위치의 분출부터 창의 둘레가 완성되고 잔흐름이 남을 때까지 재생한다.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SolarFlareWindowEffect : MonoBehaviour
    {
        [SerializeField, Tooltip("분출, 연결선, 창에 사용할 태양 플레어 원본 재질입니다.")]
        private Material flareMaterial;

        [Header("창을 여는 연출")]
        [SerializeField, Range(.15f, 1f), Tooltip("창의 배치가 끝난 뒤 완전히 펼쳐지기까지 걸리는 시간(초)입니다.")]
        private float openSeconds = .44f;
        [SerializeField, Range(.15f, .8f), Tooltip("시설 카드가 연결되고 완전히 펼쳐지기까지 걸리는 시간(초)입니다.")]
        private float compactOpenSeconds = .34f;
        [SerializeField, Min(.5f), Tooltip("창이 열린 뒤 빛줄기가 둘레를 한 바퀴 도는 시간(초)입니다.")]
        private float flowSeconds = 8f;
        [SerializeField, Range(6, 64), Tooltip("창 모서리를 둥글게 만드는 반경(Canvas 단위)입니다.")]
        private float cornerRadius = 24f;
        [SerializeField, Range(14, 90), Tooltip("테두리에서 바깥으로 펼쳐지는 빛의 폭(Canvas 단위)입니다.")]
        private float spreadWidth = 64f;
        [SerializeField, Range(12, 60), Tooltip("시설 카드와 원소 카드 바깥으로 펼쳐지는 빛의 폭(Canvas 단위)입니다.")]
        private float compactSpreadWidth = 31f;
        [SerializeField, Range(.2f, 2f), Tooltip("빛줄기와 분출의 밝기 배율입니다.")]
        private float brightness = 1.09f;
        [SerializeField, Range(.2f, 2f), Tooltip("시설 카드와 원소 카드에 쓰는 빛의 밝기 배율입니다.")]
        private float compactBrightness = .83f;
        [SerializeField, Range(0, 2), Tooltip("모서리에서 퍼지는 잔가지의 밝기 배율입니다.")]
        private float branchStrength = 1.15f;
        [SerializeField, Range(18, 120), Tooltip("바탕이 펼쳐지는 경계의 부드러운 폭(Canvas 단위)입니다.")]
        private float fillFeather = 64f;
        [SerializeField, Range(0, 2), Tooltip("제목 글자의 자간과 강조를 조정하는 배율입니다.")]
        private float titleEmphasis = 1f;
        [SerializeField, Range(.12f, .8f), Tooltip("분대 출발 칸에서 도착 칸까지 빛줄기가 이동하는 시간(초)입니다.")]
        private float transferSeconds = .30f;

        private enum Stage { Idle, AwaitingLayout, Opening, Flow, Static, Accent, Transfer }

        private const float ContactProgress = .32f;
        private const float TransferTailSeconds = .12f;
        internal const float PlayCanvasScale = 1280f / 1920f;

        private static readonly int Layer = Shader.PropertyToID("_Layer");
        private static readonly int Perimeter = Shader.PropertyToID("_Perimeter");
        private static readonly int StartDistance = Shader.PropertyToID("_StartDistance");
        private static readonly int FlowHead = Shader.PropertyToID("_FlowHead");
        private static readonly int Reveal = Shader.PropertyToID("_Reveal");
        private static readonly int Opening = Shader.PropertyToID("_Opening");
        private static readonly int Motion = Shader.PropertyToID("_Motion");
        private static readonly int Elapsed = Shader.PropertyToID("_Elapsed");
        private static readonly int Brightness = Shader.PropertyToID("_Brightness");
        private static readonly int BranchStrength = Shader.PropertyToID("_BranchStrength");
        private static readonly int SpreadWidth = Shader.PropertyToID("_SpreadWidth");
        private static readonly int RectSize = Shader.PropertyToID("_RectSize");
        private static readonly int Origin = Shader.PropertyToID("_Origin");
        private static readonly int Destination = Shader.PropertyToID("_Destination");
        private static readonly int Burst = Shader.PropertyToID("_Burst");
        private static readonly int Anchor = Shader.PropertyToID("_Anchor");
        private static readonly int Connect = Shader.PropertyToID("_Connect");
        private static readonly int BendSign = Shader.PropertyToID("_BendSign");
        private static readonly int FillOrigin = Shader.PropertyToID("_FillOrigin");
        private static readonly int FillRadius = Shader.PropertyToID("_FillRadius");
        private static readonly int FillFeather = Shader.PropertyToID("_FillFeather");

        private Stage stage;
        private RectTransform layerRoot;
        private Canvas canvas;
        private RectTransform window;
        private CanvasGroup content;
        private RawImage launch;
        private SolarFlareGraphic border, fill;
        private Material borderMaterial, fillMaterial, launchMaterial, titleMaterial;
        private double requestAt, layoutAt, flowAt;
        private float startFraction, lastPerimeter;
        private float fullFillRadius, lastFillRadius = -1f, contentDistance;
        private Rect fillRect;
        private Vector2 fillOrigin;
        private Vector2 launchSize, launchOrigin, launchDestination;
        private RectTransform transferSource, transferDestination;
        private Action transferArrival;
        private bool reducedMotion, compact, revealWindowChildren;
        private readonly List<RevealRegion> regions = new(64);
        private readonly Vector3[] corners = new Vector3[4];

        private readonly struct RevealRegion
        {
            internal readonly float Distance;
            private readonly CanvasGroup group;
            private readonly float alpha;
            private readonly bool interactable, blocksRaycasts;

            internal RevealRegion(CanvasGroup group, float distance)
            {
                this.group = group;
                Distance = distance;
                alpha = group.alpha;
                interactable = group.interactable;
                blocksRaycasts = group.blocksRaycasts;
            }

            internal void SetProgress(float progress) => SetGroup(group, alpha * progress,
                interactable && progress > 0f, blocksRaycasts && progress > 0f);
        }

        public float TitleEmphasis => titleEmphasis;
        internal Material FlareMaterial => flareMaterial;
        internal Vector2 ScreenOrigin { get; private set; }
        private UnityEngine.Camera CanvasCamera => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        private float OpenDuration => Mathf.Max(.01f, compact ? compactOpenSeconds : openSeconds);
        private float Spread => compact ? compactSpreadWidth : spreadWidth;
        private float GlowBrightness => compact ? compactBrightness : brightness;
        private float Feather => Mathf.Max(1f, fillFeather * (compact ? .52f : 1f));

        /// <summary>플레이 Canvas 단위에 맞춰 승인한 창 연출을 복제한다.</summary>
        internal static SolarFlareWindowEffect Create(SolarFlareWindowEffect source, Transform parent, bool reducedMotion)
        {
            if (source == null || parent == null) return null;
            var effect = Instantiate(source, parent, false);
            ObservatoryUi.Fill((RectTransform)effect.transform);
            effect.cornerRadius *= PlayCanvasScale;
            effect.spreadWidth *= PlayCanvasScale;
            effect.compactSpreadWidth *= PlayCanvasScale;
            effect.fillFeather *= PlayCanvasScale;
            effect.SetReducedMotion(reducedMotion);
            return effect;
        }

        /// <summary>요청의 좌표와 시간을 보존한 채 로드가 끝난 창의 Canvas로 옮긴다.</summary>
        internal void MoveTo(Transform layer)
        {
            transform.SetParent(layer, false);
            canvas = GetComponentInParent<Canvas>();
        }

        internal void StyleTitle(TMP_Text label)
        {
            if (label == null) return;
            label.color = ObservatoryUi.Accent;
            label.fontStyle |= FontStyles.Bold;
            label.characterSpacing = 2.1f * titleEmphasis;
            if (label.fontSize < 32f * PlayCanvasScale) return;
            if (titleMaterial == null) titleMaterial = CreateTitleEmphasis(label.font?.material);
            if (titleMaterial != null) label.fontSharedMaterial = titleMaterial;
        }

        internal static Material CreateTitleEmphasis(Material source)
        {
            if (source == null || !source.HasProperty("_UnderlaySoftness")) return null;
            // 중심을 맞춘 저휘도 언더레이로 제목 외곽만 밝힌다.
            var material = new Material(source) { name = "Solar Flare Title", hideFlags = HideFlags.HideAndDontSave };
            material.DisableKeyword("UNDERLAY_INNER");
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor", new Color(.04f, .88f, .9f, .4f));
            material.SetFloat("_UnderlayOffsetX", 0);
            material.SetFloat("_UnderlayOffsetY", 0);
            material.SetFloat("_UnderlayDilate", .14f);
            material.SetFloat("_UnderlaySoftness", .43f);
            return material;
        }

        /// <summary>수락한 입력의 화면 픽셀 좌표를 저장하고 분출을 시작한다.</summary>
        public void BeginOpen(Vector2 screenOrigin, bool compact = false)
        {
            Stop();
            if (!Initialize()) return;
            this.compact = compact;
            ScreenOrigin = screenOrigin;
            requestAt = Time.unscaledTimeAsDouble;
            stage = Stage.AwaitingLayout;
            SetLaunchBounds(null);
            Advance(requestAt);
        }

        /// <summary>아직 대기 중인 요청만 받아 확정된 창에 효과를 붙인다.</summary>
        public bool RevealWindow(RectTransform target, CanvasGroup contentGroup = null, bool compact = false) =>
            RevealWindow(target, contentGroup, compact, revealChildren: false);

        /// <summary>기존 창의 배치와 계층을 유지하면서 바탕이 닿은 자식부터 표시한다.</summary>
        internal bool RevealExistingWindow(RectTransform target, bool compact = false) =>
            RevealWindow(target, null, compact, revealChildren: true);

        private bool RevealWindow(RectTransform target, CanvasGroup contentGroup, bool compact, bool revealChildren)
        {
            if (stage != Stage.AwaitingLayout || target == null) return false;
            revealWindowChildren = revealChildren;
            Attach(target, contentGroup, compact);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(window, ScreenOrigin, CanvasCamera, out Vector2 local))
                local = window.rect.center;
            float perimeter = Mathf.Max(border.PerimeterLength, .001f);
            startFraction = border.FindNearestDistance(local) / perimeter;
            PrepareFill(perimeter);
            layoutAt = Time.unscaledTimeAsDouble;
            flowAt = layoutAt + OpenDuration;
            stage = reducedMotion ? Stage.Flow : Stage.Opening;
            Advance(layoutAt);
            return true;
        }

        /// <summary>호버 정보처럼 개방 연출 없이 완성된 창을 표시한다.</summary>
        public void ShowStatic(RectTransform target, CanvasGroup contentGroup = null, bool compact = false)
        {
            Stop();
            if (target == null || !Initialize()) return;
            Attach(target, contentGroup, compact);
            startFraction = 0f;
            stage = Stage.Static;
            PrepareFill(border.PerimeterLength);
            Advance(Time.unscaledTimeAsDouble);
        }

        /// <summary>본진 경보가 발생한 화면 위치에서 짧은 빛을 보낸다.</summary>
        public void PlayAccent(Vector2 screenOrigin)
        {
            Stop();
            if (reducedMotion || !Initialize()) return;
            compact = false;
            ScreenOrigin = screenOrigin;
            requestAt = Time.unscaledTimeAsDouble;
            stage = Stage.Accent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layerRoot, screenOrigin, CanvasCamera, out Vector2 local);
            float direction = local.x + 100f > layerRoot.rect.xMax ? -1f : 1f;
            SetLaunchBounds(layerRoot.TransformPoint(local + new Vector2(direction * 96f, 8f)));
            Advance(requestAt);
        }

        /// <summary>전송한 두 칸의 위쪽을 잇고, 도착 시 표시를 한 번 호출한다.</summary>
        internal void PlayTransfer(RectTransform source, RectTransform destination, Action arrived)
        {
            Stop();
            if (source == null || destination == null || source == destination ||
                !source.gameObject.activeInHierarchy || !destination.gameObject.activeInHierarchy) return;
            if (reducedMotion || !Initialize())
            {
                arrived?.Invoke();
                return;
            }

            compact = false;
            transferSource = source;
            transferDestination = destination;
            transferArrival = arrived;
            stage = Stage.Transfer;
            requestAt = Time.unscaledTimeAsDouble;
            Advance(requestAt);
        }

        public void SetReducedMotion(bool enabled)
        {
            if (reducedMotion == enabled) return;
            reducedMotion = enabled;
            lastFillRadius = -1f;
            double now = Time.unscaledTimeAsDouble;
            if (enabled && stage == Stage.Accent)
            {
                Stop();
                return;
            }
            if (enabled && stage == Stage.Opening) { CompleteOpening(); return; }
            if (stage == Stage.Flow) flowAt = now;
            Advance(now);
        }

        internal void CompleteOpening()
        {
            if (stage != Stage.Opening) return;
            stage = Stage.Flow;
            flowAt = Time.unscaledTimeAsDouble;
            CompleteContent();
            Advance(flowAt);
        }

        /// <summary>대기 중인 열기를 취소하고 다음 창에 쓸 렌더러를 회수한다.</summary>
        public void Stop()
        {
            stage = Stage.Idle;
            ClearTransfer();
            if (launch != null) launch.gameObject.SetActive(false);
            Detach(border);
            Detach(fill);
            CompleteContent();
            window = null;
            content = null;
        }

        private bool Initialize()
        {
            if (launch != null && border != null && fill != null) return true;
            layerRoot = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            if (canvas == null || flareMaterial == null)
            {
                Debug.LogError($"{name}: 상위 Canvas와 flareMaterial 참조가 필요합니다.", this);
                return false;
            }

            if (borderMaterial == null) borderMaterial = CreateMaterial(0f);
            if (fillMaterial == null) fillMaterial = CreateMaterial(1f);
            if (launchMaterial == null) launchMaterial = CreateMaterial(2f);
            if (border == null) border = CreateGraphic<SolarFlareGraphic>("Solar Flare Border", borderMaterial);
            if (fill == null) fill = CreateGraphic<SolarFlareGraphic>("Solar Flare Fill", fillMaterial);
            if (launch == null) launch = CreateGraphic<RawImage>("Solar Flare Launch", launchMaterial);
            return true;
        }

        private Material CreateMaterial(float layer)
        {
            var material = new Material(flareMaterial) { hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat(Layer, layer);
            return material;
        }

        private T CreateGraphic<T>(string objectName, Material material) where T : Graphic
        {
            var node = new GameObject(objectName, typeof(RectTransform));
            node.SetActive(false);
            node.transform.SetParent(layerRoot, false);
            var graphic = node.AddComponent<T>();
            graphic.material = material;
            graphic.raycastTarget = false;
            return graphic;
        }

        private void Attach(RectTransform target, CanvasGroup contentGroup, bool compact)
        {
            window = target;
            content = contentGroup;
            this.compact = compact;
            AttachGraphic(fill, 0, true);
            AttachGraphic(border, 1, false);
        }

        private void AttachGraphic(SolarFlareGraphic graphic, int sibling, bool isFill)
        {
            RectTransform rect = graphic.rectTransform;
            rect.SetParent(window, false);
            rect.pivot = window.pivot;
            ObservatoryUi.Fill(rect);
            rect.SetSiblingIndex(sibling);
            graphic.Configure(compact ? cornerRadius * .76f : cornerRadius, Spread, isFill);
            graphic.gameObject.SetActive(true);
        }

        private void Detach(Graphic graphic)
        {
            if (graphic == null || graphic.transform.parent == layerRoot) return;
            graphic.gameObject.SetActive(false);
            if (layerRoot.gameObject.activeInHierarchy) graphic.transform.SetParent(layerRoot, false);
        }

        private void SetLaunchBounds(Vector3? worldDestination)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layerRoot, ScreenOrigin, CanvasCamera, out Vector2 origin);
            Vector2 destination = worldDestination.HasValue
                ? (Vector2)layerRoot.InverseTransformPoint(worldDestination.Value) : origin;
            Vector2 margin = Vector2.one * 76f;
            Vector2 min = Vector2.Min(origin, destination) - margin;
            Vector2 size = Vector2.Max(origin, destination) + margin - min;
            RectTransform rect = launch.rectTransform;
            if (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.zero)
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            Vector2 anchored = min - layerRoot.rect.min;
            if (rect.anchoredPosition != anchored) rect.anchoredPosition = anchored;
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            launchSize = size;
            launchOrigin = origin - min;
            launchDestination = destination - min;
        }

        private void PrepareFill(float perimeter)
        {
            lastPerimeter = perimeter;
            fillRect = window.rect;
            fillOrigin = border.PointAtDistance(startFraction * perimeter);
            float farthestX = Mathf.Max(Mathf.Abs(fillRect.xMin - fillOrigin.x), Mathf.Abs(fillRect.xMax - fillOrigin.x));
            float farthestY = Mathf.Max(Mathf.Abs(fillRect.yMin - fillOrigin.y), Mathf.Abs(fillRect.yMax - fillOrigin.y));
            fullFillRadius = new Vector2(farthestX, farthestY).magnitude + Feather * 1.35f;
            lastFillRadius = -1f;
            CompleteRegions();
            if (stage == Stage.Static || stage == Stage.Flow) return;
            if (revealWindowChildren) { CollectRegions(window); return; }
            if (content == null) return;
            contentDistance = DistanceToFarCorner((RectTransform)content.transform);
            CollectRegions(content.transform);
        }

        private void CollectRegions(Transform container)
        {
            foreach (Transform child in container)
            {
                if (child is not RectTransform rect) continue;
                if (rect == fill.rectTransform || rect == border.rectTransform) continue;
                if (!rect.TryGetComponent(out CanvasGroup group) &&
                    !rect.TryGetComponent<Graphic>(out _) && !rect.TryGetComponent<Selectable>(out _))
                {
                    CollectRegions(rect);
                    continue;
                }

                // 버튼 외곽과 라벨을 한 단위로 드러내 입력과 표시 시점을 맞춘다.
                if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
                regions.Add(new RevealRegion(group, DistanceToFarCorner(rect)));
            }
        }

        private float DistanceToFarCorner(RectTransform rect)
        {
            rect.GetWorldCorners(corners);
            float farthest = 0f;
            foreach (Vector3 corner in corners)
                farthest = Mathf.Max(farthest, ((Vector2)window.InverseTransformPoint(corner) - fillOrigin).sqrMagnitude);
            return Mathf.Sqrt(farthest);
        }

        private void Update()
        {
            if (stage == Stage.Static || stage == Stage.Flow && reducedMotion)
            {
                if (window == null || !window.gameObject.activeInHierarchy) Stop();
                else if (fillRect != window.rect || lastPerimeter != border.PerimeterLength) Advance(Time.unscaledTimeAsDouble);
                return;
            }
            Advance(Time.unscaledTimeAsDouble);
        }

        internal void Advance(double now)
        {
            if (stage == Stage.Idle) return;
            if (stage == Stage.Transfer)
            {
                AdvanceTransfer(now);
                return;
            }
            if (stage == Stage.AwaitingLayout || stage == Stage.Accent)
            {
                bool accent = stage == Stage.Accent;
                float elapsed = (float)(now - requestAt);
                if (accent && elapsed >= .36f)
                {
                    Stop();
                    return;
                }
                if (!accent && !reducedMotion) SetLaunchBounds(null);
                SetLaunch(elapsed, accent ? Smooth(elapsed / .16f) : 0f,
                    accent ? 1f - Smooth(elapsed / .36f) : 0f, accent ? 0f : WaitingAnchor(elapsed));
                return;
            }
            if (window == null || !window.gameObject.activeInHierarchy)
            {
                Stop();
                return;
            }

            float progress = Mathf.Clamp01((float)(now - layoutAt) / OpenDuration);
            if (stage == Stage.Opening && progress >= 1f)
            {
                stage = Stage.Flow;
                CompleteContent();
            }
            bool opening = stage == Stage.Opening;
            bool moving = !reducedMotion && stage != Stage.Static;
            float reveal = opening ? Mathf.InverseLerp(ContactProgress, .96f, progress) : 1f;
            float boost = opening ? 1f - Smooth(Mathf.InverseLerp(.70f, 1f, progress)) : 0f;
            float perimeter = border.PerimeterLength;
            if (fillRect != window.rect || lastPerimeter != perimeter)
            {
                PrepareFill(perimeter);
            }
            lastPerimeter = perimeter;
            float start = startFraction * perimeter;
            float lap = opening ? reveal : Mathf.Repeat(Mathf.Max(0f, (float)(now - flowAt)) / Mathf.Max(.01f, flowSeconds), 1f);
            float head = start + lap * perimeter;
            float elapsedFlow = moving ? (float)(now - requestAt) : 0f;
            SetWindowFrame(border, borderMaterial, perimeter, start, head, reveal, boost, moving, elapsedFlow);
            float radius = opening ? fullFillRadius * reveal * (1.22f - .22f * reveal) : fullFillRadius;
            if (radius != lastFillRadius) SetFillFrame(radius, reveal, opening);
            if (opening) RevealContent(radius);
            else if (regions.Count > 0 || content != null && content.alpha < 1f) CompleteContent();

            if (opening)
            {
                float age = (float)(now - requestAt);
                float connection = Smooth(Mathf.InverseLerp(0f, ContactProgress, progress));
                float intensity = 1f - Smooth(Mathf.InverseLerp(ContactProgress, .70f, progress));
                if (intensity > 0f) SetLaunchBounds(window.TransformPoint(fillOrigin));
                SetLaunch(age, connection, intensity, WaitingAnchor(age) * intensity);
            }
            else if (launch.gameObject.activeSelf) launch.gameObject.SetActive(false);
        }

        private void AdvanceTransfer(double now)
        {
            if (transferSource == null || transferDestination == null ||
                !transferSource.gameObject.activeInHierarchy || !transferDestination.gameObject.activeInHierarchy)
            {
                Stop();
                return;
            }

            float age = (float)(now - requestAt);
            float travel = Mathf.Max(.01f, transferSeconds);
            if (reducedMotion || age >= travel + TransferTailSeconds)
            {
                Action arrived = transferArrival;
                Stop();
                arrived?.Invoke();
                return;
            }

            ScreenOrigin = RectTransformUtility.WorldToScreenPoint(CanvasCamera, TopCenter(transferSource));
            SetLaunchBounds(TopCenter(transferDestination));
            float intensity = 1f - Smooth((age - travel) / TransferTailSeconds);
            SetLaunch(age, Smooth(age / travel), intensity, .16f * intensity);
            if (age < travel) return;

            Action notify = transferArrival;
            transferArrival = null;
            notify?.Invoke();
        }

        private static Vector3 TopCenter(RectTransform rect) =>
            rect.TransformPoint(new Vector2(rect.rect.center.x, rect.rect.yMax));

        private void ClearTransfer()
        {
            transferSource = transferDestination = null;
            transferArrival = null;
        }

        private void RevealContent(float radius)
        {
            if (regions.Count == 0)
            {
                SetGroup(content, ContentAlpha(radius, contentDistance));
                return;
            }

            bool visible = false;
            foreach (var region in regions)
            {
                float alpha = ContentAlpha(radius, region.Distance);
                region.SetProgress(alpha);
                visible |= alpha > 0f;
            }
            SetGroup(content, visible ? 1f : 0f);
        }

        private float ContentAlpha(float radius, float distance) => Smooth((radius - distance - Feather) / (Feather * .35f));

        private void CompleteContent()
        {
            CompleteRegions();
            SetGroup(content, 1f);
        }

        private void CompleteRegions()
        {
            foreach (var region in regions) region.SetProgress(1f);
            regions.Clear();
        }

        private static void SetGroup(CanvasGroup group, float alpha) => SetGroup(group, alpha, alpha > 0f, alpha > 0f);

        private static void SetGroup(CanvasGroup group, float alpha, bool interactable, bool blocksRaycasts)
        {
            if (group == null) return;
            if (group.alpha != alpha) group.alpha = alpha;
            if (group.interactable != interactable) group.interactable = interactable;
            if (group.blocksRaycasts != blocksRaycasts) group.blocksRaycasts = blocksRaycasts;
        }

        private void SetFillFrame(float radius, float reveal, bool opening)
        {
            lastFillRadius = radius;
            WriteWave(borderMaterial, radius);
            Material renderedBorder = StencilCopy(border, borderMaterial);
            if (renderedBorder != null) WriteWave(renderedBorder, radius);
            WriteFill(fillMaterial, radius, reveal, opening);
            var rendered = StencilCopy(fill, fillMaterial);
            if (rendered != null) WriteFill(rendered, radius, reveal, opening);
        }

        private void WriteFill(Material material, float radius, float reveal, bool opening)
        {
            WriteWave(material, radius);
            material.SetFloat(Reveal, reveal);
            material.SetFloat(Opening, opening ? 1f : 0f);
            material.SetFloat(Motion, !reducedMotion && stage != Stage.Static ? 1f : 0f);
        }

        private void WriteWave(Material material, float radius)
        {
            material.SetVector(FillOrigin, fillOrigin);
            material.SetFloat(FillRadius, radius);
            material.SetFloat(FillFeather, Feather);
        }

        private void SetWindowFrame(Graphic graphic, Material owned, float perimeter, float start, float head,
            float reveal, float opening, bool moving, float elapsed)
        {
            WriteWindowFrame(owned, perimeter, start, head, reveal, opening, moving, elapsed);
            // 스텐실 Mask 아래에서는 CanvasRenderer가 원본 대신 스텐실 설정이 복제된 재질을 사용한다.
            Material rendered = StencilCopy(graphic, owned);
            if (rendered != null)
                WriteWindowFrame(rendered, perimeter, start, head, reveal, opening, moving, elapsed);
        }

        private static Material StencilCopy(Graphic graphic, Material owned)
        {
            if (graphic.canvasRenderer.materialCount == 0) return null;
            Material rendered = graphic.canvasRenderer.GetMaterial(0);
            return rendered != null && rendered != owned && rendered.shader == owned.shader ? rendered : null;
        }

        private void WriteWindowFrame(Material material, float perimeter, float start, float head, float reveal,
            float opening, bool moving, float elapsed)
        {
            material.SetFloat(Perimeter, perimeter);
            material.SetFloat(StartDistance, start);
            material.SetFloat(FlowHead, head);
            material.SetFloat(Reveal, reveal);
            material.SetFloat(Opening, opening);
            material.SetFloat(Motion, moving ? 1f : 0f);
            material.SetFloat(Elapsed, elapsed);
            material.SetFloat(Brightness, GlowBrightness);
            material.SetFloat(BranchStrength, branchStrength);
            material.SetFloat(SpreadWidth, Spread);
        }

        private void SetLaunch(float elapsed, float connection, float intensity, float anchor)
        {
            float burst = stage == Stage.Transfer ? 0f : 1f - Smooth(elapsed / .12f);
            bool visible = !reducedMotion && (burst > 0f || anchor > 0f || connection > 0f && intensity > 0f);
            if (launch.gameObject.activeSelf != visible) launch.gameObject.SetActive(visible);
            if (!visible) return;
            WriteLaunchFrame(launchMaterial, elapsed, burst, connection, intensity, anchor);
            Material rendered = StencilCopy(launch, launchMaterial);
            if (rendered != null) WriteLaunchFrame(rendered, elapsed, burst, connection, intensity, anchor);
        }

        private void WriteLaunchFrame(Material material, float elapsed, float burst, float connection, float intensity, float anchor)
        {
            material.SetVector(RectSize, launchSize);
            material.SetVector(Origin, launchOrigin);
            material.SetVector(Destination, launchDestination);
            material.SetFloat(Elapsed, elapsed);
            material.SetFloat(Burst, burst);
            material.SetFloat(Anchor, anchor);
            material.SetFloat(Connect, connection);
            material.SetFloat(BendSign, stage == Stage.Transfer && launchDestination.x < launchOrigin.x ? -1f : 1f);
            material.SetFloat(Opening, intensity);
            material.SetFloat(Brightness, GlowBrightness);
        }

        private static float WaitingAnchor(float age) => .24f + .40f * (1f - Smooth(age / .12f));

        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        private void OnDisable()
        {
            stage = Stage.Idle;
            ClearTransfer();
            if (launch != null) launch.gameObject.SetActive(false);
            if (border != null) border.gameObject.SetActive(false);
            if (fill != null) fill.gameObject.SetActive(false);
            CompleteContent();
            window = null;
            content = null;
        }

        private void OnDestroy()
        {
            if (border != null && border.transform.parent != layerRoot) Release(border.gameObject);
            if (fill != null && fill.transform.parent != layerRoot) Release(fill.gameObject);
            Release(borderMaterial);
            Release(fillMaterial);
            Release(launchMaterial);
            Release(titleMaterial);
        }

        private static void Release(UnityEngine.Object owned)
        {
            if (owned == null) return;
            if (Application.isPlaying) Destroy(owned);
            else DestroyImmediate(owned);
        }
    }
}
