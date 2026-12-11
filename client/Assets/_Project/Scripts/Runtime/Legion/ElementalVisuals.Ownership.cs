using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>원소 본체를 유지하면서 소유 색별 링과 건물 배치를 재사용한다.</summary>
    public sealed partial class ElementalVisuals
    {
        [SerializeField, Range(.06f, .4f), Tooltip("유닛 바닥 링의 두께입니다. 외반경을 유지하고 안쪽으로 넓힙니다(외반경 대비 비율).")]
        private float unitRingThickness = .08f;
        [SerializeField, Tooltip("원소 소유 링에 체력을 호로 표시하는 머티리얼입니다. 비우면 체력 없이 기본 소유 링을 그립니다.")]
        private Material unitHealthRing;
        [SerializeField, Range(.005f, .05f), Tooltip("건설 범위와 건물 소속 링의 두께입니다(반경 대비 비율).")]
        private float constructionRangeThickness = .01f;
        [SerializeField, Tooltip("건설 가능한 지면 범위 테두리의 색입니다.")]
        private Color constructionRangeTint = new Color(.3f, .92f, .78f);
        [SerializeField, Range(0, .4f), Tooltip("건설 범위 안쪽 지면의 불투명도입니다.")]
        private float constructionFillOpacity = .12f;
        private const int OwnershipStart = Projectiles + 14, OwnershipKinds = 7;
        private const int OwnerRing = 0, OwnerGhostRing = 1, OwnerBuilding = 2, OwnerGhostBuilding = 3, OwnerDome = 4,
            OwnerUnitRing = 5, OwnerGhostUnitRing = 6, OwnerUnfinished = 7;
        private static readonly int RingLost = Shader.PropertyToID("_RingLost");
        private static readonly int RingTrail = Shader.PropertyToID("_RingTrail");
        private readonly PlayerColorCache ownerColors = new PlayerColorCache();
        // 그룹별 유닛 링의 잃은 체력 비율. 행렬 배열과 같은 순서·용량을 유지한다.
        private float[][] unitRingLost;
        // 그룹별 방금 깎인 체력(고스트) 비율. unitRingLost와 같은 순서·용량을 유지한다.
        private float[][] unitRingTrail;
        private readonly float[] drawRingLost = new float[1023];
        private readonly float[] drawRingTrail = new float[1023];
        private MaterialPropertyBlock[][] ownershipProperties;
        private Mesh unitOwnershipRing;
        private Mesh constructionRangeFill, constructionRangeOutline;
        // 지도 경계로 잘라 그리는 건설 범위 전용 메시. 본진·반경·지도 크기가 바뀔 때만 정점을 다시 쓴다.
        private Mesh clippedRangeFill, clippedRangeOutline;
        private Vector3[] clippedRangeVertices;
        private Vector2[] clippedRangeUv;
        private Vector4 clippedRangeKey = new Vector4(float.NaN, 0, 0, 0);
        private MaterialPropertyBlock constructionFillProperties, constructionOutlineProperties;

        private void InitializeOwnership()
        {
            ReleaseOwnership();
            unitOwnershipRing = CreateGroundRing(1 - Mathf.Clamp(unitRingThickness, .06f, .4f), "Unit ownership ring runtime");
            constructionRangeFill = CreateGroundRing(0, "Construction range fill runtime");
            constructionRangeOutline = CreateGroundRing(1 - Mathf.Clamp(constructionRangeThickness, .005f, .05f), "Construction range outline runtime");
            constructionFillProperties = new MaterialPropertyBlock();
            var fillTint = constructionRangeTint;
            fillTint.a = constructionFillOpacity;
            constructionFillProperties.SetColor(BaseColor, fillTint);
            // 범위 효과용 반투명 재질에서 반응 무늬를 빼고 바닥 색이 보이게 한다.
            constructionFillProperties.SetTexture("_BaseMap", Texture2D.whiteTexture);
            constructionOutlineProperties = new MaterialPropertyBlock();
            ownershipProperties = new MaterialPropertyBlock[PlayerPalette.Count + 1][];
            for (int slot = 0; slot < ownershipProperties.Length; slot++)
            {
                var properties = new MaterialPropertyBlock[OwnershipKinds + 1];
                ownershipProperties[slot] = properties;
                Color tint = PlayerColors.Get(slot);
                for (int kind = 0; kind < properties.Length; kind++)
                {
                    Material source = kind == OwnerRing || kind == OwnerUnitRing ? ownership[0] :
                        kind == OwnerGhostRing || kind == OwnerGhostUnitRing || kind == OwnerDome ? profiles[lightIndex].Body : profiles[crystalIndex].Body;
                    float opacity = kind == OwnerGhostRing || kind == OwnerGhostUnitRing || kind == OwnerGhostBuilding ? ghostOpacity :
                        kind == OwnerDome ? ghostOpacity * .5f : kind == OwnerUnfinished ? unfinishedOpacity :
                        source.HasProperty(Opacity) ? source.GetFloat(Opacity) : 1;
                    var block = Spectral(opacity);
                    if (kind == OwnerBuilding && source.HasProperty(ElementStyle)) block.SetFloat(ElementStyle, source.GetFloat(ElementStyle));
                    Color baseTint = tint;
                    if (source.HasProperty(BaseColor)) baseTint.a = source.GetColor(BaseColor).a;
                    block.SetColor(BaseColor, baseTint);
                    if (kind != OwnerBuilding && kind != OwnerGhostBuilding && kind != OwnerUnfinished)
                        block.SetColor(SecondColor, tint);
                    block.SetFloat("_OwnershipTint", 1);
                    properties[kind] = block;
                }
            }
        }

        private static Mesh CreateGroundRing(float innerRadius, string meshName)
        {
            const int segments = 64;
            int indicesPerSegment = innerRadius > 0 ? 6 : 3;
            var vertices = new Vector3[(segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var tangents = new Vector4[vertices.Length];
            var colors = new Color32[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * indicesPerSegment];
            for (int index = 0; index <= segments; index++)
            {
                float angle = index * Mathf.PI * 2 / segments;
                int outer = index * 2;
                vertices[outer] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[outer + 1] = vertices[outer] * innerRadius;
                for (int side = 0; side < 2; side++)
                {
                    int vertex = outer + side;
                    normals[vertex] = Vector3.up;
                    tangents[vertex] = new Vector4(1, 0, 0, -1);
                    colors[vertex] = new Color32(255, 255, 255, 255);
                    uv[vertex] = new Vector2(vertices[vertex].x * .5f + .5f, vertices[vertex].z * .5f + .5f);
                }
                if (index == segments) continue;
                int at = index * indicesPerSegment;
                triangles[at] = outer; triangles[at + 1] = outer + 1; triangles[at + 2] = outer + 2;
                if (indicesPerSegment == 6)
                {
                    triangles[at + 3] = outer + 1; triangles[at + 4] = outer + 3; triangles[at + 5] = outer + 2;
                }
            }
            var mesh = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents;
            mesh.colors32 = colors; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>본진 건설 범위를 그린다. 서버(ConstructionSystem.Build)는 시설이 지도 안([0, mapSize])에
        /// 들어와야 지을 수 있으므로, 원을 지도 사각형으로 잘라 실제로 지을 수 있는 곳만 보인다.</summary>
        internal void RenderConstructionRange(System.Numerics.Vector2 origin, float radius, float mapSize)
        {
            if (constructionRangeFill == null || radius <= 0) return;
            UpdateClippedRange(origin, radius, mapSize);
            var center = new Vector3(origin.X, .07f, origin.Y);
            DrawOne(clippedRangeFill, reactions[0], Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * radius), constructionFillProperties);
            center.y = .09f;
            constructionOutlineProperties.SetColor(BaseColor, constructionRangeTint);
            DrawOne(clippedRangeOutline, ownership[0], Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * radius), constructionOutlineProperties);
        }

        private void UpdateClippedRange(System.Numerics.Vector2 origin, float radius, float mapSize)
        {
            var key = new Vector4(origin.X, origin.Y, radius, mapSize);
            if (clippedRangeFill != null && key == clippedRangeKey) return;
            clippedRangeKey = key;
            float inset = Mathf.Clamp(constructionRangeThickness, .005f, .05f);
            if (clippedRangeFill == null)
            {
                clippedRangeFill = CreateGroundRing(0, "Construction range clipped fill runtime");
                clippedRangeOutline = CreateGroundRing(1 - inset, "Construction range clipped outline runtime");
                clippedRangeVertices = clippedRangeFill.vertices;
                clippedRangeUv = new Vector2[clippedRangeVertices.Length];
            }
            // 지도 사각형을 범위 원의 단위 좌표(중심 0, 반경 1)로 옮긴다. 지도 밖이면 경계로 당긴다.
            var min = new Vector2(-origin.X / radius, -origin.Y / radius);
            var max = new Vector2((mapSize - origin.X) / radius, (mapSize - origin.Y) / radius);
            WriteClippedRing(clippedRangeFill, 0, min, max, 0);
            WriteClippedRing(clippedRangeOutline, 1 - inset, min, max, inset);
        }

        // CreateGroundRing과 같은 정점 순서(바깥, 안쪽 반복)로 원 위 점을 사각형 안으로 당긴다.
        // 테두리는 안쪽 점을 두께만큼 더 들어간 사각형으로 당겨 지도 경계를 따라서도 같은 두께로 보인다.
        private void WriteClippedRing(Mesh mesh, float innerRadius, Vector2 min, Vector2 max, float inset)
        {
            int segments = clippedRangeVertices.Length / 2 - 1;
            Vector2 innerMin = Vector2.Min(min + Vector2.one * inset, Vector2.zero);
            Vector2 innerMax = Vector2.Max(max - Vector2.one * inset, Vector2.zero);
            innerMin = Vector2.Max(innerMin, min); innerMax = Vector2.Min(innerMax, max);
            for (int index = 0; index <= segments; index++)
            {
                float angle = index * Mathf.PI * 2 / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 outer = Vector2.Min(Vector2.Max(direction, min), max);
                Vector2 inner = Vector2.Min(Vector2.Max(direction * innerRadius, innerMin), innerMax);
                clippedRangeVertices[index * 2] = new Vector3(outer.x, 0, outer.y);
                clippedRangeVertices[index * 2 + 1] = new Vector3(inner.x, 0, inner.y);
            }
            for (int index = 0; index < clippedRangeVertices.Length; index++)
                clippedRangeUv[index] = new Vector2(clippedRangeVertices[index].x * .5f + .5f, clippedRangeVertices[index].z * .5f + .5f);
            mesh.vertices = clippedRangeVertices;
            mesh.uv = clippedRangeUv;
            mesh.RecalculateBounds();
        }

        private void DrawConstructionOutline(Vector3 center, float radius, Color tint)
        {
            constructionOutlineProperties.SetColor(BaseColor, tint);
            DrawOne(ring, ownership[0], Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * radius), constructionOutlineProperties);
        }

        /// <param name="trail">방금 깎여 고스트로 남은 체력 비율(최대 체력 대비)이다. 0이면 고스트가 없다.</param>
        private void AddUnitOwnership(int owner, bool ghost, Matrix4x4 matrix, float health, float trail = 0)
        {
            int group = AddOwnership(owner, ghost ? OwnerGhostUnitRing : OwnerUnitRing, matrix);
            if (ghost) return;
            unitRingLost ??= new float[matrices.Length][];
            unitRingTrail ??= new float[matrices.Length][];
            float[] lost = unitRingLost[group];
            if (lost == null || lost.Length < matrices[group].Length)
            {
                Array.Resize(ref unitRingLost[group], matrices[group].Length);
                Array.Resize(ref unitRingTrail[group], matrices[group].Length);
            }
            int index = counts[group] - 1;
            unitRingLost[group][index] = 1f - Mathf.Clamp01(health);
            unitRingTrail[group][index] = Mathf.Clamp01(trail);
        }

        private void ReleaseOwnership()
        {
            if (unitOwnershipRing != null)
            {
                if (Application.isPlaying) Destroy(unitOwnershipRing);
                else DestroyImmediate(unitOwnershipRing);
            }
            if (constructionRangeFill != null)
            {
                if (Application.isPlaying) Destroy(constructionRangeFill);
                else DestroyImmediate(constructionRangeFill);
            }
            if (constructionRangeOutline != null)
            {
                if (Application.isPlaying) Destroy(constructionRangeOutline);
                else DestroyImmediate(constructionRangeOutline);
            }
            foreach (Mesh clipped in new[] { clippedRangeFill, clippedRangeOutline })
            {
                if (clipped == null) continue;
                if (Application.isPlaying) Destroy(clipped);
                else DestroyImmediate(clipped);
            }
            clippedRangeFill = clippedRangeOutline = null;
            clippedRangeVertices = null;
            clippedRangeUv = null;
            clippedRangeKey = new Vector4(float.NaN, 0, 0, 0);
            unitOwnershipRing = null;
            constructionRangeFill = null;
            constructionRangeOutline = null;
            constructionFillProperties = constructionOutlineProperties = null;
            ownershipProperties = null;
            unitRingLost = null;
            unitRingTrail = null;
        }

        private int AddOwnership(int owner, int kind, Matrix4x4 matrix)
        {
            int group = OwnershipStart + ownerColors.Slot(owner) * OwnershipKinds + kind;
            int count = counts[group];
            if (count == matrices[group].Length)
            {
                int limit = kind == OwnerRing ? Protocol.MaxUnits * 2 + GameplayCodec.MaxBuildings :
                    kind == OwnerGhostRing ? Protocol.MaxUnits + GameplayCodec.MaxBuildings :
                    kind == OwnerUnitRing || kind == OwnerGhostUnitRing ? Protocol.MaxUnits : GameplayCodec.MaxBuildings;
                if (count >= limit) throw new InvalidOperationException("소유 색 배치가 관측 개수 상한을 초과했습니다.");
                Array.Resize(ref matrices[group], Math.Min(limit, count * 2));
            }
            matrices[group][count] = matrix;
            counts[group] = count + 1;
            return group;
        }

        // 유닛마다 잃은 체력을 인스턴스 값으로 넘겨 소유 색 링 하나로 소속과 체력을 함께 표시한다.
        private void DrawUnitHealthRings(int group, MaterialPropertyBlock properties)
        {
            if (unitHealthRing == null || unitRingLost?[group] == null)
            {
                DrawBatch(unitOwnershipRing, ownership[0], group, properties);
                return;
            }
            int limit = counts[group];
            for (int offset = 0; offset < limit; offset += draw.Length)
            {
                int count = Math.Min(draw.Length, limit - offset);
                Array.Copy(matrices[group], offset, draw, 0, count);
                Array.Copy(unitRingLost[group], offset, drawRingLost, 0, count);
                Array.Copy(unitRingTrail[group], offset, drawRingTrail, 0, count);
                properties.SetFloatArray(RingLost, drawRingLost);
                properties.SetFloatArray(RingTrail, drawRingTrail);
                Graphics.DrawMeshInstanced(unitOwnershipRing, 0, unitHealthRing, draw, count, properties,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, targetCamera);
#if UNITY_EDITOR
                foreach (var camera in sceneViewCameras)
                    Graphics.DrawMeshInstanced(unitOwnershipRing, 0, unitHealthRing, draw, count, properties,
                        UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, camera);
#endif
            }
        }

        private void DrawOwnership()
        {
            for (int slot = 0; slot < ownershipProperties.Length; slot++)
            {
                int group = OwnershipStart + slot * OwnershipKinds;
                MaterialPropertyBlock[] properties = ownershipProperties[slot];
                DrawBatch(constructionRangeOutline, ownership[0], group + OwnerRing, properties[OwnerRing]);
                DrawBatch(constructionRangeOutline, profiles[lightIndex].Body, group + OwnerGhostRing, properties[OwnerGhostRing]);
                DrawBatch(crystal, profiles[crystalIndex].Body, group + OwnerBuilding, properties[OwnerBuilding]);
                DrawBatch(crystal, profiles[crystalIndex].Body, group + OwnerGhostBuilding, properties[OwnerGhostBuilding]);
                DrawBatch(domeMesh, profiles[lightIndex].Body, group + OwnerDome, domeProperties);
                DrawUnitHealthRings(group + OwnerUnitRing, properties[OwnerUnitRing]);
                DrawBatch(unitOwnershipRing, profiles[lightIndex].Body, group + OwnerGhostUnitRing, properties[OwnerGhostUnitRing]);
            }
        }
    }
}
