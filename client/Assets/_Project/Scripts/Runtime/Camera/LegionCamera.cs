using ElementalLegion.Shared.Data;
using UnityEngine;

namespace ElementalLegion.Client.Camera
{
    /// <summary>군단을 따라가거나 플레이어가 살펴보는 전장 위치를 비춘다.</summary>
    public sealed class LegionCamera : MonoBehaviour
    {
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
        internal UnityEngine.Camera View => view;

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
            if (!initialized) { initialized = true; Place(target); }
        }

        internal void SnapFollow(System.Numerics.Vector2 position, System.Numerics.Vector2 confirmedPosition)
        {
            waitForEdgeExit = initialized;
            inspectionCenter = null;
            Follow(position, confirmedPosition);
            Place(ClampToVision(target));
        }

        public void ResetFollow()
        {
            initialized = false;
            requestedViewSize = 0;
            inspectionCenter = null;
            waitForEdgeExit = false;
        }

        internal void Inspect(System.Numerics.Vector2 position)
        {
            if (!initialized || !float.IsFinite(position.X) || !float.IsFinite(position.Y)) return;
            var center = ClampToMap(new Vector3(position.X, 0, position.Y));
            inspectionCenter = center;
            Place(center);
        }

        internal void CenterOnLegion()
        {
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
            if (!initialized) return;
            Vector3 center = inspectionCenter ?? ClampToVision(
                Vector3.Lerp(transform.position - placedOffset, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime / followSeconds)));
            Place(center);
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
            Vector3 offset = new Vector3(0, height, -backward);
            placedOffset = usePerspective ? offset.normalized * (size / PerspectiveSlope()) : offset;
            if (!usePerspective && view.orthographicSize != size) view.orthographicSize = size;
            transform.SetPositionAndRotation(center + placedOffset, Quaternion.LookRotation(-offset, Vector3.up));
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
