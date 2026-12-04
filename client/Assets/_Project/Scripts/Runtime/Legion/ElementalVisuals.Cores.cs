using System;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    /// <summary>바닥 원소핵: 공통 중심선을 도는 크기가 다른 동심 실 고리 6개와 그 위를 도는 흰 빛, 푸른 중심광, 바닥 후광. 표현만 담당한다.</summary>
    public sealed partial class ElementalVisuals
    {
        internal const int CoreRingCount = 6;

        [Header("바닥 원소핵")]
        [SerializeField, Tooltip("지름 1 기준의 얇은 고리 메시입니다. 축은 +Z입니다.")] private Mesh coreRingMesh;
        [SerializeField, Tooltip("중심광과 바닥 후광에 쓰는 사각 메시입니다.")] private Mesh coreQuad;
        [SerializeField, Tooltip("흰 실 고리 재질입니다. 색, 실 굵기, 최소 화면 두께를 여기서 조절합니다.")] private Material coreRingMaterial;
        [SerializeField, Tooltip("중심광 재질입니다. 밝기와 최소 화면 크기를 여기서 조절합니다.")] private Material coreLightMaterial;
        [SerializeField, Tooltip("바닥 후광 재질입니다. 밝기와 최소 화면 크기를 여기서 조절합니다.")] private Material coreHaloMaterial;
        [SerializeField, Tooltip("고리를 따라 도는 빛의 재질입니다. 색, 밝기, 최소 화면 크기를 여기서 조절합니다.")] private Material coreElectronMaterial;
        [SerializeField, Range(.02f, .5f), Tooltip("고리를 따라 도는 빛의 지름(m)입니다.")] private float coreElectronSize = .14f;
        [SerializeField, Range(0f, 3f), Tooltip("빛이 고리를 도는 기준 속도(바퀴/초)입니다. 고리마다 정해진 비율로 다르게 돕니다.")] private float coreElectronSpeed = .55f;
        [SerializeField, Range(.4f, 3f), Tooltip("가장 바깥 고리의 지름(m)입니다.")] private float coreSize = 1.45f;
        [SerializeField, Range(.2f, 3f), Tooltip("지면에서 원소핵 중심까지의 높이(m)입니다.")] private float coreHeight = .85f;
        [SerializeField, Range(.2f, 2f), Tooltip("가장 안쪽 고리의 지름(m)입니다. 사이 고리는 같은 간격으로 작아집니다. 중심광보다 커야 합니다.")] private float coreInnerSize = .5f;
        [SerializeField, Range(5f, 80f), Tooltip("중심선에 수직인 면에서 고리를 기울인 각도(도)입니다. 0에 가까우면 회전이 보이지 않습니다.")] private float coreRingTilt = 32;
        [SerializeField, Range(0f, 80f), Tooltip("중심선이 지면에서 들린 각도(도)입니다.")] private float coreAxisElevation = 45;
        [SerializeField, Min(1), Tooltip("6개 고리가 다시 모두 평행해지는 주기(초)입니다.")] private float coreAlignSeconds = 8;
        [SerializeField, Range(1, 6), Tooltip("한 주기에 첫 고리가 도는 바퀴 수입니다. 다음 고리마다 한 바퀴씩 더 돕니다.")] private int coreRingTurns = 1;
        [SerializeField, Tooltip("원소핵 전체가 세로축을 도는 속도(도/초)입니다.")] private float coreSpinDegrees = 24;
        [SerializeField, Range(.1f, 2f), Tooltip("중심광의 지름(m)입니다.")] private float coreLightSize = .34f;
        [SerializeField, Range(0f, 5f), Tooltip("바닥 후광의 지름(m)입니다.")] private float coreHaloSize = 2.1f;
        [SerializeField, ColorUsage(false, true), Tooltip("평상시 중심광·후광 색입니다.")] private Color coreLightColor = new Color(.16f, .55f, 1.5f);
        [SerializeField, ColorUsage(false, true), Tooltip("만료 직전 중심광·후광 색입니다.")] private Color coreWarningColor = new Color(1.7f, .27f, .04f);
        [SerializeField, Min(0), Tooltip("만료 경고를 시작하는 남은 시간(초)입니다.")] private float coreWarningSeconds = 10;
        [SerializeField, Tooltip("점멸 빈도(Hz)입니다. x는 경고 시작, y는 만료 순간입니다.")] private Vector2 coreBlinkHz = new Vector2(1.2f, 6);
        [SerializeField, Range(0f, 1f), Tooltip("점멸이 꺼진 순간의 밝기 비율입니다.")] private float coreBlinkDim = .18f;

        // 평상시, 경고 켜짐, 경고 꺼짐
        private const int CoreStates = 3;
        private Matrix4x4[] coreRings;
        private Matrix4x4[] coreElectrons;
        private readonly Matrix4x4[][] coreLights = new Matrix4x4[CoreStates][];
        private readonly Matrix4x4[][] coreHalos = new Matrix4x4[CoreStates][];
        private readonly int[] coreStateCounts = new int[CoreStates];
        private MaterialPropertyBlock coreProperties;
        private float coreTickSeconds;

        private void InitializeCores(float tickSeconds)
        {
            if (coreRingMesh == null || coreQuad == null || coreRingMaterial == null || coreLightMaterial == null || coreHaloMaterial == null || coreElectronMaterial == null)
                throw new InvalidOperationException("ElementalVisuals의 원소핵 메시·재질 참조가 없습니다.");
            coreTickSeconds = tickSeconds;
            coreProperties = new MaterialPropertyBlock();
            coreRings = new Matrix4x4[GameplayCodec.MaxObjects * CoreRingCount];
            coreElectrons = new Matrix4x4[GameplayCodec.MaxObjects * CoreRingCount];
            for (int state = 0; state < CoreStates; state++)
            {
                coreLights[state] = new Matrix4x4[GameplayCodec.MaxObjects];
                coreHalos[state] = new Matrix4x4[GameplayCodec.MaxObjects];
            }
        }

        /// <summary>
        /// 고리의 중심선 둘레 회전각(도). 고리마다 주기당 한 바퀴씩 차이 나므로 주기 시작에서만 모두 같아진다.
        /// </summary>
        internal static float CoreRingAngle(float seconds, float period, int firstTurns, int ring) =>
            Mathf.Repeat(seconds / period, 1) * (firstTurns + ring) * 360;

        /// <summary>
        /// 중심선(+Z) 기준 고리의 자세. 기울인 고리를 중심선 둘레로 돌린다.
        /// 음의 방향으로 기울여, 정렬 순간의 면이 위(카메라 쪽)를 보게 한다.
        /// </summary>
        internal static Quaternion CoreRingRotation(float seconds, float period, int firstTurns, int ring, float tilt) =>
            Quaternion.AngleAxis(CoreRingAngle(seconds, period, firstTurns, ring), Vector3.forward) * Quaternion.AngleAxis(-tilt, Vector3.right);

        /// <summary>0번이 가장 바깥이며 안쪽으로 같은 간격만큼 작아진다.</summary>
        internal static float CoreRingDiameter(float outer, float inner, int ring) =>
            Mathf.Lerp(outer, inner, ring / (float)(CoreRingCount - 1));

        // 속도 비율과 시작 위치를 불규칙하게 둔다. 일정한 차이를 두면 빛이 주기적으로 한 줄에 모인다.
        private static readonly double[] CoreElectronRates = { 1, 1.37, .81, 1.19, .67, 1.53 };
        private static readonly double[] CoreElectronStarts = { 0, .47, .81, .23, .62, .09 };

        /// <summary>
        /// 빛이 고리를 돈 위치(0~1바퀴). 고리마다 속도와 시작 위치가 달라 한데 뭉치지 않는다.
        /// </summary>
        internal static float CoreElectronTurn(double time, int id, int ring, float speed) =>
            (float)((time * speed * CoreElectronRates[ring] + CoreElectronStarts[ring] + id * .382) % 1);

        /// <summary>
        /// 핵별 고리 주기 안의 시각(초)과 전체 회전각(도). 접속 시간이나 개체 번호가 커져도
        /// 움직임이 끊기지 않도록 double로 계산해 한 주기 안으로 줄인 뒤 float로 바꾼다.
        /// </summary>
        internal static void CorePhase(double time, int id, float period, float spinDegrees, out float seconds, out float yaw)
        {
            // 핵마다 위상을 어긋나게 해 한 무더기가 똑같이 움직이지 않게 한다.
            seconds = (float)((time + id * 1.37) % period);
            yaw = (float)((time * spinDegrees + id * 47.0) % 360);
        }

        /// <summary>남은 시간으로 정하는 점멸 위상. 빈도가 hz.x에서 hz.y로 끊김 없이 빨라진다.</summary>
        internal static bool CoreBlinkOn(float remaining, float window, Vector2 hz)
        {
            float elapsed = Mathf.Clamp(window - remaining, 0, window);
            float cycles = hz.x * elapsed + (hz.y - hz.x) * elapsed * elapsed / (2 * Mathf.Max(.001f, window));
            return Mathf.Repeat(cycles, 1) < .5f;
        }

        private void RenderCores(GameplayFrame frame, double tick)
        {
            double time = Time.timeAsDouble;
            int rings = 0;
            Array.Clear(coreStateCounts, 0, CoreStates);
            Quaternion flat = Quaternion.Euler(90, 0, 0);
            foreach (CoreView core in frame.Cores)
            {
                float ground = GroundHeight(core.Position.X, core.Position.Y);
                var center = new Vector3(core.Position.X, ground + coreHeight, core.Position.Y);
                CorePhase(time, core.Id, coreAlignSeconds, coreSpinDegrees, out float local, out float yaw);
                Quaternion axis = Quaternion.Euler(-coreAxisElevation, yaw, 0);
                for (int ring = 0; ring < CoreRingCount; ring++)
                {
                    Quaternion rotation = axis * CoreRingRotation(local, coreAlignSeconds, coreRingTurns, ring, coreRingTilt);
                    float diameter = CoreRingDiameter(coreSize, coreInnerSize, ring);
                    float angle = CoreElectronTurn(time, core.Id, ring, coreElectronSpeed) * Mathf.PI * 2;
                    coreElectrons[rings] = Matrix4x4.TRS(center + rotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * (diameter * .5f),
                        Quaternion.identity, Vector3.one * coreElectronSize);
                    coreRings[rings++] = Matrix4x4.TRS(center, rotation, Vector3.one * diameter);
                }
                float remaining = Mathf.Max(0, (float)((core.EndTick - tick) * coreTickSeconds));
                int state = remaining >= coreWarningSeconds ? 0 : CoreBlinkOn(remaining, coreWarningSeconds, coreBlinkHz) ? 1 : 2;
                int index = coreStateCounts[state]++;
                coreLights[state][index] = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * coreLightSize);
                coreHalos[state][index] = Matrix4x4.TRS(new Vector3(center.x, ground + .05f, center.z), flat, Vector3.one * coreHaloSize);
            }
            DrawCoreInstances(coreRingMesh, coreRingMaterial, coreRings, rings, null);
            DrawCoreInstances(coreQuad, coreElectronMaterial, coreElectrons, rings, null);
            for (int state = 0; state < CoreStates; state++)
            {
                if (coreStateCounts[state] == 0) continue;
                Color color = state == 0 ? coreLightColor : state == 1 ? coreWarningColor : coreWarningColor * coreBlinkDim;
                // HDR 값을 인스펙터에 보이는 그대로 선형 값으로 넘긴다.
                coreProperties.SetVector(BaseCoreColor, color);
                DrawCoreInstances(coreQuad, coreHaloMaterial, coreHalos[state], coreStateCounts[state], coreProperties);
                DrawCoreInstances(coreQuad, coreLightMaterial, coreLights[state], coreStateCounts[state], coreProperties);
            }
        }

        private static readonly int BaseCoreColor = Shader.PropertyToID("_Color");

        private void DrawCoreInstances(Mesh mesh, Material material, Matrix4x4[] source, int total, MaterialPropertyBlock properties)
        {
            for (int offset = 0; offset < total; offset += draw.Length)
            {
                int count = Math.Min(draw.Length, total - offset);
                Array.Copy(source, offset, draw, 0, count);
                Graphics.DrawMeshInstanced(mesh, 0, material, draw, count, properties, ShadowCastingMode.Off, false, gameObject.layer, targetCamera);
#if UNITY_EDITOR
                foreach (var camera in sceneViewCameras)
                    Graphics.DrawMeshInstanced(mesh, 0, material, draw, count, properties, ShadowCastingMode.Off, false, gameObject.layer, camera);
#endif
            }
        }
    }
}
