using UnityEngine;
using UnityEngine.InputSystem;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.Legion
{
    /// <summary>별밭·빅뱅·성운의 월드 배치를 설정하고 미리보기 카메라 조작을 제공한다.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(WorldCamera))]
    public sealed class MapTestSpacePreview : MonoBehaviour
    {
        [SerializeField, Tooltip("별밭, 빅뱅, 성운을 합성하는 재질입니다.")]
        private Material spaceMaterial;

        [Header("성운")]
        [SerializeField, Tooltip("성운 구의 월드 중심입니다. XZ는 맵과 빅뱅의 기준점으로도 사용합니다.")]
        private Vector3 sphereCenter = new(840, -320, 840);
        [SerializeField, Tooltip("서버에서 받은 전장 크기의 절반을 성운과 빅뱅의 XZ 중심으로 사용합니다.")]
        private bool centerOnWorld;
        [SerializeField, Min(1), Tooltip("성운 구의 반지름(m)입니다. 밀도는 경계에 다가갈수록 줄어듭니다.")]
        private float sphereRadius = 1320;
        [SerializeField, Range(8, 48), Tooltip("광선이 성운을 통과할 때의 표본 수입니다.")]
        private int fogSteps = 24;

        [Header("빅뱅과 별밭")]
        [SerializeField, Tooltip("전장 중심에서 빅뱅까지 월드 XZ 방향의 거리(m)입니다. 카메라가 이동해도 변하지 않습니다.")]
        private Vector2 burstOffset;
        [SerializeField, Min(1), Tooltip("원소의 이동 높이(월드 Y=0)에서 빅뱅까지 아래로 잰 거리(m)입니다.")]
        private float burstDepth = 850;
        [SerializeField, Min(1), Tooltip("빅뱅 텍스처가 덮는 가로·세로 거리의 절반(m)입니다.")]
        private float burstExtent = 470;
        [SerializeField, Range(0, 1), Tooltip("직교 카메라에서 빅뱅이 카메라 이동을 따라가는 비율입니다.")]
        private float burstFollow = .36f;
        [SerializeField, Min(1), Tooltip("원소의 이동 높이에서 별밭까지 아래로 잰 거리(m)입니다.")]
        private float starDepth = 4400;
        [SerializeField, Min(1), Tooltip("별밭 텍스처가 한 번 반복되는 월드 거리(m)입니다.")]
        private float starTileSize = 6600;
        [SerializeField, Range(0, 1), Tooltip("직교 카메라에서 별밭이 카메라 이동을 따라가는 비율입니다. 빅뱅의 비율 이상을 적용합니다.")]
        private float starFollow = .9f;

        [Header("프리뷰 조작")]
        [SerializeField, Tooltip("카메라를 직접 움직이는 우주 둘러보기 입력을 켭니다. 전투 카메라에서는 꺼 둡니다.")]
        private bool controlCamera = true;
        [SerializeField, Min(1), Tooltip("확대했을 때 화면 중심의 이동 기준면에서 보이는 높이의 절반(m)입니다.")]
        private float minimumViewSize = 270;
        [SerializeField, Min(1), Tooltip("축소했을 때 화면 중심의 이동 기준면에서 보이는 높이의 절반(m)입니다.")]
        private float maximumViewSize = 1600;
        [SerializeField, Range(.02f, .5f), Tooltip("마우스 휠을 한 칸 돌릴 때의 확대·축소량입니다.")]
        private float zoomStep = .14f;
        [SerializeField, Min(.05f), Tooltip("WASD와 방향키로 초당 이동할 화면 높이의 비율입니다.")]
        private float keyboardPanSpeed = .42f;

        [Header("자동 카메라")]
        [SerializeField, Tooltip("Play를 시작하면 카메라가 자동으로 전장을 둘러봅니다. Space로 끄거나 켭니다.")]
        private bool automaticTourOnPlay = true;
        [SerializeField, Min(2), Tooltip("자동 카메라가 한 바퀴를 도는 데 걸리는 시간(초)입니다.")]
        private float tourDuration = 16;
        [SerializeField, Min(0), Tooltip("자동 카메라가 좌우로 이동하는 최대 거리(m)입니다.")]
        private float tourDistance = 510;
        [SerializeField, Range(.25f, 1), Tooltip("자동 카메라가 가장 가까이 들어갈 때의 시야 높이 비율입니다.")]
        private float tourClosestView = .66f;

        private static readonly Plane MovementPlane = new(Vector3.up, Vector3.zero);
        private WorldCamera view;
        private Vector3 initialPosition;
        private float initialViewSize;
        private float animationStart;
        private bool touring;
        private bool hasTourOrigin;
        private Vector3 tourOrigin;
        private float tourOriginSize;
        private float tourElapsed;
        private float worldSize;

        internal Material SpaceMaterial => spaceMaterial;
        internal float AnimationSeconds => Application.isPlaying ? Time.unscaledTime - animationStart : 0;

        internal void ConfigureWorldSize(float size)
        {
            if (float.IsFinite(size) && size > 0)
                worldSize = size;
        }

        internal readonly struct Frame
        {
            internal readonly Vector4 Sphere, Stars, Burst;
            internal readonly int FogSteps;
            internal readonly float WorldSize;

            internal Frame(Vector4 sphere, Vector4 stars, Vector4 burst, int fogSteps, float worldSize)
            {
                Sphere = sphere;
                Stars = stars;
                Burst = burst;
                FogSteps = fogSteps;
                WorldSize = worldSize;
            }
        }

        private void Awake()
        {
            animationStart = Time.unscaledTime;
            if (spaceMaterial == null)
                Debug.LogError("우주 배경의 Space Material을 연결하세요.", this);
            if (!controlCamera) return;

            view = GetComponent<WorldCamera>();
            initialPosition = transform.position;
            initialViewSize = ReadViewSize(view);
            if (automaticTourOnPlay) BeginTour();
        }

        private void Update()
        {
            if (!controlCamera) return;
            var keyboard = Keyboard.current;
            if (keyboard?.homeKey.wasPressedThisFrame == true)
            {
                TakeManualControl();
                transform.position = initialPosition;
                if (view.orthographic) view.orthographicSize = initialViewSize;
                return;
            }

            if (keyboard?.spaceKey.wasPressedThisFrame == true)
            {
                if (touring) touring = false;
                else BeginTour();
            }

            bool keyboardMoved = MoveWithKeyboard(keyboard);
            bool mouseUsed = MoveWithMouse();
            if (keyboardMoved || mouseUsed)
                TakeManualControl();
            else if (touring)
                AdvanceTour();
        }

        private bool MoveWithKeyboard(Keyboard keyboard)
        {
            if (keyboard == null) return false;
            var direction = new Vector2(
                (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0)
                    - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0),
                (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0)
                    - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0));
            if (direction == Vector2.zero) return false;

            float distance = ReadViewSize(view) * 2 * keyboardPanSpeed * Time.unscaledDeltaTime;
            transform.position += ToWorldPan(direction.normalized * distance);
            return true;
        }

        private bool MoveWithMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return false;
            Vector2 pointer = mouse.position.ReadValue();
            if (!view.pixelRect.Contains(pointer)) return false;

            bool dragging = mouse.middleButton.isPressed;
            if (dragging && !mouse.middleButton.wasPressedThisFrame)
            {
                Vector2 previousPointer = pointer - mouse.delta.ReadValue();
                if (TryProject(view.ScreenPointToRay(pointer), out Vector3 current)
                    && TryProject(view.ScreenPointToRay(previousPointer), out Vector3 previous))
                    transform.position += previous - current;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0)
                ApplyViewSize(view, ClampViewSize(ReadViewSize(view) * Mathf.Exp(-Mathf.Sign(scroll) * zoomStep)));
            return dragging || scroll != 0;
        }

        private void BeginTour()
        {
            touring = true;
            if (hasTourOrigin) return;

            hasTourOrigin = true;
            tourOrigin = transform.position;
            tourOriginSize = ReadViewSize(view);
            tourElapsed = 0;
        }

        private void TakeManualControl()
        {
            touring = false;
            hasTourOrigin = false;
        }

        private void AdvanceTour()
        {
            float duration = Mathf.Max(2, tourDuration);
            tourElapsed = Mathf.Repeat(tourElapsed + Time.unscaledDeltaTime, duration);
            var (offset, zoom) = SampleTour(tourElapsed / duration, tourDistance);
            transform.position = tourOrigin + ToWorldPan(offset);
            ApplyViewSize(view, ClampViewSize(Mathf.Lerp(tourOriginSize, tourOriginSize * tourClosestView, zoom)));
        }

        internal static (Vector2 offset, float zoom) SampleTour(float phase, float distance)
        {
            // 한 바퀴의 시작과 끝에서 위치와 속도를 맞춰 카메라가 튀지 않게 한다.
            float angle = Mathf.SmoothStep(0, 1, Mathf.Repeat(phase, 1)) * (2 * Mathf.PI);
            float depth = (1 - Mathf.Cos(angle)) * .5f;
            return (new Vector2(Mathf.Sin(angle), depth * .65f) * distance, depth);
        }

        private Vector3 ToWorldPan(Vector2 offset)
        {
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            return right * offset.x + forward * offset.y;
        }

        private float ClampViewSize(float size) => Mathf.Clamp(size, minimumViewSize, Mathf.Max(minimumViewSize, maximumViewSize));

        internal static float ReadViewSize(WorldCamera camera)
        {
            if (camera.orthographic || !MovementPlane.Raycast(ViewAxis(camera), out float focusDistance))
                return camera.orthographicSize;
            return focusDistance * ViewSlope(camera);
        }

        internal static void ApplyViewSize(WorldCamera camera, float size)
        {
            if (camera.orthographic)
            {
                camera.orthographicSize = size;
                return;
            }

            // 같은 지점을 바라본 채 카메라 자체를 이동해 줌 중에도 가까운 안개와 먼 발광의 간격이 달라지게 한다.
            Ray axis = ViewAxis(camera);
            if (MovementPlane.Raycast(axis, out float focusDistance))
                camera.transform.position = axis.GetPoint(focusDistance - size / ViewSlope(camera));
        }

        private static Ray ViewAxis(WorldCamera camera) => new(camera.transform.position, camera.transform.forward);

        private static float ViewSlope(WorldCamera camera) => Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);

        internal Frame CaptureFrame(WorldCamera camera)
        {
            var center = centerOnWorld && worldSize > 0
                ? Vector2.one * (worldSize * .5f)
                : new Vector2(sphereCenter.x, sphereCenter.z);
            Vector2 cameraOffset = Vector2.zero;
            if (camera.orthographic
                && TryProject(camera.ViewportPointToRay(new Vector3(.5f, .5f, 0)), out Vector3 focus))
                cameraOffset = new Vector2(focus.x, focus.z) - center;

            // 직교 카메라의 평행 이동에 시차가 생기도록 렌더링 좌표에만 추종 비율을 적용한다.
            float burstRatio = Mathf.Clamp01(burstFollow);
            Vector2 burstPosition = center + burstOffset + cameraOffset * burstRatio;
            Vector2 starOffset = cameraOffset * Mathf.Max(burstRatio, Mathf.Clamp01(starFollow));
            float burstHeight = -Mathf.Max(1, burstDepth);
            float starHeight = Mathf.Min(burstHeight - 1, -starDepth);

            return new Frame(
                new Vector4(center.x, sphereCenter.y, center.y, Mathf.Max(1, sphereRadius)),
                new Vector4(starOffset.x, starOffset.y, starHeight, Mathf.Max(1, starTileSize)),
                new Vector4(burstPosition.x, burstPosition.y, burstHeight, Mathf.Max(1, burstExtent)),
                Mathf.Clamp(fogSteps, 8, 48), worldSize);
        }

        private static bool TryProject(Ray ray, out Vector3 point)
        {
            bool hit = MovementPlane.Raycast(ray, out float distance);
            point = ray.GetPoint(distance);
            return hit;
        }
    }
}
