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
        [SerializeField, Min(1), Tooltip("군단 중심을 지나는 화면의 최소 반높이(m)입니다.")] private float minimumViewSize = 5f;
        [SerializeField, Range(15f, 80f), Tooltip("최대 확대에서 지면을 내려다보는 각도(도)입니다. 서버 시야가 좁을 때는 더 높은 각도를 사용합니다.")]
        private float closeZoomPitch = 34f;
        [SerializeField, Range(.05f, .5f), Tooltip("마우스 휠 한 단계의 배율 변화입니다.")] private float zoomStep = .2f;
        [SerializeField, Min(0.01f), Tooltip("카메라가 중심을 따라가는 시간(초)입니다.")] private float followSeconds = 0.12f;
        [SerializeField, Min(1), Tooltip("커서로 카메라를 움직일 수 있는 화면 가장자리 폭(px)입니다.")] private float edgeScrollWidth = 24;
        [SerializeField, Min(1), Tooltip("화면 가장자리에서 카메라가 이동하는 속도(m/s)입니다.")] private float edgeScrollSpeed = 180;
        [SerializeField, Range(0f, .5f), Tooltip("맵 끝에서 화면 가장자리부터 맵 밖이 보여도 되는 비율입니다. 0이면 화면 가운데 줄의 끝까지 맵 안에 둡니다.")]
        private float mapEdgeOverscan = .12f;
        [SerializeField, Range(0f, .5f), Tooltip("미니맵에서 고른 위치를 화면이 따라가는 시간 상수(초)입니다. 이 시간에 남은 거리의 약 63%를 옮깁니다. 0이면 즉시 이동합니다.")]
        private float minimapFollowSeconds = .1f;
        private Vector3 target, confirmed, placedOffset;
        private Vector3? inspectionCenter;
        // inspectionCenter가 있을 때만 유효한 목표점. 미니맵과 가장자리 스크롤이 함께 사용한다.
        private Vector3 inspectionGoal;
        private Vector2 visionHalfSize;
        private float visionPadding, mapSize;
        private float requestedViewSize;
        private float zoomTilt, wideFieldOfView;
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
        /// <summary>설정 화면에서 고른 가장자리 스크롤 속도 배율. 0은 끔.</summary>
        internal float EdgeScrollScale { get; set; } = 1;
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
            zoomTilt = 0;
            inspectionCenter = null;
            waitForEdgeExit = false;
        }

        internal void Inspect(System.Numerics.Vector2 position)
        {
            if (!initialized || !float.IsFinite(position.X) || !float.IsFinite(position.Y)) return;
            followBlendAt = -1;
            // 목표점만 바꾸고 화면은 UpdateCamera에서 따라간다.
            inspectionCenter ??= transform.position - placedOffset;
            inspectionGoal = ClampToMap(new Vector3(position.X, 0, position.Y));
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
            if (overUi || waitForEdgeExit || seconds <= 0 || EdgeScrollScale <= 0) return;
            followBlendAt = -1;

            // 미니맵으로 화면을 옮길 때와 같은 보기 위치를 사용해 커서를 떼도 그 위치를 유지한다.
            Vector2 movement = direction.normalized * (edgeScrollSpeed * EdgeScrollScale * seconds);
            // 화면과 목표점을 같은 만큼 옮긴다. 가장자리 이동은 지연 없이 반응하고, 진행 중인 미니맵 이동도 이어진다.
            var step = new Vector3(movement.x, 0, movement.y);
            Vector3 center = inspectionCenter ?? (transform.position - placedOffset);
            inspectionGoal = ClampToMap((inspectionCenter.HasValue ? inspectionGoal : center) + step);
            inspectionCenter = ClampToMap(center + step);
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
            Place(transform.position - placedOffset, next, zoomTilt);
        }

        private void Awake()
        {
            if (view == null) { Debug.LogError("LegionCamera.view 참조가 없습니다.", this); enabled = false; return; }
            view.orthographic = !usePerspective;
            view.orthographicSize = viewSize;
            // 원근 화면의 위쪽 끝도 이동 기준면과 만나도록 화각을 내려다보는 각도 안에 둔다.
            if (usePerspective) view.fieldOfView = Mathf.Min(view.fieldOfView, Mathf.Atan2(height, backward) * Mathf.Rad2Deg);
            wideFieldOfView = view.fieldOfView;
        }

        private void LateUpdate() => UpdateCamera(Time.unscaledDeltaTime);

        internal void UpdateCamera(float deltaTime)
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
            float maximum = MaximumViewSize(out float verticalMaximum);
            float minimum = Mathf.Min(minimumViewSize, maximum);
            float size = requestedViewSize > 0 ? Mathf.Clamp(requestedViewSize, minimum, maximum) : maximum;
            // 초광폭 화면에서는 허용 확대 폭이 휠 한 칸보다 작다. 가로 제한으로 줄어든 거리에 비례해서만 기울인다.
            float tiltRange = Mathf.Max(verticalMaximum - minimum, minimum * zoomStep);
            float targetTilt = Mathf.SmoothStep(0f, 1f, (maximum - size) / tiltRange);
            float response = 1f - Mathf.Exp(-deltaTime / followSeconds);
            zoomTilt = Mathf.Lerp(zoomTilt, targetTilt, response);
            if (Mathf.Abs(zoomTilt - targetTilt) < .0001f) zoomTilt = targetTilt;
            Vector3 center;
            if (inspectionCenter.HasValue)
            {
                float glide = minimapFollowSeconds > 0 ? 1f - Mathf.Exp(-deltaTime / minimapFollowSeconds) : 1f;
                center = Vector3.Lerp(inspectionCenter.Value, inspectionGoal, glide);
                if ((center - inspectionGoal).sqrMagnitude < .0001f) center = inspectionGoal;
                inspectionCenter = center;
            }
            else center = ClampToVision(Vector3.Lerp(transform.position - placedOffset, target, response));
            Place(center, size, zoomTilt);
        }

        internal void FrameOpening(Vector3 origin, Vector3 nucleus, Bounds formation, System.Numerics.Vector2 playCenter,
            float seconds, float unitStart)
        {
            if (!opening)
            {
                beforeOpening = new Pose(transform.position, transform.rotation);
                gameplayFov = WideFieldOfView;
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
            Place(center, size, zoomTilt);
        }

        private void Place(Vector3 center, float size, float tilt = 0)
        {
            if (wideFieldOfView <= 0f) wideFieldOfView = view.fieldOfView;
            if (tilt <= 0f && usePerspective && view.fieldOfView != wideFieldOfView) view.fieldOfView = wideFieldOfView;
            placedOffset = tilt > 0f ? ZoomOffset(size, tilt) : PlacementOffset(size);
            if (!usePerspective && view.orthographicSize != size) view.orthographicSize = size;
            transform.SetPositionAndRotation(center + placedOffset, Quaternion.LookRotation(-placedOffset, Vector3.up));
            if (opening || mapSize <= 0f) return;
            Vector3 goal = inspectionGoal;
            Vector3 shift = KeepViewInsideMap(center, ref goal);
            // 맵 끝 밖을 가리키는 목표점이 남으면 반대로 움직일 때 멈춘 구간이 생긴다.
            inspectionGoal = goal;
            if (shift == Vector3.zero) return;
            transform.position += shift;
            // 미니맵·가장자리 이동의 기준점도 함께 옮겨 반대로 이동할 때 멈춘 구간이 생기지 않게 한다.
            if (inspectionCenter == center) inspectionCenter = center + shift;
        }

        /// <summary>
        /// 화면 위·아래·좌·우 가운데 줄에서 <see cref="mapEdgeOverscan"/>만큼 안쪽 지점이 맵 안에 들도록 카메라를 평행 이동할 거리를 구한다.
        /// 회전과 확대는 유지하므로 맵 끝에서는 군단이 화면 중심에서 조금 벗어난다.
        /// 같은 범위를 목표점 <paramref name="goal"/>에도 적용한다.
        /// </summary>
        private Vector3 KeepViewInsideMap(Vector3 center, ref Vector3 goal)
        {
            float edge = Mathf.Clamp(mapEdgeOverscan, 0f, .5f);
            if (!GroundOffset(new Vector2(.5f, edge), center, out Vector3 bottom)
                || !GroundOffset(new Vector2(.5f, 1f - edge), center, out Vector3 top)
                || !GroundOffset(new Vector2(edge, .5f), center, out Vector3 left)
                || !GroundOffset(new Vector2(1f - edge, .5f), center, out Vector3 right))
                return Vector3.zero;
            goal = new Vector3(ClampSpan(goal.x, left.x, right.x), 0f, ClampSpan(goal.z, bottom.z, top.z));
            float x = ClampSpan(center.x, left.x, right.x), z = ClampSpan(center.z, bottom.z, top.z);
            return new Vector3(x - center.x, 0f, z - center.z);
        }

        private bool GroundOffset(Vector2 viewport, Vector3 center, out Vector3 offset)
        {
            Ray ray = view.ViewportPointToRay(viewport);
            bool hit = new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance);
            offset = hit ? ray.GetPoint(distance) - center : Vector3.zero;
            return hit;
        }

        // 화면이 맵보다 넓으면 맵 가운데에 둔다.
        private float ClampSpan(float value, float low, float high)
        {
            float min = -low, max = mapSize - high;
            return min <= max ? Mathf.Clamp(value, min, max) : (min + max) * .5f;
        }

        private Vector3 PlacementOffset(float size)
        {
            Vector3 offset = new Vector3(0, height, -backward);
            return usePerspective ? offset.normalized * (size / PerspectiveSlope()) : offset;
        }

        private float PerspectiveSlope() => Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);

        private float WideFieldOfView => wideFieldOfView > 0f ? wideFieldOfView : view.fieldOfView;

        private Vector3 ZoomOffset(float size, float tilt)
        {
            float widePitch = Mathf.Atan2(height, backward);
            float pitch = Mathf.Lerp(widePitch, Mathf.Min(widePitch, closeZoomPitch * Mathf.Deg2Rad), tilt);
            float depth = Mathf.Max(.1f, visionHalfSize.y - visionPadding);
            float width = Mathf.Max(.1f, visionHalfSize.x - visionPadding);
            float distance = Mathf.Sqrt(height * height + backward * backward);
            // 위쪽 두 모서리의 지면 교점은 화면 중심보다 멀다. 빠르게 축소할 때도 서버 시야를 넘지 않게 한다.
            float widest = WideFieldOfView * Mathf.Deg2Rad;
            float minSlope = usePerspective ? Mathf.Tan(widest * .25f) : 0f;
            float depthPitch = Mathf.Atan(minSlope) + Mathf.Asin(Mathf.Clamp01(size / (depth * Mathf.Sqrt(1f + minSlope * minSlope))));
            float widthMargin = Mathf.Max(0f, 1f - size * view.aspect / width);
            float widthPitch = usePerspective ? Mathf.Atan2(minSlope, widthMargin) : 0f;
            pitch = Mathf.Min(widePitch, Mathf.Max(pitch, Mathf.Max(depthPitch, widthPitch)));

            float sin = Mathf.Sin(pitch), cos = Mathf.Cos(pitch);
            if (usePerspective)
            {
                // 중심의 확대 배율은 유지하고, 낮은 각도에서 위쪽 모서리가 시야 밖으로 나갈 때만 화각을 좁힌다.
                float maxSlope = Mathf.Min(sin - size / depth, sin * widthMargin) / Mathf.Max(.0001f, cos);
                float slope = Mathf.Clamp(maxSlope, minSlope, Mathf.Tan(widest * .5f));
                float fov = 2f * Mathf.Atan(slope) * Mathf.Rad2Deg;
                if (!Mathf.Approximately(view.fieldOfView, fov)) view.fieldOfView = fov;
                distance = size / slope;
            }
            return new Vector3(0f, sin * distance, -cos * distance);
        }

        private float MaximumViewSize() => MaximumViewSize(out _);

        private float MaximumViewSize(out float verticalMaximum)
        {
            // 화면 위쪽 모서리는 사선으로 더 멀리 보인다. 그 지점의 폭과 깊이를 서버 시야에 맞춘다.
            float cornerHeight = usePerspective ? height - backward * Mathf.Tan(WideFieldOfView * .5f * Mathf.Deg2Rad) : height;
            float depthLimit = (visionHalfSize.y - visionPadding) * cornerHeight / Mathf.Sqrt(height * height + backward * backward);
            float widthLimit = (visionHalfSize.x - visionPadding) * (cornerHeight / height) / view.aspect;
            verticalMaximum = Mathf.Max(.1f, Mathf.Min(viewSize, depthLimit));
            return Mathf.Max(.1f, Mathf.Min(verticalMaximum, widthLimit));
        }

        private void OnValidate()
        {
            height = Mathf.Max(1, height);
            backward = Mathf.Max(0, backward);
            viewSize = Mathf.Max(1, viewSize);
            minimumViewSize = Mathf.Clamp(minimumViewSize, 1, viewSize);
            closeZoomPitch = Mathf.Clamp(closeZoomPitch, 15f, 80f);
            zoomStep = Mathf.Clamp(zoomStep, .05f, .5f);
            followSeconds = Mathf.Max(.01f, followSeconds);
            minimapFollowSeconds = Mathf.Max(0, minimapFollowSeconds);
            edgeScrollWidth = Mathf.Max(1, edgeScrollWidth);
            edgeScrollSpeed = Mathf.Max(1, edgeScrollSpeed);
        }
    }
}
