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
        [SerializeField, Tooltip("성운 구의 월드 중심입니다. 맵 크기가 없는 미리보기에서 빅뱅의 기준점으로도 사용합니다.")]
        private Vector3 sphereCenter = new(840, -320, 840);
        [SerializeField, Tooltip("성운의 XZ 중심을 서버가 정한 맵 중앙에 놓습니다.")]
        private bool centerOnWorld;
        [SerializeField, Min(1), Tooltip("성운 구의 반지름(m)입니다. 밀도는 경계에 다가갈수록 줄어듭니다.")]
        private float sphereRadius = 1320;
        [SerializeField, Range(8, 48), Tooltip("광선이 성운을 통과할 때의 표본 수입니다.")]
        private int fogSteps = 24;

        [Header("빅뱅과 별밭")]
        [SerializeField, Tooltip("맵 크기가 없는 미리보기에서 기준점과 빅뱅 사이의 XZ 거리(m)입니다.")]
        private Vector2 burstOffset;
        [SerializeField, Min(1), Tooltip("원소의 이동 높이(월드 Y=0)에서 빅뱅까지 아래로 잰 거리(m)입니다.")]
        private float burstDepth = 850;
        [SerializeField, Min(1), Tooltip("빅뱅 텍스처가 덮는 가로·세로 거리의 절반(m)입니다.")]
        private float burstExtent = 470;
        [SerializeField, Range(0, 1), Tooltip("맵 크기가 없는 직교 미리보기에서 빅뱅이 카메라를 따라가는 비율입니다.")]
        private float burstFollow = .36f;
        [SerializeField, Range(.5f, 1.2f), Tooltip("맵 가장자리에서 빅뱅의 잔광을 화면 안쪽으로 옮기는 정도입니다. 값 1은 화면의 짧은 변을 기준으로 약 4분의 1을 옮깁니다.")]
        private float burstFraming = 1f;
        [SerializeField, Range(20, 85), Tooltip("전투 중 카메라가 맵 아래쪽 끝(Z=0)에 있을 때 빅뱅을 내려다보는 각도(도)입니다. 위쪽 끝 각도와 함께 빅뱅의 고정 위치와 깊이를 정합니다.")]
        private float burstSightFromBottom = 47.5f;
        [SerializeField, Range(25, 89), Tooltip("전투 중 카메라가 맵 위쪽 끝에 있을 때 빅뱅을 내려다보는 각도(도)입니다. 아래쪽 끝 각도보다 커야 합니다.")]
        private float burstSightFromTop = 77.5f;
        [SerializeField, Min(1), Tooltip("원소의 이동 높이에서 별밭까지 아래로 잰 거리(m)입니다.")]
        private float starDepth = 4400;
        [SerializeField, Min(1), Tooltip("별밭 텍스처가 한 번 반복되는 월드 거리(m)입니다.")]
        private float starTileSize = 6600;
        [SerializeField, Range(0, 1), Tooltip("직교 카메라에서 별밭이 카메라 이동을 따라가는 비율입니다. 빅뱅의 비율 이상을 적용합니다.")]
        private float starFollow = .9f;

        [Header("경기 시작 연출")]
        [SerializeField, Tooltip("경과 시간(초)에 따른 빅뱅과 주변 먼지의 밝기 배율입니다. 섬광 뒤에는 평소 전장의 밝기로 돌아갑니다.")]
        private AnimationCurve openingLight = new(
            new Keyframe(0, 0), new Keyframe(.70f, 0), new Keyframe(.81f, 4.6f),
            new Keyframe(.99f, 1.85f), new Keyframe(1.50f, 1.05f), new Keyframe(2.5f, 1f));
        [SerializeField, Range(0, 3), Tooltip("폭발과 함께 사방으로 퍼지는 먼지의 양입니다.")]
        private float openingEjecta = 1;
        [SerializeField, Range(.3f, 2), Tooltip("별이 되기 전 먼지 구름의 반경 배율입니다.")]
        private float openingCloudRadius = 1;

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
        private float? openingSeconds;
        private float battlefieldFraming = 1f;
        private bool hasSeenOpening;
        private Vector4 openingNucleus, openingNucleusVortex;

        internal Material SpaceMaterial => spaceMaterial;
        internal bool UsesWorldBurst => spaceMaterial != null && spaceMaterial.IsKeywordEnabled("_LEGION_BURST_CROSS_PARTICLES");
        internal float AnimationSeconds => openingSeconds ?? (Application.isPlaying ? Time.unscaledTime - animationStart : 0);
        private Vector2 MapCenter => Vector2.one * (worldSize * .5f);
        private Vector2 WorldCenter => centerOnWorld && worldSize > 0
            ? MapCenter : new Vector2(sphereCenter.x, sphereCenter.z);

        internal Vector3 OpeningOrigin
        {
            get
            {
                Vector2 center = worldSize > 0 ? MapCenter : WorldCenter + burstOffset;
                return new Vector3(center.x, -Mathf.Max(1, burstDepth), center.y);
            }
        }

        /// <summary>
        /// 전투 중 빅뱅의 고정 월드 위치. 맵 아래쪽 끝과 위쪽 끝에서 정한 각도로 내려다보이도록
        /// 맵 크기에 맞춰 깊이와 Z를 구한다. 카메라와 무관하므로 돌·행성의 광파 도달 시각과 방향이 화면의 섬광과 일치한다.
        /// </summary>
        internal Vector3 BattleBurstOrigin
        {
            get
            {
                if (worldSize <= 0) return OpeningOrigin;
                float bottom = 1f / Mathf.Tan(Mathf.Clamp(burstSightFromBottom, 20f, 85f) * Mathf.Deg2Rad);
                float top = 1f / Mathf.Tan(Mathf.Clamp(burstSightFromTop, 25f, 89f) * Mathf.Deg2Rad);
                // Z = D·cot(아래쪽 각), Z − 맵 크기 = D·cot(위쪽 각)
                float depth = worldSize / Mathf.Max(.05f, bottom - top);
                return new Vector3(worldSize * .5f, -Mathf.Max(1f, depth), depth * bottom);
            }
        }

        /// <summary>공통 재생 시각으로 화면을 맞춘다. 인계 후에는 마지막 먼지 위치부터 흐름을 이어 간다.</summary>
        internal void SetOpeningSeconds(float? seconds, float approach = 0f)
        {
            openingNucleus = openingNucleusVortex = Vector4.zero;
            if (seconds.HasValue && float.IsFinite(seconds.Value))
            {
                openingSeconds = Mathf.Max(0, seconds.Value);
                battlefieldFraming = approach;
                hasSeenOpening = true;
                return;
            }
            if (openingSeconds.HasValue)
                animationStart = Time.unscaledTime - openingSeconds.Value;
            openingSeconds = null;
            battlefieldFraming = 1f;
        }

        internal void SetOpeningNucleus(Vector3 center, float radius, float progress, float turns, float flash, float reveal)
        {
            openingNucleus = new Vector4(center.x, center.y, center.z, radius);
            openingNucleusVortex = new Vector4(progress, turns, flash, reveal);
        }

        internal void ConfigureWorldSize(float size)
        {
            if (float.IsFinite(size) && size > 0)
                worldSize = size;
        }

        internal static float SettledLightBlend(float elapsed) => elapsed < 0 ? 1f :
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 6f, elapsed));

        internal readonly struct Frame
        {
            internal readonly Vector4 Sphere, Stars, Burst, Opening;
            internal readonly Vector4 OpeningNucleus, OpeningNucleusVortex;
            internal readonly Vector2 BurstImageOffset;
            internal readonly int FogSteps;
            internal readonly float WorldSize, LayoutWorldSize;

            internal Frame(Vector4 sphere, Vector4 stars, Vector4 burst, Vector2 burstImageOffset, int fogSteps, float worldSize,
                Vector4 opening, Vector4 openingNucleus, Vector4 openingNucleusVortex, float layoutWorldSize)
            {
                Sphere = sphere;
                Stars = stars;
                Burst = burst;
                BurstImageOffset = burstImageOffset;
                FogSteps = fogSteps;
                WorldSize = worldSize;
                LayoutWorldSize = layoutWorldSize;
                Opening = opening;
                OpeningNucleus = openingNucleus;
                OpeningNucleusVortex = openingNucleusVortex;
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
            var center = WorldCenter;
            float elapsed = openingSeconds ?? (hasSeenOpening ? 10f : -1f);
            bool wideShot = battlefieldFraming < 1f;
            Vector2 cameraOffset = Vector2.zero;
            if (!wideShot && camera.orthographic
                && TryProject(camera.ViewportPointToRay(new Vector3(.5f, .5f, 0)), out Vector3 focus))
                cameraOffset = new Vector2(focus.x, focus.z) - center;

            // 직교 카메라의 평행 이동에 시차가 생기도록 렌더링 좌표에만 추종 비율을 적용한다.
            float burstRatio = Mathf.Clamp01(burstFollow);
            bool usesWorldBurst = UsesWorldBurst;
            Vector3 origin = OpeningOrigin;
            // 개막의 폭발 지점에서 전투용 고정 위치로 카메라 접근과 함께 옮긴다. 화면 보정 없이 발광점과 광원이 같다.
            if (usesWorldBurst && worldSize > 0)
                origin = Vector3.Lerp(origin, BattleBurstOrigin, Mathf.SmoothStep(0f, 1f, battlefieldFraming));
            var burstPosition = new Vector2(origin.x, origin.z);
            if (!usesWorldBurst && worldSize <= 0) burstPosition += cameraOffset * burstRatio;
            Vector2 starOffset = cameraOffset * Mathf.Max(burstRatio, Mathf.Clamp01(starFollow));
            float starHeight = Mathf.Min(origin.y - 1, -starDepth);
            float light = openingSeconds.HasValue
                ? Mathf.Lerp(Mathf.Max(0, openingLight.Evaluate(elapsed)), 1f, SettledLightBlend(elapsed)) : 1f;

            return new Frame(
                new Vector4(center.x, sphereCenter.y, center.y, Mathf.Max(1, sphereRadius)),
                new Vector4(starOffset.x, starOffset.y, starHeight, Mathf.Max(1, starTileSize)),
                new Vector4(burstPosition.x, burstPosition.y, origin.y, Mathf.Max(1, burstExtent)),
                usesWorldBurst ? Vector2.zero : FrameBurstImage(camera, origin),
                Mathf.Clamp(fogSteps, 8, 48), wideShot ? 0f : worldSize,
                new Vector4(elapsed, light, Mathf.Max(0, openingEjecta), Mathf.Max(.01f, openingCloudRadius)),
                openingNucleus, openingNucleusVortex, worldSize);
        }

        private Vector2 FrameBurstImage(WorldCamera camera, Vector3 origin)
        {
            Ray axis = ViewAxis(camera);
            if (worldSize <= 0 || battlefieldFraming <= 0 || !MovementPlane.Raycast(axis, out float focusDistance))
                return Vector2.zero;

            // 전장 안쪽을 향하는 광선 위에 잔광을 그려, 맵 끝에서도 경계에 중심이 가려지지 않게 한다.
            Vector3 focus = axis.GetPoint(focusDistance);
            float halfHeight = camera.orthographic ? camera.orthographicSize : focusDistance * ViewSlope(camera);
            float framing = halfHeight * Mathf.Min(1f, camera.aspect) * burstFraming / worldSize;
            Vector3 aim = Vector3.Lerp(focus, new Vector3(origin.x, 0, origin.z), framing);
            // 화면 좌표를 거쳐 광선을 복원하면 먼 빅뱅 평면에서 작은 오차가 커진다.
            Ray ray = camera.orthographic
                ? new Ray(aim + axis.direction * (camera.nearClipPlane - focusDistance), axis.direction)
                : new Ray(axis.origin, aim - axis.origin);
            if (!new Plane(Vector3.up, origin).Raycast(ray, out float distance)) return Vector2.zero;

            // 폭발 원점과 먼지를 비추는 광원은 맵 중앙에 두고 잔광의 그림만 옮긴다.
            Vector3 offset = ray.GetPoint(distance) - origin;
            return new Vector2(offset.x, offset.z) * Mathf.SmoothStep(0f, 1f, battlefieldFraming);
        }

        private static bool TryProject(Ray ray, out Vector3 point)
        {
            bool hit = MovementPlane.Raycast(ray, out float distance);
            point = ray.GetPoint(distance);
            return hit;
        }
    }
}
