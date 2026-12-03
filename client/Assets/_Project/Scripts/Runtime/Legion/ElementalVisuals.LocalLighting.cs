using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    // 현재 관측되는 원소와 시설이 같은 점광원 예산을 공유한다.
    public sealed partial class ElementalVisuals
    {
        [SerializeField, Range(0, 8), Tooltip("바닥과 시설을 비추는 원소 점광원 개수의 상한입니다. 초기화할 때 적용합니다.")]
        private int maxLocalLights = 6;
        [SerializeField, Min(0), Tooltip("원소 점광원의 밝기입니다. 게임 판정에는 영향을 주지 않습니다.")]
        private float localLightIntensity = 1.2f;
        [SerializeField, Min(.1f), Tooltip("원소 점광원이 바닥과 주변 시설을 비추는 거리(m)입니다.")]
        private float localLightRange = 3.5f;
        [SerializeField, Min(0), Tooltip("가동 중인 우주 시설이 주변 표면에 비추는 점광원 밝기입니다.")]
        private float spaceFacilityLightIntensity = 1.45f;
        [SerializeField, Range(.5f, 2), Tooltip("우주 시설 외형 반경에 곱하는 점광원 도달 거리입니다.")]
        private float spaceFacilityLightRange = 1.3f;
        [SerializeField, Tooltip("점광원을 내는 원소의 발광색과 세기 배율입니다. 몸체 알베도가 아니라 실제 발광색을 씁니다. 초기화할 때 적용합니다.")]
        private LocalEmitter[] localEmitters =
        {
            new LocalEmitter("light", new Color(1f, .91f, .66f), 1f),
            new LocalEmitter("fire", new Color(1f, .45f, .12f), 1f),
            new LocalEmitter("lightning", new Color(.72f, .55f, 1f), 1f),
            new LocalEmitter("decay", new Color(.28f, 1f, .2f), .9f),
            new LocalEmitter("magnetism", new Color(.15f, .45f, 1f), .65f),
            new LocalEmitter("life", new Color(1f, .76f, .28f), .6f),
            new LocalEmitter("crystal", new Color(.68f, .3f, 1f), .35f),
            new LocalEmitter("water", new Color(.2f, .85f, 1f), .35f)
        };
        [SerializeField, Tooltip("모든 원소 본체가 함께 받는 키라이트 방향(표면에서 광원 쪽, 세계 공간)입니다. 기본은 왼쪽 위 앞입니다.")]
        private Vector3 elementKeyDirection = new Vector3(-.55f, .65f, -.5f);
        [SerializeField, ColorUsage(false), Tooltip("원소 키라이트 색입니다. 기본은 약 5200K의 따뜻한 중성광입니다.")]
        private Color elementKeyColor = new Color(1f, .894f, .808f);
        [SerializeField, Range(0, 4), Tooltip("원소 키라이트 세기입니다. 재질의 _KeyLightGain과 곱해집니다(흙·자기장 고체 표면).")]
        private float elementKeyIntensity = 1.1f;
        private static readonly int ElementKeyDirId = Shader.PropertyToID("_LegionElementKeyDir");
        private static readonly int ElementKeyColorId = Shader.PropertyToID("_LegionElementKeyColor");
        private const int LocalLightCapacity = 8;
        private readonly Light[] localLights = new Light[LocalLightCapacity];
        private readonly ObservedEntityId[] localLightSources = new ObservedEntityId[LocalLightCapacity];
        private readonly LocalLightCandidate[] localLightCandidates = new LocalLightCandidate[LocalLightCapacity];
        private Color[] localLightColors;
        private float[] localLightStrengths;

        [System.Serializable]
        private struct LocalEmitter
        {
            [Tooltip("공유 데이터의 원소 ID입니다.")] public string ElementId;
            [Tooltip("점광원 색입니다.")] public Color Color;
            [Range(0, 2), Tooltip("점광원 밝기와 선택 우선순위 배율입니다.")] public float Strength;

            public LocalEmitter(string elementId, Color color, float strength)
            {
                ElementId = elementId;
                Color = color;
                Strength = strength;
            }
        }

        private struct LocalLightCandidate
        {
            public ObservedEntityId Source;
            public Vector3 Position;
            public Color Color;
            public float Intensity;
            public float Range;
            public float Score;
        }

        /// <summary>원소 공용 키라이트 전역값을 셰이더에 넘긴다. 방향이 0이면 셰이더가 기본 방향을 쓴다.</summary>
        private void ApplyElementKeyLight()
        {
            Vector3 direction = elementKeyDirection.sqrMagnitude > 1e-6f ? elementKeyDirection.normalized : Vector3.zero;
            Shader.SetGlobalVector(ElementKeyDirId, direction);
            Shader.SetGlobalVector(ElementKeyColorId, (Vector4)(elementKeyColor.linear * elementKeyIntensity));
        }

        private void InitializeLocalLights()
        {
            maxLocalLights = Mathf.Clamp(maxLocalLights, 0, localLights.Length);
            localLightColors = new Color[profiles.Length];
            localLightStrengths = new float[profiles.Length];
            for (int element = 0; element < profiles.Length; element++)
            {
                string id = profiles[element].ElementId;
                foreach (LocalEmitter emitter in localEmitters)
                {
                    if (emitter.ElementId != id) continue;
                    localLightColors[element] = emitter.Color;
                    localLightStrengths[element] = Mathf.Max(0, emitter.Strength);
                    break;
                }
            }
            ClearLocalLights();
            for (int slot = 0; slot < localLights.Length; slot++)
            {
                var light = localLights[slot];
                if (light != null && (slot >= maxLocalLights || light.transform.parent != poolRoot.transform))
                {
                    if (Application.isPlaying) Destroy(light.gameObject); else DestroyImmediate(light.gameObject);
                    light = localLights[slot] = null;
                }
                if (slot >= maxLocalLights || light != null) continue;
                var go = new GameObject("Element Local Light " + slot);
                go.transform.SetParent(poolRoot.transform, false);
                light = localLights[slot] = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.enabled = false;
            }
        }

        private void UpdateLocalLights(int displayCount, int owner, QuantumPull pull)
        {
            if (localLightStrengths == null || targetCamera == null) { ClearLocalLights(); return; }
            Vector3 center = targetCamera.transform.position;
            var ray = targetCamera.ViewportPointToRay(new Vector3(.5f, .5f));
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance)) center = ray.GetPoint(distance);
            System.Array.Clear(localLightCandidates, 0, localLightCandidates.Length);
            int limit = Mathf.Clamp(maxLocalLights, 0, localLights.Length);
            if (limit == 0) { ClearLocalLights(); return; }
            for (int index = 0; index < displayCount && localLightIntensity > 0; index++)
            {
                ref DisplayUnit item = ref displayUnits[index];
                int element = item.Unit.Element;
                if (item.Unit.Ghost || (uint)element >= localLightStrengths.Length || localLightStrengths[element] <= 0) continue;
                bool pulled = pull.Affects(item.Unit, owner);
                float scale = pulled ? pull.UnitWarp(item.Unit).Scale : 1f;
                Vector3 position = pulled ? renderedUnitBounds[index].center : new Vector3(item.Position.X, bodyHeight, item.Position.Y);
                float dx = position.x - center.x, dz = position.z - center.z;
                OfferLocalLight(limit, new LocalLightCandidate
                {
                    Source = new ObservedEntityId(ObservedEntityKind.Unit, item.Unit.Id),
                    Position = position,
                    Color = localLightColors[element],
                    Intensity = localLightIntensity * localLightStrengths[element] * scale,
                    Range = Mathf.Max(.1f, localLightRange * scale),
                    Score = localLightStrengths[element] * scale / (1 + dx * dx + dz * dz)
                });
            }
            OfferSpaceFacilityLights(center, limit);
            for (int slot = 0; slot < localLights.Length; slot++)
            {
                var light = localLights[slot];
                var candidate = localLightCandidates[slot];
                localLightSources[slot] = candidate.Source;
                if (light == null) continue;
                if (candidate.Score <= 0) { light.enabled = false; continue; }
                light.transform.position = candidate.Position;
                light.color = candidate.Color;
                light.intensity = candidate.Intensity;
                light.range = candidate.Range;
                light.enabled = true;
            }
        }

        private void OfferLocalLight(int limit, LocalLightCandidate candidate)
        {
            int weakest = 0;
            for (int slot = 1; slot < limit; slot++)
                if (localLightCandidates[slot].Score < localLightCandidates[weakest].Score) weakest = slot;
            if (candidate.Score > localLightCandidates[weakest].Score)
                localLightCandidates[weakest] = candidate;
        }

        private void OfferSpaceFacilityLights(Vector3 focus, int limit)
        {
            if (!UseSpaceFacilities || spaceFacilityLightIntensity <= 0 || observation == null || !observation.SpatialReady) return;
            float seconds = Now;
            foreach (BuildingView building in observation.Buildings)
            {
                if (building.IsUnderConstruction || building.GhostEndTick > 0 || building.Health <= 0 || building.Radius <= 0
                    || !TryGetSpaceFacilityModel(building.Kind, out var model)) continue;
                float x = building.Position.X, z = building.Position.Y;
                QuantumTransform warp = FacilityEvacuationWarp(building);
                Vector3 center = warp.TransformPoint(new Vector3(x, 0, z));
                float dx = center.x - focus.x, dz = center.z - focus.z;
                float radius = SpaceFacilityVisualRadius(building.Kind, building.Radius);
                float visualRadius = warp.TransformSize(radius);
                float distanceSquared = dx * dx + dz * dz;
                float cutoff = Mathf.Max(20, visualRadius * 6);
                if (distanceSquared > cutoff * cutoff) continue;
                Color color = SpaceFacilityEnergyColor(model, building.TowerElement);
                float peak = color.maxColorComponent;
                if (peak <= .01f) continue;
                float offset = IsTower(building.Kind) ? .66f : .08f;
                float pulse = .85f + .15f * Mathf.Sin(seconds * 1.67f + building.Id * .73f);
                if (building.Kind == BuildingKind.Collector) pulse += CollectorGlow(building.Id, seconds) * .30f;
                float scale = warp.TransformSize(1f);
                OfferLocalLight(limit, new LocalLightCandidate
                {
                    Source = new ObservedEntityId(ObservedEntityKind.Building, building.Id),
                    Position = warp.TransformPoint(new Vector3(x, SpaceFacilityVisualY(x, z, seconds), z) +
                        FacilityRotation(building.Kind) * (Vector3.up * (offset * radius))),
                    Color = color / peak,
                    Intensity = spaceFacilityLightIntensity * pulse * scale,
                    Range = Mathf.Max(.1f, visualRadius * spaceFacilityLightRange),
                    Score = Mathf.Min(2, peak) * scale / (1 + distanceSquared / Mathf.Max(1, visualRadius * visualRadius))
                });
            }
        }

        private void ClearLocalLights()
        {
            for (int slot = 0; slot < localLights.Length; slot++)
            {
                if (localLights[slot] != null) localLights[slot].enabled = false;
                localLightSources[slot] = default;
            }
        }

        private void ForgetLocalLight(ObservedEntityId entity)
        {
            for (int slot = 0; slot < localLights.Length; slot++)
                if (localLightSources[slot].Equals(entity))
                {
                    if (localLights[slot] != null) localLights[slot].enabled = false;
                    localLightSources[slot] = default;
                }
        }
    }
}
