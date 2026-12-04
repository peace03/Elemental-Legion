using System;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    /// <summary>바닥 원소핵: 공통 중심선을 도는 크기가 다른 동심 실 고리 6개를 도는 흰 빛과 그 꼬리, 푸른 중심광, 가까운 물체만 비추는 약한 빛. 표현만 담당한다.</summary>
    public sealed partial class ElementalVisuals
    {
        internal const int CoreRingCount = 6;

        [Header("바닥 원소핵")]
        [SerializeField, Tooltip("지름 1 기준의 얇은 고리 메시입니다. 축은 +Z입니다.")] private Mesh coreRingMesh;
        [SerializeField, Tooltip("중심광과 빛 구체에 쓰는 사각 메시입니다.")] private Mesh coreQuad;
        [SerializeField, Tooltip("빛이 남기는 꼬리선 재질입니다. 색, 선 굵기, 번짐, 최소 화면 두께를 여기서 조절합니다.")] private Material coreRingMaterial;
        [SerializeField, Tooltip("중심광 재질입니다. 밝기와 최소 화면 크기를 여기서 조절합니다.")] private Material coreLightMaterial;
        [SerializeField, Tooltip("고리를 따라 도는 빛의 재질입니다. 색, 밝기, 최소 화면 크기를 여기서 조절합니다.")] private Material coreElectronMaterial;
        [SerializeField, Range(.02f, .5f), Tooltip("고리를 따라 도는 빛의 지름(m)입니다.")] private float coreElectronSize = .18f;
        [SerializeField, Range(0f, 3f), Tooltip("빛이 고리를 도는 기준 속도(바퀴/초)입니다. 고리마다 정해진 비율로 다르게 돕니다.")] private float coreElectronSpeed = .55f;
        [SerializeField, Range(0f, 2f), Tooltip("빛이 지나간 자리에 꼬리선이 남는 시간(초)입니다.")] private float coreTrailSeconds = .5f;
        [SerializeField, Range(.4f, 3f), Tooltip("가장 바깥 고리의 지름(m)입니다.")] private float coreSize = 1.45f;
        [SerializeField, Range(.2f, 3f), Tooltip("지면에서 원소핵 중심까지의 높이(m)입니다.")] private float coreHeight = .85f;
        [SerializeField, Range(.2f, 2f), Tooltip("가장 안쪽 고리의 지름(m)입니다. 사이 고리는 같은 간격으로 작아집니다. 중심광보다 커야 합니다.")] private float coreInnerSize = .5f;
        [SerializeField, Range(5f, 80f), Tooltip("중심선에 수직인 면에서 고리를 기울인 각도(도)입니다. 0에 가까우면 회전이 보이지 않습니다.")] private float coreRingTilt = 32;
        [SerializeField, Range(0f, 80f), Tooltip("중심선이 지면에서 들린 각도(도)입니다.")] private float coreAxisElevation = 45;
        [SerializeField, Min(1), Tooltip("6개 고리가 다시 모두 평행해지는 주기(초)입니다.")] private float coreAlignSeconds = 8;
        [SerializeField, Range(1, 6), Tooltip("한 주기에 첫 고리가 도는 바퀴 수입니다. 다음 고리마다 한 바퀴씩 더 돕니다.")] private int coreRingTurns = 1;
        [SerializeField, Tooltip("원소핵 전체가 세로축을 도는 속도(도/초)입니다.")] private float coreSpinDegrees = 24;
        [SerializeField, Range(.1f, 2f), Tooltip("중심광의 지름(m)입니다.")] private float coreLightSize = .34f;
        [SerializeField, Range(.1f, 3f), Tooltip("최대 축소에서의 중심광 지름(m)입니다. 중간·확대 줌은 중심광 지름을 그대로 씁니다.")] private float coreLightFarSize = .8f;
        [SerializeField, Tooltip("중심광이 커지는 화면 반높이(m)입니다. x에서 커지기 시작해 y부터 최대 축소 지름입니다. 실제 최대 축소는 16:9에서 약 22.5m, 21:9에서 약 17.3m입니다.")] private Vector2 coreLightFarView = new Vector2(14, 17);
        [SerializeField, Range(0f, 3f), Tooltip("원소핵이 주변 표면을 비추는 반지름(m)입니다. 이 거리 밖과 우주 배경은 밝아지지 않습니다.")] private float coreSpillRadius = 1.4f;
        [SerializeField, Range(0f, 2f), Tooltip("주변 비춤의 세기입니다. 화면 가운데에서 가까운 원소핵 16개까지 원소와 우주 시설을 비춥니다. 0이면 끕니다.")] private float coreSpillIntensity = .22f;
        [SerializeField, ColorUsage(false, true), Tooltip("평상시 중심광·주변 비춤 색입니다.")] private Color coreLightColor = new Color(.16f, .55f, 1.5f);
        [SerializeField, ColorUsage(false, true), Tooltip("만료 직전 중심광·주변 비춤 색입니다.")] private Color coreWarningColor = new Color(1.7f, .27f, .04f);
        [SerializeField, Min(0), Tooltip("만료 경고를 시작하는 남은 시간(초)입니다.")] private float coreWarningSeconds = 10;
        [SerializeField, Tooltip("점멸 빈도(Hz)입니다. x는 경고 시작, y는 만료 순간입니다.")] private Vector2 coreBlinkHz = new Vector2(1.2f, 6);
        [SerializeField, Range(0f, 1f), Tooltip("점멸이 꺼진 순간의 밝기 비율입니다.")] private float coreBlinkDim = .18f;

        // 평상시, 경고 켜짐, 경고 꺼짐
        private const int CoreStates = 3;
        private Matrix4x4[] coreRings;
        private Matrix4x4[] coreElectrons;
        private readonly Matrix4x4[][] coreLights = new Matrix4x4[CoreStates][];
        // CoreSpill.hlsl의 LEGION_CORE_LIGHTS와 같아야 한다.
        internal const int CoreLightBudget = 16;
        private readonly Vector4[] coreSpillSpheres = new Vector4[CoreLightBudget];
        private readonly Vector4[] coreSpillColors = new Vector4[CoreLightBudget];
        private readonly float[] coreSpillDistances = new float[CoreLightBudget];
        private static readonly int CoreSpillSpheresId = Shader.PropertyToID("_LegionCoreLights");
        private static readonly int CoreSpillColorsId = Shader.PropertyToID("_LegionCoreLightColors");
        private static readonly int CoreSpillCountId = Shader.PropertyToID("_LegionCoreLightCount");
        private readonly int[] coreStateCounts = new int[CoreStates];
        private MaterialPropertyBlock coreProperties, coreTrailProperties;
        private float coreTickSeconds;

        private void InitializeCores(float tickSeconds)
        {
            if (coreRingMesh == null || coreQuad == null || coreRingMaterial == null || coreLightMaterial == null || coreElectronMaterial == null)
                throw new InvalidOperationException("ElementalVisuals의 원소핵 메시·재질 참조가 없습니다.");
            coreTickSeconds = tickSeconds;
            ClearCoreSpill();
            coreProperties = new MaterialPropertyBlock();
            coreTrailProperties = new MaterialPropertyBlock();
            coreRings = new Matrix4x4[GameplayCodec.MaxObjects * CoreRingCount];
            coreElectrons = new Matrix4x4[GameplayCodec.MaxObjects * CoreRingCount];
            for (int state = 0; state < CoreStates; state++)
                coreLights[state] = new Matrix4x4[GameplayCodec.MaxObjects];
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

        /// <summary>꼬리 길이(바퀴). 빛이 정해진 시간 동안 지나간 거리이며 한 바퀴를 넘지 않는다.</summary>
        internal static float CoreTrailTurns(float seconds, float speed, int ring) =>
            Mathf.Min(1, (float)(seconds * speed * CoreElectronRates[ring]));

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

        /// <summary>
        /// 화면 반높이에 따른 중심광 지름. 시작 값 이하에서는 평소 크기이고 끝 값까지 끊김 없이 커진다.
        /// </summary>
        internal static float CoreLightDiameter(float near, float far, Vector2 view, float halfHeight) =>
            Mathf.Lerp(near, far, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(view.x, view.y, halfHeight)));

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
            int count = 0, spills = 0;
            // 화면 가운데가 보는 지점에서 가까운 원소핵부터 주변 비춤을 맡는다.
            Vector3 focus = targetCamera.transform.position;
            Ray view = targetCamera.ViewportPointToRay(new Vector3(.5f, .5f));
            if (new Plane(Vector3.up, Vector3.zero).Raycast(view, out float reach)) focus = view.GetPoint(reach);
            Array.Clear(coreStateCounts, 0, CoreStates);
            float lightSize = CoreLightDiameter(coreLightSize, coreLightFarSize, coreLightFarView, MapTestSpacePreview.ReadViewSize(targetCamera));
            foreach (CoreView core in frame.Cores)
            {
                var center = new Vector3(core.Position.X, GroundHeight(core.Position.X, core.Position.Y) + coreHeight, core.Position.Y);
                CorePhase(time, core.Id, coreAlignSeconds, coreSpinDegrees, out float local, out float yaw);
                Quaternion axis = Quaternion.Euler(-coreAxisElevation, yaw, 0);
                for (int ring = 0; ring < CoreRingCount; ring++)
                {
                    // 고리의 +X가 빛을 향하게 돌려, 셰이더가 추가 값 없이 빛 뒤의 꼬리만 그리게 한다.
                    Quaternion rotation = axis * CoreRingRotation(local, coreAlignSeconds, coreRingTurns, ring, coreRingTilt)
                        * Quaternion.AngleAxis(CoreElectronTurn(time, core.Id, ring, coreElectronSpeed) * 360, Vector3.forward);
                    float diameter = CoreRingDiameter(coreSize, coreInnerSize, ring);
                    // 고리 번호별로 모아 둔다. 꼬리 길이가 고리마다 다르다.
                    int slot = ring * GameplayCodec.MaxObjects + count;
                    coreRings[slot] = Matrix4x4.TRS(center, rotation, Vector3.one * diameter);
                    coreElectrons[slot] = Matrix4x4.TRS(center + rotation * new Vector3(diameter * .5f, 0, 0),
                        Quaternion.identity, Vector3.one * coreElectronSize);
                }
                count++;
                float remaining = Mathf.Max(0, (float)((core.EndTick - tick) * coreTickSeconds));
                int state = remaining >= coreWarningSeconds ? 0 : CoreBlinkOn(remaining, coreWarningSeconds, coreBlinkHz) ? 1 : 2;
                int index = coreStateCounts[state]++;
                coreLights[state][index] = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * lightSize);
                if (coreSpillIntensity <= 0) continue;
                float dx = center.x - focus.x, dz = center.z - focus.z;
                OfferCoreSpill(ref spills, dx * dx + dz * dz, new Vector4(center.x, center.y, center.z, coreSpillRadius),
                    StateColor(state) * coreSpillIntensity);
            }
            for (int ring = 0; ring < CoreRingCount; ring++)
            {
                coreTrailProperties.SetFloat(CoreTrail, CoreTrailTurns(coreTrailSeconds, coreElectronSpeed, ring));
                int start = ring * GameplayCodec.MaxObjects;
                DrawCoreInstances(coreRingMesh, coreRingMaterial, coreRings, start, count, coreTrailProperties);
                DrawCoreInstances(coreQuad, coreElectronMaterial, coreElectrons, start, count, null);
            }
            for (int state = 0; state < CoreStates; state++)
            {
                if (coreStateCounts[state] == 0) continue;
                // HDR 값을 인스펙터에 보이는 그대로 선형 값으로 넘긴다.
                coreProperties.SetVector(BaseCoreColor, StateColor(state));
                DrawCoreInstances(coreQuad, coreLightMaterial, coreLights[state], 0, coreStateCounts[state], coreProperties);
            }
            Shader.SetGlobalVectorArray(CoreSpillSpheresId, coreSpillSpheres);
            Shader.SetGlobalVectorArray(CoreSpillColorsId, coreSpillColors);
            Shader.SetGlobalFloat(CoreSpillCountId, spills);
        }

        private Color StateColor(int state) =>
            state == 0 ? coreLightColor : state == 1 ? coreWarningColor : coreWarningColor * coreBlinkDim;

        // 예산이 차면 가장 먼 것을 더 가까운 것으로 바꾼다.
        private void OfferCoreSpill(ref int count, float distance, Vector4 sphere, Color color)
        {
            int slot = count;
            if (count < CoreLightBudget) count++;
            else
            {
                slot = 0;
                for (int i = 1; i < CoreLightBudget; i++)
                    if (coreSpillDistances[i] > coreSpillDistances[slot]) slot = i;
                if (distance >= coreSpillDistances[slot]) return;
            }
            coreSpillDistances[slot] = distance;
            coreSpillSpheres[slot] = sphere;
            coreSpillColors[slot] = color;
        }

        private static void ClearCoreSpill() => Shader.SetGlobalFloat(CoreSpillCountId, 0);

        private static readonly int BaseCoreColor = Shader.PropertyToID("_Color");
        private static readonly int CoreTrail = Shader.PropertyToID("_Trail");

        private void DrawCoreInstances(Mesh mesh, Material material, Matrix4x4[] source, int start, int total, MaterialPropertyBlock properties)
        {
            for (int offset = 0; offset < total; offset += draw.Length)
            {
                int count = Math.Min(draw.Length, total - offset);
                Array.Copy(source, start + offset, draw, 0, count);
                Graphics.DrawMeshInstanced(mesh, 0, material, draw, count, properties, ShadowCastingMode.Off, false, gameObject.layer, targetCamera);
#if UNITY_EDITOR
                foreach (var camera in sceneViewCameras)
                    Graphics.DrawMeshInstanced(mesh, 0, material, draw, count, properties, ShadowCastingMode.Off, false, gameObject.layer, camera);
#endif
            }
        }
    }
}
