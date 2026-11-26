using ElementalLegion.Shared.Data;
using UnityEngine;

namespace ElementalLegion.Client.Camera
{
    /// <summary>군단을 따라가거나 플레이어가 살펴보는 전장 위치를 비춘다.</summary>
    public sealed class LegionCamera : MonoBehaviour
    {
        private const float OpeningApproachStart = 6f;
        private const float OpeningOverviewReady = 9.6f;
        private static readonly Vector3 OpeningViewDirection = new Vector3(0, .89f, -.456f).normalized;

        [SerializeField, Tooltip("따라갈 실제 카메라 참조입니다.")] private UnityEngine.Camera view;
        [SerializeField, Tooltip("원근 투영과 실제 카메라 이동으로 확대합니다. 화각은 Camera 컴포넌트에서 설정합니다.")]
        private bool usePerspective;
        [SerializeField, Min(1), Tooltip("군단 위 카메라 높이(m)입니다. 원근 모드에서는 뒤쪽 거리와 함께 각도를 정합니다.")] private float height = 48;
        [SerializeField, Min(0), Tooltip("군단 뒤쪽 카메라 거리(m)입니다. 원근 모드에서는 높이와 함께 각도를 정합니다.")] private float backward = 25;
        [SerializeField, Min(1), Tooltip("군단 중심을 지나는 화면의 최대 반높이(m)입니다. 서버 시야에 맞춰 더 낮아질 수 있습니다.")] private float viewSize = 30;
        [SerializeField, Min(1), Tooltip("군단 중심을 지나는 화면의 최소 반높이(m)입니다.")] private float minimumViewSize = 10;
        [SerializeField, Range(.05f, .5f), Tooltip("마우스 휠 한 단계의 배율 변화입니다.")] private float zoomStep = .2f;
        [SerializeField, Min(0.01f), Tooltip("카메라가 중심을 따라가는 시간(초)입니다.")] private float followSeconds = 0.12f;
        [SerializeField, Min(1), Tooltip("커서로 카메라를 움직일 수 있는 화면 가장자리 폭(px)입니다.")] private float edgeScrollWidth = 24;
        [SerializeField, Min(1), Tooltip("화면 가장자리에서 카메라가 이동하는 속도(m/s)입니다.")] private float edgeScrollSpeed = 180;
        private Vector3 target, confirmed, placedOffset;
        private Vector3? inspectionCenter;
        private Vector2 visionHalfSize;
        private float visionPadding, mapSize;
        private float requestedViewSize;
        private bool initialized;
        private bool waitForEdgeExit;
        [Header("경기 시작 카메라")]
        [SerializeField, Tooltip("빅뱅 원점을 바라보는 공통 카메라의 시작·최종 거리(m)입니다.")]
        private Vector2 openingDistance = new(840, 1210);
        [SerializeField, Tooltip("공통 카메라의 시작·최종 수직 화각입니다.")]
        private Vector2 openingFieldOfView = new(48, 55);
        [SerializeField, Min(1), Tooltip("개인 원시핵을 가까이서 볼 때의 화면 반높이(m)입니다.")]
        private float nucleusViewSize = 11;
        [SerializeField, Tooltip("빅뱅 이후 카메라가 물러나는 속도입니다.")]
        private AnimationCurve openingRetreat = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Range(.6f, 1.75f), Tooltip("공통 우주 구도에서 자기 원시핵으로 이동하는 데 걸리는 시간(초)입니다.")]
        private float openingApproachSeconds = 1.55f;
        [SerializeField, Range(.5f, 1), Tooltip("이동 구간에서 카메라 시선이 원시핵을 향하기까지의 비율입니다.")]
        private float openingLookFraction = .72f;
        [SerializeField, Tooltip("개인 원시핵에서 전장 추종 구도로 이어지는 속도입니다.")]
        private AnimationCurve openingHandoff = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Min(.1f), Tooltip("배치가 끝난 뒤 조작과 동시에 현재 선택 분대를 향해 카메라가 이동하는 시간(초)입니다.")]
        private float openingFollowSeconds = .75f;
        private bool opening;
        private Pose beforeOpening;
        private float gameplayFov, gameplayOrthoSize;
        private Vector3 formationCenter;
        private float formationSize, followBlendAt = -1;
        private bool showingFormation;
        internal UnityEngine.Camera View => view;
        internal float OpeningApproachEnd => OpeningApproachStart + Mathf.Clamp(openingApproachSeconds, .6f, 1.75f);
        internal float OpeningApproachProgress(float seconds) => Mathf.InverseLerp(OpeningApproachStart, OpeningApproachEnd, seconds);

        internal void ConfigureVision(GameRules rules)
        {
            visionHalfSize = new Vector2(rules.CameraVisionHalfSize.X, rules.CameraVisionHalfSize.Y);
            visionPadding = rules.CameraVisionPadding;
            mapSize = rules.MapSize;
        }

        public void Follow(System.Numerics.Vector2 position, System.Numerics.Vector2 confirmedPosition)
        {
            target = new Vector3(position.X, 0, position.Y);
            confirmed = new Vector3(confirmedPosition.X, 0, confirmedPosition.Y);
            if (!initialized) { initialized = true; if (!opening) Place(target); }
        }

        internal void SnapFollow(System.Numerics.Vector2 position, System.Numerics.Vector2 confirmedPosition)
        {
            followBlendAt = -1;
            waitForEdgeExit = initialized;
            inspectionCenter = null;
            Follow(position, confirmedPosition);
            if (!opening) Place(ClampToVision(target));
        }

        public void ResetFollow()
        {
            followBlendAt = -1;
            initialized = false;
            requestedViewSize = 0;
            inspectionCenter = null;
            waitForEdgeExit = false;
        }

        internal void Inspect(System.Numerics.Vector2 position)
        {
            if (!initialized || !float.IsFinite(position.X) || !float.IsFinite(position.Y)) return;
            followBlendAt = -1;
            var center = ClampToMap(new Vector3(position.X, 0, position.Y));
            inspectionCenter = center;
            Place(center);
        }

        internal void CenterOnLegion()
        {
            followBlendAt = -1;
            waitForEdgeExit = initialized;
            if (!inspectionCenter.HasValue) return;
            inspectionCenter = null;
            Place(ClampToVision(target));
        }

        internal void ScrollAtEdge(Vector2 pointer, bool overUi, float seconds)
        {
            if (!initialized) return;
            Rect viewport = view.pixelRect;
            Vector2 direction = Vector2.zero;
            if (viewport.Contains(pointer))
            {
                float width = Mathf.Min(edgeScrollWidth, Mathf.Min(viewport.width, viewport.height) * .5f);
                direction.x = EdgeDirection(pointer.x, viewport.xMin, viewport.xMax, width);
                direction.y = EdgeDirection(pointer.y, viewport.yMin, viewport.yMax, width);
            }
            if (direction == Vector2.zero)
            {
                waitForEdgeExit = false;
                return;
            }
            if (overUi || waitForEdgeExit || seconds <= 0) return;
            followBlendAt = -1;

            // 미니맵으로 화면을 옮길 때와 같은 보기 위치를 사용해 커서를 떼도 그 위치를 유지한다.
            Vector2 movement = direction.normalized * (edgeScrollSpeed * seconds);
            Vector3 center = inspectionCenter ?? (transform.position - placedOffset);
            inspectionCenter = ClampToMap(center + new Vector3(movement.x, 0, movement.y));
        }

        private static int EdgeDirection(float position, float lower, float upper, float width)
        {
            if (position < lower + width) return -1;
            return position >= upper - width ? 1 : 0;
        }

        private Vector3 ClampToMap(Vector3 center) =>
            new Vector3(Mathf.Clamp(center.x, 0, mapSize), 0, Mathf.Clamp(center.z, 0, mapSize));

        internal void ZoomByWheel(float scroll)
        {
            if (!initialized || scroll == 0 || !float.IsFinite(scroll)) return;
            followBlendAt = -1;
            float maximum = MaximumViewSize();
            float minimum = Mathf.Min(minimumViewSize, maximum);
            float current = requestedViewSize > 0 ? Mathf.Clamp(requestedViewSize, minimum, maximum) : maximum;
            float step = 1 + zoomStep;
            float next = Mathf.Clamp(scroll > 0 ? current / step : current * step, minimum, maximum);
            requestedViewSize = next < maximum ? next : 0;
            if (usePerspective) Place(transform.position - placedOffset, next);
            else view.orthographicSize = next;
        }

        private void Awake()
        {
            if (view == null) { Debug.LogError("LegionCamera.view 참조가 없습니다.", this); enabled = false; return; }
            view.orthographic = !usePerspective;
            view.orthographicSize = viewSize;
            // 원근 화면의 위쪽 끝도 이동 기준면과 만나도록 화각을 내려다보는 각도 안에 둔다.
            if (usePerspective) view.fieldOfView = Mathf.Min(view.fieldOfView, Mathf.Atan2(height, backward) * Mathf.Rad2Deg);
        }

        private void LateUpdate()
        {
            if (!initialized || opening) return;
            if (followBlendAt >= 0)
            {
                float progress = Mathf.Clamp01((Time.unscaledTime - followBlendAt) / Mathf.Max(.1f, openingFollowSeconds));
                float blend = Mathf.SmoothStep(0, 1, progress);
                Place(Vector3.Lerp(formationCenter, ClampToVision(target), blend), Mathf.Lerp(formationSize, MaximumViewSize(), blend));
                if (progress >= 1) followBlendAt = -1;
                return;
            }
            Vector3 center = inspectionCenter ?? ClampToVision(
                Vector3.Lerp(transform.position - placedOffset, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime / followSeconds)));
            Place(center);
        }

        internal void FrameOpening(Vector3 origin, Vector3 nucleus, Bounds formation, System.Numerics.Vector2 playCenter,
            float seconds, float unitStart)
        {
            if (!opening)
            {
                beforeOpening = new Pose(transform.position, transform.rotation);
                gameplayFov = view.fieldOfView;
                gameplayOrthoSize = view.orthographicSize;
                followBlendAt = -1;
                opening = true;
            }
            float retreat = openingRetreat.Evaluate(Mathf.InverseLerp(.7f, OpeningApproachStart, seconds));
            Vector3 wideOffset = OpeningViewDirection * Mathf.Lerp(openingDistance.x, openingDistance.y, retreat);
            float wideFov = Mathf.Lerp(openingFieldOfView.x, openingFieldOfView.y, retreat);
            Quaternion wideRotation = Quaternion.LookRotation(-OpeningViewDirection, Vector3.up);
            if (seconds < OpeningApproachStart)
            {
                showingFormation = false;
                view.orthographic = false;
                view.fieldOfView = wideFov;
                transform.SetPositionAndRotation(origin + wideOffset, wideRotation);
                return;
            }
            view.fieldOfView = gameplayFov;
            view.orthographic = !usePerspective;
            Follow(playCenter, playCenter);
            float maximum = MaximumViewSize();
            float closeSize = Mathf.Min(nucleusViewSize, maximum);
            float travel = OpeningApproachProgress(seconds);
            if (travel < 1)
            {
                Vector3 closeOffset = PlacementOffset(closeSize);
                float closeFov = usePerspective ? gameplayFov : 2 * Mathf.Atan(closeSize / closeOffset.magnitude) * Mathf.Rad2Deg;
                float approach = Mathf.SmoothStep(0, 1, travel);
                Vector3 widePosition = origin + wideOffset;
                Vector3 closePosition = nucleus + closeOffset;
                // 기지 위쪽을 거쳐 고도를 서서히 낮춘 뒤 원시핵의 위치를 바라본다.
                Vector3 overhead = new Vector3(closePosition.x, widePosition.y, closePosition.z);
                Vector3 position = Vector3.Lerp(Vector3.Lerp(widePosition, overhead, approach),
                    Vector3.Lerp(overhead, closePosition, approach), approach);
                Vector3 towardNucleus = nucleus - position;
                Quaternion nucleusRotation = Quaternion.LookRotation(
                    towardNucleus.sqrMagnitude > .0001f ? towardNucleus : -closeOffset, Vector3.up);
                float look = Mathf.SmoothStep(0, 1, travel / Mathf.Clamp(openingLookFraction, .5f, 1));
                view.orthographic = false;
                view.fieldOfView = Mathf.Lerp(wideFov, closeFov, approach);
                transform.SetPositionAndRotation(position, Quaternion.Slerp(wideRotation, nucleusRotation, look));
                return;
            }

            showingFormation = seconds >= unitStart;
            float blend = showingFormation ? openingHandoff.Evaluate(Mathf.InverseLerp(unitStart, OpeningOverviewReady, seconds)) : 0f;
            Vector3 overview = formation.center;
            // 내려다보는 원근 카메라는 화면 위쪽이 더 넓다. 가까운 원시핵을 아래 프레임 안에 남긴다.
            if (usePerspective) overview.z -= formation.extents.z * (backward / height) * PerspectiveSlope();
            formationCenter = Vector3.Lerp(nucleus, overview, blend);
            formationSize = Mathf.Lerp(closeSize, maximum, blend);
            Place(formationCenter, formationSize);
        }

        internal void EndOpening()
        {
            if (!opening) return;
            opening = false;
            view.orthographic = !usePerspective;
            view.fieldOfView = gameplayFov;
            view.orthographicSize = gameplayOrthoSize;
            if (initialized && showingFormation)
            {
                Place(formationCenter, formationSize);
                followBlendAt = Time.unscaledTime;
            }
            else if (initialized) Place(inspectionCenter ?? ClampToVision(target));
            else transform.SetPositionAndRotation(beforeOpening.position, beforeOpening.rotation);
            showingFormation = false;
        }

        private Vector3 ClampToVision(Vector3 center)
        {
            // 군단 추종 중의 화면 여유 폭은 서버가 확정한 중심을 기준으로 유지한다.
            float followLimit = visionPadding * 0.5f;
            center.x = Mathf.Clamp(center.x, confirmed.x - followLimit, confirmed.x + followLimit);
            center.z = Mathf.Clamp(center.z, confirmed.z - followLimit, confirmed.z + followLimit);
            return center;
        }

        private void Place(Vector3 center)
        {
            float maximum = MaximumViewSize();
            float size = requestedViewSize > 0 ? Mathf.Clamp(requestedViewSize, Mathf.Min(minimumViewSize, maximum), maximum) : maximum;
            Place(center, size);
        }

        private void Place(Vector3 center, float size)
        {
            placedOffset = PlacementOffset(size);
            if (!usePerspective && view.orthographicSize != size) view.orthographicSize = size;
            transform.SetPositionAndRotation(center + placedOffset, Quaternion.LookRotation(-placedOffset, Vector3.up));
        }

        private Vector3 PlacementOffset(float size)
        {
            Vector3 offset = new Vector3(0, height, -backward);
            return usePerspective ? offset.normalized * (size / PerspectiveSlope()) : offset;
        }

        private float PerspectiveSlope() => Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);

        private float MaximumViewSize()
        {
            // 화면 위쪽 모서리는 사선으로 더 멀리 보인다. 그 지점의 폭과 깊이를 서버 시야에 맞춘다.
            float cornerHeight = usePerspective ? height - backward * PerspectiveSlope() : height;
            float depthLimit = (visionHalfSize.y - visionPadding) * cornerHeight / Mathf.Sqrt(height * height + backward * backward);
            float widthLimit = (visionHalfSize.x - visionPadding) * (cornerHeight / height) / view.aspect;
            return Mathf.Max(.1f, Mathf.Min(viewSize, Mathf.Min(depthLimit, widthLimit)));
        }

        private void OnValidate()
        {
            height = Mathf.Max(1, height);
            backward = Mathf.Max(0, backward);
            viewSize = Mathf.Max(1, viewSize);
            minimumViewSize = Mathf.Clamp(minimumViewSize, 1, viewSize);
            zoomStep = Mathf.Clamp(zoomStep, .05f, .5f);
            followSeconds = Mathf.Max(.01f, followSeconds);
            edgeScrollWidth = Mathf.Max(1, edgeScrollWidth);
            edgeScrollSpeed = Mathf.Max(1, edgeScrollSpeed);
        }
    }
}
