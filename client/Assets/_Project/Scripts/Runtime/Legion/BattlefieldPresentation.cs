using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    /// <summary>판정과 무관한 전장 지면·외곽 암석·조명만 소유한다.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class BattlefieldPresentation : MonoBehaviour
    {
        [Header("전장 표면")]
        [SerializeField, Tooltip("현무암 표면과 젖은 부분을 표시하는 전용 재질입니다.")] private Material groundMaterial;
        [SerializeField, Tooltip("월드 배치가 있는 전장에 적용할 화산재와 식은 현무암 재질입니다.")] private Material volcanicGroundMaterial;
        [SerializeField, Tooltip("외곽 암석에 사용할 전용 재질입니다.")] private Material rockMaterial;
        [SerializeField, Range(16, 192), Tooltip("지면 한 변의 최대 분할 수입니다. 초기화 때만 메시를 만듭니다.")] private int groundSegments = 128;
        [SerializeField, Range(0, 96), Tooltip("맵 외곽에만 표시할 낮은 장식 암석 수입니다. 충돌체는 만들지 않습니다.")] private int borderRockCount = 64;
        [SerializeField, Range(.2f, 4), Tooltip("외곽 암석의 대표 반경(m)입니다.")] private float borderRockRadius = 1.6f;
        [SerializeField, Tooltip("전장 표현을 재현할 난수 시드입니다. 게임 난수와 무관합니다.")] private int decorationSeed = 104729;
        [Header("매몰된 현무암 조각")]
        [SerializeField, Tooltip("바닥과 같은 색 계열로 매몰된 암편을 표시할 재질입니다.")] private Material buriedRockMaterial;
        [SerializeField, Range(24, 100), Tooltip("장식 군집을 배치하는 기준 간격(m)입니다. 일부 칸은 비워 둡니다.")] private float shardSpacing = 46;
        [SerializeField, Range(.4f, 4), Tooltip("낮게 묻힌 암판의 대표 길이(m)입니다.")] private float shardLength = 2.4f;
        [SerializeField, Range(.02f, .2f), Tooltip("통행을 가리지 않는 장식 조각의 최대 높이(m)입니다.")] private float shardHeight = .13f;
        [SerializeField, Range(8, 36), Tooltip("모든 정착 후보 주변에 동일하게 비워 두는 표현 여유(m)입니다.")] private float shardSettlementClearance = 19;
        [Header("전용 조명")]
        [SerializeField, Tooltip("암석의 위쪽 면을 읽는 약간 따뜻한 주광입니다.")] private Color keyColor = new Color(1, .9f, .76f);
        [SerializeField, Range(0, 3), Tooltip("전용 주광의 밝기입니다. 기존 씬 조명은 변경하지 않습니다.")] private float keyIntensity = 1.25f;
        [SerializeField, Tooltip("주광의 회전 각도입니다.")] private Vector3 keyEuler = new Vector3(48, -32, 0);
        [SerializeField, Tooltip("그늘에서 윤곽을 읽는 차가운 보조광입니다.")] private Color fillColor = new Color(.39f, .6f, .86f);
        [SerializeField, Range(0, 1), Tooltip("그림자를 만들지 않는 보조광의 밝기입니다.")] private float fillIntensity = .24f;
        [SerializeField, Range(0, 1), Tooltip("주광 그림자의 어두운 정도입니다.")] private float shadowStrength = .8f;

        private GameObject runtimeRoot;
        private Mesh groundMesh;
        private Mesh rockMesh;
        private Mesh shardMesh;
        private WorldMapLayout initializedLayout;
        private float initializedSize;
        private UnityEngine.Camera initializedCamera;

        public Material GroundMaterial => groundMaterial;

        /// <summary>서버 규칙에서 받은 맵 한 변 길이(m)로 [0, mapSize] 지면을 만든다. 카메라 설정은 변경하지 않는다.</summary>
        public void Initialize(UnityEngine.Camera camera, float mapSize, WorldMapLayout layout = null)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            if (!float.IsFinite(mapSize) || mapSize <= 0) throw new ArgumentOutOfRangeException(nameof(mapSize));
            if (groundMaterial == null || rockMaterial == null)
                throw new InvalidOperationException("BattlefieldPresentation의 groundMaterial과 rockMaterial을 연결하세요.");
            if (layout != null && (volcanicGroundMaterial == null || buriedRockMaterial == null))
                throw new InvalidOperationException("BattlefieldPresentation의 volcanicGroundMaterial과 buriedRockMaterial을 연결하세요.");
            if (runtimeRoot != null && initializedSize == mapSize && initializedCamera == camera && initializedLayout == layout) return;
            Release();
            initializedCamera = camera;
            initializedSize = mapSize;
            initializedLayout = layout;
            runtimeRoot = new GameObject("Battlefield presentation") { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
            // 서버의 XZ 월드 좌표와 일치시키며 프리팹 루트의 변환에 영향을 받지 않는다.
            runtimeRoot.transform.SetParent(transform, true);
            groundMesh = BuildGround(mapSize);
            AddSurface("Basalt ground", groundMesh, layout != null ? volcanicGroundMaterial : groundMaterial, false);
            if (borderRockCount > 0)
            {
                rockMesh = BuildBorderRocks(mapSize);
                AddSurface("Border basalt", rockMesh, rockMaterial, true);
            }
            if (layout != null)
            {
                shardMesh = BuildBuriedShards(mapSize, layout);
                AddSurface("Buried basalt fragments", shardMesh, buriedRockMaterial, false);
            }
            AddLight("Battlefield key", keyColor, keyIntensity, keyEuler, true);
            AddLight("Battlefield fill", fillColor, fillIntensity, new Vector3(32, 145, 0), false);
        }

        /// <summary>생성한 표시물만 정리하고 빌려 쓴 재질·카메라·기존 조명은 유지한다.</summary>
        public void Release()
        {
            if (runtimeRoot != null)
            {
                runtimeRoot.SetActive(false);
                ReleaseObject(runtimeRoot);
            }
            ReleaseObject(groundMesh);
            ReleaseObject(rockMesh);
            ReleaseObject(shardMesh);
            runtimeRoot = null;
            groundMesh = null;
            rockMesh = null;
            shardMesh = null;
            initializedLayout = null;
            initializedCamera = null;
            initializedSize = 0;
        }

        private void OnDisable() => Release();
        private void OnDestroy() => Release();

        private void AddSurface(string label, Mesh mesh, Material material, bool castShadows)
        {
            var surface = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)) { layer = gameObject.layer };
            surface.transform.SetParent(runtimeRoot.transform, false);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.receiveShadows = true;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        private void AddLight(string label, Color color, float intensity, Vector3 euler, bool shadows)
        {
            if (intensity <= 0) return;
            var source = new GameObject(label, typeof(Light)) { layer = gameObject.layer };
            source.transform.SetParent(runtimeRoot.transform, false);
            source.transform.rotation = Quaternion.Euler(euler);
            var light = source.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = Mathf.Max(0, intensity);
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = Mathf.Clamp01(shadowStrength);
            light.shadowBias = .035f;
            light.shadowNormalBias = .15f;
        }

        private Mesh BuildGround(float size)
        {
            int count = Mathf.Clamp(groundSegments, 16, 192);
            var vertices = new Vector3[(count + 1) * (count + 1)];
            var uv = new Vector2[vertices.Length];
            var indices = new int[count * count * 6];
            for (int z = 0; z <= count; z++)
            for (int x = 0; x <= count; x++)
            {
                int index = z * (count + 1) + x;
                float px = size * x / count, pz = size * z / count;
                vertices[index] = new Vector3(px, 0, pz);
                uv[index] = new Vector2(px, pz);
                if (x == count || z == count) continue;
                int triangle = (z * count + x) * 6;
                indices[triangle] = index;
                indices[triangle + 1] = index + count + 1;
                indices[triangle + 2] = index + 1;
                indices[triangle + 3] = index + 1;
                indices[triangle + 4] = index + count + 1;
                indices[triangle + 5] = index + count + 2;
            }
            var mesh = new Mesh { name = "Battlefield ground runtime", hideFlags = HideFlags.DontSave };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildBorderRocks(float size)
        {
            var random = new System.Random(decorationSeed);
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            int count = Mathf.Clamp(borderRockCount, 0, 96);
            for (int rock = 0; rock < count; rock++)
            {
                float radius = Mathf.Clamp(borderRockRadius, .2f, 4) * (.55f + (float)random.NextDouble() * .75f);
                radius = Mathf.Min(radius, size * .025f);
                float along = radius + (size - radius * 2) * (float)random.NextDouble();
                float edge = -radius * 1.4f;
                Vector3 center = (rock % 4) switch
                {
                    0 => new Vector3(along, 0, edge),
                    1 => new Vector3(size - edge, 0, along),
                    2 => new Vector3(along, 0, size - edge),
                    _ => new Vector3(edge, 0, along)
                };
                var ring = new Vector3[6];
                for (int side = 0; side < 6; side++)
                {
                    float angle = (side + (float)random.NextDouble() * .3f) * Mathf.PI / 3;
                    float length = radius * (.65f + (float)random.NextDouble() * .3f);
                    ring[side] = center + new Vector3(Mathf.Cos(angle) * length, -.1f, Mathf.Sin(angle) * length);
                }
                Vector3 peak = center + new Vector3(radius * .13f, radius * (.25f + (float)random.NextDouble() * .4f), -radius * .16f);
                for (int side = 0; side < 6; side++)
                {
                    int first = vertices.Count;
                    vertices.Add(ring[side]); vertices.Add(peak); vertices.Add(ring[(side + 1) % 6]);
                    for (int index = first; index < first + 3; index++)
                    {
                        Vector3 point = vertices[index];
                        uv.Add(new Vector2(point.x, point.z));
                        indices.Add(index);
                    }
                }
            }
            var mesh = new Mesh { name = "Battlefield border runtime", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildBuriedShards(float size, WorldMapLayout layout)
        {
            var random = new System.Random(decorationSeed ^ 7919);
            var vertices = new List<Vector3>();
            var coordinates = new List<Vector2>();
            var indices = new List<int>();
            float spacing = Mathf.Clamp(shardSpacing, 24, 100);
            float length = Mathf.Clamp(shardLength, .4f, 4);
            float height = Mathf.Clamp(shardHeight, .02f, .2f);
            float margin = length * 4;
            for (float z = spacing * .5f; z < size - margin; z += spacing)
            for (float x = spacing * .5f; x < size - margin; x += spacing)
            {
                if (random.NextDouble() < .28) continue;
                var center = new Vector3(x + ((float)random.NextDouble() - .5f) * spacing * .65f, 0,
                    z + ((float)random.NextDouble() - .5f) * spacing * .65f);
                if (center.x < margin || center.z < margin || center.x > size-margin || center.z > size-margin) continue;
                bool clear = true;
                foreach (SettlementSite site in layout.SettlementSites)
                {
                    float radius = Mathf.Clamp(shardSettlementClearance, 8, 36) + length * 3;
                    if ((center-new Vector3(site.Position.X, 0, site.Position.Y)).sqrMagnitude < radius * radius ||
                        (center-new Vector3(site.LegionPosition.X, 0, site.LegionPosition.Y)).sqrMagnitude < radius * radius)
                    { clear = false; break; }
                }
                if (!clear) continue;
                float direction = (float)random.NextDouble() * Mathf.PI * 2;
                int fragments = random.Next(4, 8);
                for (int fragment = 0; fragment < fragments; fragment++)
                {
                    float angle = direction + ((float)random.NextDouble()-.5f)*.9f;
                    var axis = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    var across = new Vector3(-axis.z, 0, axis.x);
                    float scale = length * (.28f + (float)random.NextDouble()*.72f);
                    Vector3 position = center + axis * (((float)random.NextDouble()-.5f)*length*3) +
                        across * (((float)random.NextDouble()-.5f)*length*1.8f);
                    float rise = height * (.3f + (float)random.NextDouble()*.7f);
                    var lower = new Vector3[6];
                    var upper = new Vector3[6];
                    for (int side = 0; side < 6; side++)
                    {
                        float radians = side*Mathf.PI/3 + ((float)random.NextDouble()-.5f)*.23f;
                        Vector3 offset = axis*(Mathf.Cos(radians)*scale) +
                            across*(Mathf.Sin(radians)*scale*(.34f+(float)random.NextDouble()*.2f));
                        lower[side] = position + offset + Vector3.down*.035f;
                        upper[side] = position + offset*.87f + Vector3.up*(rise*(.58f+.26f*Mathf.Cos(radians)));
                    }
                    Vector3 top = position + Vector3.up*(rise*.68f);
                    for (int side = 0; side < 6; side++)
                    {
                        int next = (side+1)%6;
                        Triangle(top, upper[next], upper[side]);
                        Triangle(lower[side], upper[side], lower[next]);
                        Triangle(upper[side], upper[next], lower[next]);
                    }
                }
            }
            var mesh = new Mesh { name = "Buried basalt fragments runtime", hideFlags = HideFlags.DontSave };
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, coordinates); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;

            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                Add(a); Add(b); Add(c);
            }
            void Add(Vector3 point)
            {
                indices.Add(vertices.Count);
                vertices.Add(point);
                coordinates.Add(new Vector2(point.x, point.z));
            }
        }

        private static void ReleaseObject(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
