using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        [Header("우주 전장의 부유 시설")]
        [SerializeField, Tooltip("우주 전장에서 부유하는 원시핵·응집로·점화로·포집기·수호 위성 모델입니다.")]
        private FacilityModelCatalog spaceFacilityModels;
        [SerializeField, Tooltip("연결된 우주 모델이 없을 때 시설 형상을 그리는 셰이더 재질입니다.")]
        private Material spaceFacilityBody;
        [SerializeField, Tooltip("원시핵을 감싸는 투명한 자기권 셰이더 재질입니다.")]
        private Material spaceFacilityShield;
        [SerializeField, Tooltip("응집로 안의 에너지 밀도와 발광을 그리는 재질입니다.")]
        private Material spaceFacilityVortex;
        [SerializeField, Tooltip("포집기 수집 입자, 점화로 고리와 수호 위성의 전류를 그리는 재질입니다.")]
        private Material spaceFacilityAccents;
        [SerializeField, Min(0), Tooltip("이동 기준면부터 시설 중심까지의 높이(m)입니다.")]
        private float spaceFacilityHeight = 2.2f;
        [SerializeField, Min(0), Tooltip("시설 중심이 평균 높이에서 위아래로 움직이는 최대 거리(m)입니다.")]
        private float spaceFacilityHoverAmplitude = .65f;
        [SerializeField, Min(1), Tooltip("시설이 위아래로 한 번 움직이는 주기(초)입니다.")]
        private float spaceFacilityHoverPeriod = 7.8f;
        [SerializeField, Range(1f, 1.6f), Tooltip("전투 카메라에서 포집기의 집게가 보이도록 늘리는 외형 비율입니다.")]
        private float spaceFacilityCollectorScale = 1.35f;
        [SerializeField, Range(1f, 1.6f), Tooltip("전투 카메라에서 응집로의 프레임을 그리는 외형 비율입니다.")]
        private float spaceFacilityNatureScale = 1.18f;
        [SerializeField, Range(1f, 1.6f), Tooltip("전투 카메라에서 수호 위성의 방패가 보이도록 늘리는 외형 비율입니다.")]
        private float spaceFacilityTowerScale = 1.38f;
        [SerializeField, Range(.65f, 1f), Tooltip("서버가 전달한 반경에 적용하는 자기권 외형의 크기 비율입니다. 게임 판정에는 영향이 없습니다.")]
        private float spaceFacilityShieldScale = .84f;

        // 셰이더가 생성하는 상자의 반쪽 크기다. CPU 컬링 범위도 여기에 맞춘다.
        private const float SpaceFacilityHalfWidth = 1.12f;
        private const float SpaceFacilityHalfHeight = 1.32f;
        private static readonly int SpaceCenterRadius = Shader.PropertyToID("_FacilityCenterRadius");
        private static readonly int SpaceSettings = Shader.PropertyToID("_FacilitySettings");
        private static readonly int SpaceKind = Shader.PropertyToID("_FacilityKind");
        private static readonly int SpaceTeam = Shader.PropertyToID("_FacilityTeam");
        private static readonly int SpaceElement = Shader.PropertyToID("_FacilityElement");
        private static readonly int SpaceActivity = Shader.PropertyToID("_FacilityActivity");
        private static readonly int SpaceSurfaceState = Shader.PropertyToID("_SpaceSurfaceState");
        private static readonly int SpaceSurfaceAnchor = Shader.PropertyToID("_SpaceSurfaceAnchor");
        private static readonly int SpaceSurfaceCoreTint = Shader.PropertyToID("_SpaceCoreTint");

        private MapTestSpacePreview spaceFacilityCamera;
        private MaterialPropertyBlock spaceFacilityProperties;
        private MaterialPropertyBlock spaceFacilityMeshProperties;
        private float SpaceHoverAmplitude => Mathf.Max(0, spaceFacilityHoverAmplitude);
        private float SpaceHoverPeriod => Mathf.Max(1, spaceFacilityHoverPeriod);
        private bool UseSpaceFacilities => spaceFacilityProperties != null && spaceFacilityCamera != null
            && spaceFacilityCamera.isActiveAndEnabled && spaceFacilityCamera.SpaceMaterial != null;

        private void InitializeSpaceFacilities()
        {
            if (!targetCamera.TryGetComponent(out spaceFacilityCamera)) return;
            if (spaceFacilityBody == null || spaceFacilityShield == null || spaceFacilityVortex == null)
            {
                Debug.LogError("우주 카메라에서 사용할 시설 본체·응집로·자기권 재질을 연결하세요.", this);
                return;
            }
            if (!SystemInfo.supportsInstancing || !spaceFacilityBody.shader.isSupported || !spaceFacilityShield.shader.isSupported
                || !spaceFacilityVortex.shader.isSupported)
            {
                Debug.LogWarning("현재 그래픽 장치에서 우주 시설 셰이더를 사용할 수 없어 기존 시설을 표시합니다.", this);
                return;
            }
            spaceFacilityProperties = new MaterialPropertyBlock();
            spaceFacilityMeshProperties = new MaterialPropertyBlock();
        }

        private float SpaceFacilityVisualY(float x, float z, float seconds)
        {
            // 자기권과 원시핵이 같은 좌표를 쓰면 GPU와 화면 표식의 위상도 같다.
            float phase = seconds * (2 * Mathf.PI) / SpaceHoverPeriod + x * .071f + z * .093f;
            return spaceFacilityHeight + Mathf.Sin(phase) * SpaceHoverAmplitude;
        }

        private float SpaceFacilityVisualRadius(BuildingKind kind, float radius)
        {
            float scale = kind switch
            {
                BuildingKind.Collector => Mathf.Clamp(spaceFacilityCollectorScale, 1f, 1.6f),
                BuildingKind.NatureForge => Mathf.Clamp(spaceFacilityNatureScale, 1f, 1.6f),
                BuildingKind.NatureTower or BuildingKind.EnergyTower => Mathf.Clamp(spaceFacilityTowerScale, 1f, 1.6f),
                BuildingKind.Dome => Mathf.Clamp(spaceFacilityShieldScale, .65f, 1f),
                _ => 1f
            };
            return radius * scale;
        }

        private static float SpaceFacilityTop(BuildingKind kind) => kind switch
        {
            BuildingKind.Base => 1.13f,
            BuildingKind.NatureForge => .89f,
            BuildingKind.EnergyForge => 1.16f,
            BuildingKind.Collector => 1.02f,
            BuildingKind.Dome => 1f,
            _ => .94f
        };

        private bool TryGetSpaceFacilityModel(BuildingKind kind, out FacilityModelCatalog.Model model)
        {
            model = null;
            return spaceFacilityModels != null && spaceFacilityModels.TryGet(kind, out model);
        }

        private static float SpaceModelScale(FacilityModelCatalog.Model model, float radius) =>
            radius / Mathf.Max(model.HorizontalRadius, model.Height * .5f / SpaceFacilityTop(model.Kind));

        private void SpaceFacilityVerticalExtents(BuildingKind kind, float radius, out float top, out float bottom)
        {
            if (TryGetSpaceFacilityModel(kind, out var model))
            {
                top = bottom = model.Height * .5f * SpaceModelScale(model, radius);
                return;
            }
            top = SpaceFacilityTop(kind) * radius;
            bottom = SpaceFacilityHalfHeight * radius;
        }

        private void DrawSpaceFacilityModel(FacilityModelCatalog.Model model, Vector3 center, float radius,
            float seconds, Color team, float opacity, bool active, int element, float pulse)
        {
            var properties = spaceFacilityMeshProperties;
            properties.Clear();
            var overlay = team.linear;
            overlay.a = active ? 0 : .62f;
            properties.SetVector(TeamColor, overlay);
            properties.SetFloat(Opacity, opacity);
            Color emission = Color.clear;
            if (active && model.Kind == BuildingKind.Collector)
                emission = collectorArrivalGlow * (.04f + pulse);
            else if (active && IsTower(model.Kind) && ValidElement(element))
                emission = profiles[element].Tint.linear * .18f;

            center.y = SpaceFacilityVisualY(center.x, center.z, seconds);
            float phase = Mathf.Repeat(center.x * .041f + center.z * .027f, 1f);
            properties.SetVector(SpaceSurfaceState, new Vector4(seconds, active ? 1 : 0, phase, pulse));
            properties.SetVector(SpaceSurfaceAnchor, new Vector4(center.x, center.y, center.z, 1 / radius));
            if (active && IsTower(model.Kind) && ValidElement(element))
                properties.SetColor(SpaceSurfaceCoreTint, SpaceFacilityEnergyColor(model, element));
            properties.SetVector(FacilityEmission, emission);
            properties.SetVector(FacilityEmissionCenter,
                new Vector4(center.x, center.y + radius * .16f, center.z, radius * .62f));
            float scale = SpaceModelScale(model, radius);
            center.y -= model.Height * scale * .5f;
            Matrix4x4 placement = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * scale);
            foreach (var part in model.Parts)
                DrawOne(part.Mesh, part.Material, placement * part.LocalMatrix, properties, part.Submesh);
        }

        private Color SpaceFacilityEnergyColor(FacilityModelCatalog.Model model, int element)
        {
            var material = model.Parts[0].Material;
            Color color = material.HasProperty(SpaceSurfaceCoreTint) ? material.GetColor(SpaceSurfaceCoreTint) : Color.cyan;
            if (!IsTower(model.Kind) || !ValidElement(element)) return color;
            Color elementColor = profiles[element].Tint;
            float boost = color.maxColorComponent / Mathf.Max(.01f, elementColor.maxColorComponent);
            return Color.Lerp(color, elementColor * boost, .43f);
        }

        private void DrawSpaceFacility(BuildingKind kind, Vector3 center, float radius, float seconds,
            Color team, float opacity, bool active, int element, float pulse = 0)
        {
            if (radius <= 0 || opacity <= 0) return;
            radius = SpaceFacilityVisualRadius(kind, radius);
            bool modeled = TryGetSpaceFacilityModel(kind, out var model);
            bool accents = modeled && active && spaceFacilityAccents != null
                && kind is BuildingKind.Collector or BuildingKind.EnergyForge or BuildingKind.NatureTower or BuildingKind.EnergyTower;
            if (modeled)
            {
                DrawSpaceFacilityModel(model, center, radius, seconds, team, opacity, active, element, pulse);
                if (kind != BuildingKind.NatureForge && kind != BuildingKind.Base && !accents) return;
            }
            center.y = spaceFacilityHeight;
            var properties = spaceFacilityProperties;
            properties.SetVector(SpaceCenterRadius, new Vector4(center.x, center.y, center.z, radius));
            properties.SetVector(SpaceSettings, new Vector4(seconds, SpaceHoverAmplitude, SpaceHoverPeriod, opacity));
            properties.SetFloat(SpaceKind, (float)kind);
            properties.SetVector(SpaceTeam, team.linear);
            Color core = ValidElement(element) ? profiles[element].Tint : new Color(.68f, .44f, 1);
            properties.SetVector(SpaceElement, core.linear);
            var activity = new Vector4(active ? 1 : 0, pulse, element >= 0 && element == lightningIndex ? 1 : 0, 0);

            var extent = new Vector3(SpaceFacilityHalfWidth * radius,
                SpaceFacilityHalfHeight * radius + SpaceHoverAmplitude, SpaceFacilityHalfWidth * radius);
            bool dome = kind == BuildingKind.Dome;
            var render = new RenderParams(dome ? spaceFacilityShield : spaceFacilityBody)
            {
                camera = targetCamera,
                layer = gameObject.layer,
                worldBounds = new Bounds(center, extent * 2),
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off
            };
            if (dome)
            {
                // 뒤쪽 자력선은 별도 깊이를 써서 앞에 있는 원시핵과 원소에 가려진다.
                activity.w = 1;
                properties.SetVector(SpaceActivity, activity);
                SubmitSpaceFacility(render);
                activity.w = 0;
            }
            properties.SetVector(SpaceActivity, activity);
            if (!modeled || kind == BuildingKind.Base)
            {
                if (modeled)
                {
                    activity.w = 2;
                    properties.SetVector(SpaceActivity, activity);
                }
                SubmitSpaceFacility(render);
            }
            if (kind == BuildingKind.NatureForge)
            {
                render.material = spaceFacilityVortex;
                SubmitSpaceFacility(render);
            }
            if (accents)
            {
                render.material = spaceFacilityAccents;
                SubmitSpaceFacility(render);
            }
        }

        private void SubmitSpaceFacility(RenderParams render)
        {
            Graphics.RenderPrimitives(render, MeshTopology.Triangles, 36);
#if UNITY_EDITOR
            foreach (var camera in sceneViewCameras)
            {
                render.camera = camera;
                Graphics.RenderPrimitives(render, MeshTopology.Triangles, 36);
            }
#endif
        }
    }
}
