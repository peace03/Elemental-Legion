using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Sim;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Editor
{
    /// <summary>기존 장애물 원에 들어가는 화산 지형과 증기를 캡처용으로 소유한다.</summary>
    internal sealed class VolcanicBattlefieldGeometry : IDisposable
    {
        private const string MaterialFolder = "Assets/_Project/Materials/";
        private const string BoulderPath = "Assets/_Project/Art/VolcanicMeshes/BasaltBoulder.fbx";
        private const string BendPath = "Assets/_Project/Art/VolcanicMeshes/VolcanicBend.fbx";
        private const int ControlSegments = 64;
        private const int SurfaceSteps = 3;
        private const int Segments = ControlSegments * SurfaceSteps;
        private const int LeftLip = 8;
        private const int RightLip = LeftLip + 1;
        private const int Columns = 19;
        private const float LavaHeight = .18f;
        private const float RimHeight = -.16f;
        private const int BendSouthRow = 36 * SurfaceSteps;
        private const int BendNorthRow = 42 * SurfaceSteps;
        private const int BendWestColumn = 1;
        private const int BendEastColumn = 13;
        private const float BendSeamPositionTolerance = .02f;
        private const float BendSeamFlowTolerance = .02f;
        private const float BendSeamUTolerance = .001f;
        private static readonly Vector3 BendPivot = new Vector3(315f, 0f, 223.3f);
        private static readonly Vector2[] ChannelBends =
        {
            new Vector2(-1f, -.69f), new Vector2(-.52f, -.80f), new Vector2(-.33f, -.85f),
            new Vector2(-.21f, -.81f), new Vector2(-.07f, -.62f), new Vector2(.08f, -.78f),
            new Vector2(.21f, -.84f), new Vector2(.36f, -.69f), new Vector2(.50f, -.65f),
            new Vector2(.67f, -.81f), new Vector2(1f, -.78f)
        };

        private readonly GameObject root;
        private readonly List<Mesh> meshes = new List<Mesh>();
        private Material steam;
        internal int ScannedBankRockCount { get; private set; }
        internal int ScannedLedgeCount { get; private set; }

        private VolcanicBattlefieldGeometry(Transform parent)
        {
            root = new GameObject("Volcanic battlefield preview") { hideFlags = HideFlags.DontSave, layer = parent.gameObject.layer };
            root.transform.SetParent(parent, true);
        }

        /// <summary>월드 XZ(미터)에 맞춰 생성한다. 캡처가 끝나면 이 객체를 Dispose한다.</summary>
        internal static VolcanicBattlefieldGeometry Create(Transform parent, WorldMapLayout layout, bool sculptedBend = false)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            var geometry = new VolcanicBattlefieldGeometry(parent);
            try
            {
                if (sculptedBend) ValidateBendLayout(layout);
                if (layout.Obstacles.Count == 0) return geometry;

                Material lava = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "VolcanicLava.mat");
                Material bank = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "VolcanicBank.mat");
                if (bank == null) bank = AssetDatabase.LoadAssetAtPath<Material>(BattlefieldArtSetup.RockMaterialPath);
                if (lava == null || bank == null)
                    throw new InvalidOperationException("화산 지형의 용암과 암반 재질을 불러와야 합니다.");
                geometry.steam = CreateSteamMaterial();
                GameObject boulder = AssetDatabase.LoadAssetAtPath<GameObject>(BoulderPath);
                GameObject bend = sculptedBend ? AssetDatabase.LoadAssetAtPath<GameObject>(BendPath) : null;
                if (sculptedBend && bend == null)
                    throw new InvalidOperationException($"화산 물굽이 조각 모델이 없습니다. ({BendPath})");

                for (int index = 0; index < layout.Obstacles.Count; index++)
                    geometry.AddObstacle(layout.Obstacles[index], lava, bank, boulder, (uint)(137 + index * 23),
                        index == 0, index == 0 ? bend : null);
                return geometry;
            }
            catch
            {
                geometry.Dispose();
                throw;
            }
        }

        private static void ValidateBendLayout(WorldMapLayout layout)
        {
            if (layout.RetreatSites.Count != 2 || layout.Obstacles.Count == 0)
                throw new InvalidOperationException("화산 물굽이 조각 모델에는 2인용 장애물 배치가 필요합니다.");
            MapObstacle obstacle = layout.Obstacles[0];
            if (Mathf.Abs(obstacle.Position.X - 360f) > .002f || Mathf.Abs(obstacle.Position.Y - 201.6f) > .002f ||
                Mathf.Abs(obstacle.Radius - 65f) > .002f)
                throw new InvalidOperationException("화산 물굽이 조각 모델의 원 중심과 반경이 배치 계약과 다릅니다.");
        }

        public void Dispose()
        {
            if (root != null) Object.DestroyImmediate(root);
            foreach (Mesh mesh in meshes)
                if (mesh != null) Object.DestroyImmediate(mesh);
            meshes.Clear();
            if (steam != null) Object.DestroyImmediate(steam);
        }

        private static Material CreateSteamMaterial()
        {
            Material source = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "Elements/Reaction2.mat");
            Texture2D sheet = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/UnityTechnologies/ParticlePack/EffectExamples/Fire & Explosion Effects/Textures/SmokePuff01.tif");
            if (source == null || sheet == null)
                throw new InvalidOperationException("화산 프리뷰의 증기 원본 재질과 텍스처를 불러와야 합니다.");
            var material = new Material(source) { name = "Volcanic preview steam", hideFlags = HideFlags.DontSave };
            material.SetTexture("_BaseMap", sheet);
            material.SetColor("_BaseColor", new Color(1.26f, 1.17f, 1.06f));
            return material;
        }

        private void AddObstacle(MapObstacle obstacle, Material lava, Material bank, GameObject boulder, uint steamSeed,
            bool lightForCapture, GameObject bend)
        {
            var rows = new Vector3[Segments + 1, Columns];
            var distances = new float[Segments + 1];
            float radius = obstacle.Radius;
            float heightScale = Mathf.Min(radius / 65f, 1f);
            Vector3 previousCenter = default;
            for (int row = 0; row <= Segments; row++)
            {
                float angle = Mathf.PI * (row / (float)Segments - .5f);
                float north = Mathf.Sin(angle);
                float halfWidth = row == 0 || row == Segments ? 0f : Mathf.Cos(angle) * radius;
                float heightBlend = Mathf.Clamp01(halfWidth / (.08f * radius));
                float z = obstacle.Position.Y + north * radius;
                float channelTaper = Mathf.Clamp01((.88f - Mathf.Abs(north)) / .24f);
                float edgeNoise = Noise(north * 13f, 3f);
                float leftReach = halfWidth * (.077f + .027f * edgeNoise) * channelTaper;
                float rightReach = halfWidth * (.104f + .038f * Noise(north * 10f, 17f)) * channelTaper;
                float channelCenter = halfWidth * (BendAt(north) + .021f * edgeNoise);
                channelCenter = Mathf.Max(channelCenter, -.943f * halfWidth + leftReach);
                float leftLip = channelCenter - leftReach;
                float rightLip = channelCenter + rightReach;
                float leftCrest = Noise(north * 8f, 11f) * .95f + Noise(north * 22f, 7f) * .43f;
                float rightCrest = Noise(north * 7f, 5f) * 1.65f + Noise(north * 22f, 2f) * .81f;
                float footWobble = edgeNoise * .06f;
                float shore = Noise(north * 26f, 4f);

                rows[row, 0] = Surface(-halfWidth, RimHeight);
                rows[row, 1] = West(.038f + .026f * shore, .42f + .24f * leftCrest + .24f * shore);
                rows[row, 2] = West(.161f + footWobble + .022f * shore, .81f + .72f * leftCrest + .44f * shore);
                rows[row, 3] = West(.32f + footWobble, 1.20f + .66f * leftCrest + .52f * shore);
                rows[row, 4] = West(.48f - footWobble, .95f + .76f * leftCrest - .23f * shore);
                rows[row, 5] = West(.63f - footWobble, 1.24f + .55f * leftCrest + .28f * shore);
                rows[row, 6] = West(.76f + footWobble, 1.06f + .65f * leftCrest);
                rows[row, 7] = West(.91f, .48f + .24f * leftCrest);
                rows[row, LeftLip] = Surface(leftLip, LavaHeight);
                rows[row, RightLip] = Surface(rightLip, LavaHeight);
                rows[row, 10] = East(.018f, .50f + .16f * rightCrest);
                rows[row, 11] = East(.066f + .016f * edgeNoise, 1.12f + .38f * rightCrest);
                rows[row, 12] = East(.105f + .022f * edgeNoise, 2.1f + .55f * rightCrest);
                rows[row, 13] = East(.15f + .021f * edgeNoise, 3.16f + rightCrest);
                rows[row, 14] = East(.26f - .04f * edgeNoise, 4.25f + rightCrest);
                rows[row, 15] = East(.48f + footWobble, 4.52f + rightCrest);
                rows[row, 16] = East(.74f - footWobble, 2.52f + .62f * rightCrest);
                rows[row, 17] = East(.93f, 1.32f + .34f * rightCrest);
                rows[row, 18] = Surface(halfWidth, RimHeight);

                for (int column = 2; column < LeftLip; column++)
                    rows[row, column].y += heightScale * heightBlend
                        * (.28f * Noise(north * 31f, column * 1.41f) + .16f * Noise(north * 57f, column * 2.19f));
                for (int column = RightLip + 1; column <= 14; column++)
                    rows[row, column].y += heightScale * heightBlend
                        * .37f * Noise(north * 39f, column * 2.23f);

                // 흐름 UV는 북쪽 끝에서 남쪽 끝을 향해 중심선의 실제 거리만큼 늘어난다.
                Vector3 center = Surface((leftLip + rightLip) * .5f, LavaHeight);
                if (row > 0) distances[row] = distances[row - 1] + Vector3.Distance(previousCenter, center);
                previousCenter = center;

                Vector3 West(float fraction, float height) =>
                    Surface(Mathf.Lerp(-halfWidth, leftLip, fraction), Mathf.Lerp(LavaHeight, height, heightScale));
                Vector3 East(float fraction, float height) =>
                    Surface(Mathf.Lerp(rightLip, halfWidth, fraction), Mathf.Lerp(LavaHeight, height, heightScale));
                Vector3 Surface(float x, float height) =>
                    new Vector3(obstacle.Position.X + x, Mathf.Lerp(RimHeight, height, heightBlend), z);
            }

            foreach (Vector3 point in rows) ValidateFootprint(obstacle, point);
            bool sculpted = bend != null;
            AddSurface("West basalt terraces", rows, 0, LeftLip, bank, cutBend: sculpted);
            AddSurface("East basalt terraces", rows, RightLip, Columns - 1, bank, cutBend: sculpted);
            AddSurface("Lava channel", rows, LeftLip, RightLip, lava, distances, cutBend: sculpted);
            AddOutcrops(obstacle, rows, bank, boulder, heightScale, sculpted);
            if (sculpted) AddSculptedBend(bend, obstacle, rows, distances, bank, lava, steamSeed);

            AddVent(27, .75f, .85f, .6f);
            AddVent(34, .32f, .96f, .65f);
            if (!sculpted) AddVent(41, .64f, 1.38f, 3.1f);
            AddVent(48, .52f, 1.51f, 4.05f);

            if (lightForCapture)
            {
                AddLavaLight(ChannelPoint(36, .81f), 1.32f, 7.1f, 5.0f);
                if (!sculpted) AddLavaLight(ChannelPoint(41, .12f), 2.25f, 8.2f, 6.0f);
                AddLavaLight(ChannelPoint(47, .19f), 1.55f, 7.1f, 4.6f);
            }

            Vector3 ChannelPoint(int row, float across) =>
                Vector3.Lerp(rows[row * SurfaceSteps, LeftLip], rows[row * SurfaceSteps, RightLip], across);

            void AddVent(int row, float across, float scale, float rise) =>
                AddSteam(ChannelPoint(row, across) + Vector3.up * rise * Mathf.Max(.52f, heightScale),
                    steamSeed + (uint)row, scale * Mathf.Max(.52f, heightScale));
        }

        private static float Noise(float x, float y) => 2f * Mathf.Clamp01(Mathf.PerlinNoise(x + 22f, y)) - 1f;

        private void AddSculptedBend(GameObject asset, MapObstacle obstacle, Vector3[,] rows, float[] flowDistances,
            Material bank, Material lava, uint steamSeed)
        {
            var placement = new GameObject("Sculpted volcanic bend") { hideFlags = HideFlags.DontSave, layer = root.layer };
            placement.transform.SetParent(root.transform, false);
            placement.transform.position = BendPivot;
            var orientation = new GameObject("FBX axis correction") { layer = root.layer };
            orientation.transform.SetParent(placement.transform, false);
            GameObject model = Object.Instantiate(asset, orientation.transform, false);
            Transform[] parts = model.GetComponentsInChildren<Transform>(true);
            Transform eastAnchor = FindPart("AnchorEast"), upAnchor = FindPart("AnchorUp"), northAnchor = FindPart("AnchorNorth");
            if (eastAnchor == null || upAnchor == null || northAnchor == null)
                throw new InvalidOperationException("화산 물굽이 FBX의 동쪽, 위, 북쪽 축 앵커가 필요합니다.");

            Vector3 east = Axis(eastAnchor), up = Axis(upAnchor), north = Axis(northAnchor);
            float scale = up.magnitude;
            if (!(scale > .0001f && scale < 1000f) ||
                !(Mathf.Abs(east.magnitude / scale - 1f) <= .005f && Mathf.Abs(north.magnitude / scale - 1f) <= .005f) ||
                !(Mathf.Abs(Vector3.Dot(east.normalized, up.normalized)) <= .005f &&
                    Mathf.Abs(Vector3.Dot(east.normalized, north.normalized)) <= .005f &&
                    Mathf.Abs(Vector3.Dot(up.normalized, north.normalized)) <= .005f))
                throw new InvalidOperationException("화산 물굽이 FBX의 앵커가 같은 단위의 직교 좌표계를 만들지 않습니다.");

            Quaternion sourceBasis = Quaternion.LookRotation(north, up);
            float eastSign = Mathf.Sign(Vector3.Dot(sourceBasis * Vector3.right, east));
            // 순서와 부호가 다른 FBX도 축을 먼저 되돌린 뒤 월드 미터로 맞춘다.
            orientation.transform.localRotation = Quaternion.Inverse(sourceBasis);
            placement.transform.localScale = new Vector3(eastSign / east.magnitude, 1f / up.magnitude, 1f / north.magnitude);
            CheckAnchor(eastAnchor, Vector3.right);
            CheckAnchor(upAnchor, Vector3.up);
            CheckAnchor(northAnchor, Vector3.forward);

            float south = rows[BendSouthRow, 0].z, northEdge = rows[BendNorthRow, 0].z;
            var fade = new Vector4(south, northEdge, 1f / 2.3f, 0f);
            var bedVertices = new List<Vector3>();
            var moltenVertices = new List<(Vector3 Point, Vector2 UV)>();
            bool hasCrust = false;
            int heatedBeds = 0;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                string part = filter.gameObject.name;
                bool bed = part.StartsWith("BasaltBed", StringComparison.Ordinal);
                bool basalt = part.StartsWith("Basalt", StringComparison.Ordinal);
                bool crust = part.StartsWith("Crust", StringComparison.Ordinal);
                bool molten = part.StartsWith("Molten", StringComparison.Ordinal);
                if (!basalt && !crust && !molten)
                    throw new InvalidOperationException($"화산 물굽이 FBX 메시의 역할을 알 수 없습니다. ({part})");

                Mesh mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || !mesh.isReadable || mesh.vertexCount < 3 || renderer == null)
                    throw new InvalidOperationException($"화산 물굽이 FBX에 읽을 수 있는 정점과 렌더러가 필요합니다. ({part})");
                Bounds bounds = renderer.bounds;
                if (!(bounds.size.x > 0f && bounds.size.z > 0f) || !float.IsFinite(bounds.size.x) ||
                    !float.IsFinite(bounds.size.y) || !float.IsFinite(bounds.size.z) ||
                    !float.IsFinite(bounds.center.x) || !float.IsFinite(bounds.center.y) || !float.IsFinite(bounds.center.z))
                    throw new InvalidOperationException($"화산 물굽이 FBX가 유효한 월드 경계를 갖지 않습니다. ({part})");

                Vector3[] vertices = mesh.vertices;
                Vector2[] uv = bed || molten ? mesh.uv : null;
                if (molten && uv.Length != vertices.Length)
                    throw new InvalidOperationException($"화산 물굽이 용암 메시의 UV0가 누락됐습니다. ({part})");
                for (int index = 0; index < vertices.Length; index++)
                {
                    Vector3 point = filter.transform.TransformPoint(vertices[index]);
                    if (!float.IsFinite(point.y)) throw new InvalidOperationException($"화산 물굽이 FBX 높이가 유효하지 않습니다. ({part})");
                    ValidateFootprint(obstacle, point);
                    if (bed) bedVertices.Add(point);
                    if (molten) moltenVertices.Add((point, uv[index]));
                }

                filter.gameObject.layer = root.layer;
                var materials = new Material[mesh.subMeshCount];
                Array.Fill(materials, basalt ? bank : lava);
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = basalt ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (!basalt)
                {
                    var properties = new MaterialPropertyBlock();
                    properties.SetFloat("_SculptedLayer", crust ? 2f : 1f);
                    properties.SetVector("_SculptedBendLimits", fade);
                    renderer.SetPropertyBlock(properties);
                }
                else if (bed && HasBendShoreHeatUvs(filter.transform, vertices, uv, rows))
                {
                    var properties = new MaterialPropertyBlock();
                    properties.SetFloat("_VolcanicShoreHeat", 1f);
                    renderer.SetPropertyBlock(properties);
                    heatedBeds++;
                }
                hasCrust |= crust;
            }
            if (bedVertices.Count == 0 || moltenVertices.Count == 0 || !hasCrust)
                throw new InvalidOperationException("화산 물굽이 FBX에 암반 바닥, 용암, 굳은 용암 메시가 모두 필요합니다.");
            ValidateBendSeams(rows, flowDistances, bedVertices, moltenVertices, heatedBeds);

            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            Transform steamVent = FindPart("Steam_01");
            if (steamVent != null)
            {
                ValidateFootprint(obstacle, steamVent.position);
                AddSteam(steamVent.position, steamSeed + 41, 1.38f);
            }
            AddGlow("Glow_01", 6.5f, 4.4f);
            AddGlow("Glow_02", 6.1f, 3.8f);

            Transform FindPart(string partName) => Array.Find(parts, part => part.name == partName);
            Vector3 Axis(Transform anchor) => orientation.transform.InverseTransformPoint(anchor.position) / 4f;

            void CheckAnchor(Transform anchor, Vector3 axis)
            {
                if (!(Vector3.Distance(anchor.position, BendPivot + axis * 4f) <= .015f))
                    throw new InvalidOperationException($"화산 물굽이 FBX 앵커의 월드 좌표가 가이드와 다릅니다. ({anchor.name})");
            }

            void AddGlow(string name, float range, float intensity)
            {
                Transform glow = FindPart(name);
                if (glow == null) return;
                ValidateFootprint(obstacle, glow.position);
                AddLavaLight(glow.position, 0f, range, intensity);
            }
        }

        private static void ValidateBendSeams(Vector3[,] rows, float[] flowDistances, List<Vector3> bedVertices,
            List<(Vector3 Point, Vector2 UV)> moltenVertices, int heatedBeds)
        {
            int bedSamples = 0;
            float largestPositionError = 0f, largestFlowError = 0f;
            foreach (int row in new[] { BendSouthRow, BendNorthRow })
            {
                for (int column = BendWestColumn; column <= BendEastColumn; column++) CheckBed(row, column);
                float flow = flowDistances[Segments] - flowDistances[row];
                CheckMolten(row, LeftLip, 0f, flow);
                CheckMolten(row, RightLip, 1f, flow);
            }
            for (int row = BendSouthRow + 1; row < BendNorthRow; row++)
            {
                CheckBed(row, BendWestColumn);
                CheckBed(row, BendEastColumn);
            }
            Debug.Log($"화산 물굽이 접합 검사 통과. 암반 {bedSamples}점, 용암 4점, 최대 위치 오차 {largestPositionError:F4}m, 흐름 오차 {largestFlowError:F4}m, 열 입력 암반 {heatedBeds}개.");

            void CheckBed(int row, int column)
            {
                Vector3 target = rows[row, column];
                float closest = float.PositiveInfinity;
                foreach (Vector3 vertex in bedVertices)
                    closest = Mathf.Min(closest, (vertex - target).sqrMagnitude);
                if (!(closest <= BendSeamPositionTolerance * BendSeamPositionTolerance))
                    throw new InvalidOperationException($"화산 물굽이 암반 접합점이 맞지 않습니다. ({row / (float)SurfaceSteps:F2}행 {column}열, 오차 {Mathf.Sqrt(closest):F4}m)");
                largestPositionError = Mathf.Max(largestPositionError, Mathf.Sqrt(closest));
                bedSamples++;
            }

            void CheckMolten(int row, int column, float u, float v)
            {
                Vector3 target = rows[row, column];
                float closest = float.PositiveInfinity, flowError = float.PositiveInfinity;
                foreach ((Vector3 point, Vector2 uv) in moltenVertices)
                {
                    float distance = (point - target).sqrMagnitude;
                    float flowDifference = Mathf.Abs(uv.y - v);
                    if (distance >= closest || !(Mathf.Abs(uv.x - u) <= BendSeamUTolerance &&
                        flowDifference <= BendSeamFlowTolerance)) continue;
                    closest = distance;
                    flowError = flowDifference;
                }
                if (!(closest <= BendSeamPositionTolerance * BendSeamPositionTolerance))
                    throw new InvalidOperationException($"화산 물굽이 용암 끝점 또는 UV0가 맞지 않습니다. ({row / (float)SurfaceSteps:F2}행, UV {u:F1}, {v:F3})");
                largestPositionError = Mathf.Max(largestPositionError, Mathf.Sqrt(closest));
                largestFlowError = Mathf.Max(largestFlowError, flowError);
            }
        }

        private static bool HasBendShoreHeatUvs(Transform part, Vector3[] vertices, Vector2[] uv, Vector3[,] rows)
        {
            if (uv.Length != vertices.Length) return false;
            float direction = Mathf.Sign(uv[0].y);
            foreach (Vector2 coordinate in uv)
                if (!(Mathf.Abs(coordinate.y - direction) <= BendSeamUTolerance &&
                    float.IsFinite(coordinate.x) && coordinate.x >= 0f)) return false;

            int outer = direction > 0f ? BendWestColumn : BendEastColumn;
            int lip = direction > 0f ? LeftLip : RightLip;
            return Matches(BendSouthRow, outer) && Matches(BendSouthRow, lip) &&
                Matches(BendNorthRow, outer) && Matches(BendNorthRow, lip);

            bool Matches(int row, int column)
            {
                Vector3 expected = rows[row, column];
                float meters = Mathf.Abs(expected.x - rows[row, lip].x);
                for (int index = 0; index < vertices.Length; index++)
                {
                    if (Mathf.Abs(uv[index].x - meters) <= BendSeamFlowTolerance &&
                        (part.TransformPoint(vertices[index]) - expected).sqrMagnitude <= BendSeamPositionTolerance * BendSeamPositionTolerance)
                        return true;
                }
                return false;
            }
        }

        private void AddLavaLight(Vector3 surface, float rise, float range, float intensity)
        {
            var source = new GameObject("Lava bounce light", typeof(Light)) { hideFlags = HideFlags.DontSave, layer = root.layer };
            source.transform.SetParent(root.transform, false);
            source.transform.position = surface + Vector3.up * rise;
            var light = source.GetComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .49f, .25f);
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private static float BendAt(float north)
        {
            for (int bend = 1; bend < ChannelBends.Length; bend++)
            {
                Vector2 from = ChannelBends[bend - 1], to = ChannelBends[bend];
                if (north <= to.x) return Mathf.SmoothStep(from.y, to.y, Mathf.InverseLerp(from.x, to.x, north));
            }
            return ChannelBends[ChannelBends.Length - 1].y;
        }

        private static void ValidateFootprint(MapObstacle obstacle, Vector3 point)
        {
            // 월드 좌표에 더한 float의 반올림 오차만 허용한다. 원은 볼록하므로 각 면도 안쪽에 놓인다.
            float allowedRadius = obstacle.Radius + .001f;
            float x = point.x - obstacle.Position.X;
            float z = point.z - obstacle.Position.Y;
            if (!(x * x + z * z <= allowedRadius * allowedRadius))
                throw new InvalidOperationException("화산 프리뷰 메시가 기존 장애물 반경을 벗어났습니다.");
        }

        private void AddOutcrops(MapObstacle obstacle, Vector3[,] rows, Material bank, GameObject boulder,
            float heightScale, bool cutBend)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            var random = new System.Random(407);

            // 절단면을 원 안의 낮은 바깥 단에 두고 높낮이를 달리해 하나의 긴 비탈로 이어지지 않게 한다.
            AddBankRock(2.34f, 34.62f, 2.08f, 1.56f, 1.8f, 82f);
            AddLedge(4.5f, 37.85f, 5.7f, 4.75f, 5.0f, 11f);
            AddOutcrop(2.12f, 38.61f, 1.78f, 1.14f, 1.41f);
            AddLedge(3.22f, 41.95f, 7.4f, 5.25f, 7.0f, 218f);
            AddOutcrop(1.38f, 44.09f, 1.19f, 1.07f, 1.43f);
            AddLedge(4.57f, 46.88f, 5.9f, 4.15f, 4.6f, 319f);
            AddOutcrop(3.84f, 47.48f, 1.40f, 1.08f, 1.86f);
            AddLedge(4.65f, 50.6f, 5.3f, 3.9f, 4.8f, 136f);
            AddBankRock(1.62f, 53.09f, 1.30f, 1.18f, 1.6f, 254f);

            AddOutcrop(11.1f, 23.4f, 1.54f, 2.4f, 3.25f);
            AddOutcrop(12.7f, 25.3f, 1.35f, 2.5f, 2.8f);
            AddOutcrop(4.5f, 25.7f, 2.0f, 2.3f, 2.65f);
            AddOutcrop(5.8f, 27.2f, 1.3f, 1.6f, 1.46f);
            AddLedge(4.1f, 33.4f, 5.8f, 3.4f, 5.7f, 81f);
            AddOutcrop(2.8f, 34.9f, 1.25f, 1.6f, 2.4f);
            AddOutcrop(11.1f, 31.1f, 1.31f, 1.8f, 2.75f);
            AddLedge(10.75f, 36.3f, 6.5f, 5.05f, 7.7f, 150f);
            AddBankRock(6.2f, 39.1f, 1.35f, 1.6f, 1.58f, 195f);
            AddLedge(6.15f, 40.1f, 6.5f, 4.35f, 6.2f, 293f);
            AddOutcrop(2.45f, 43.35f, 1.9f, 1.9f, 2.1f);
            AddBankRock(11.7f, 41.85f, 2.15f, 3.3f, 3.25f, 58f);
            AddOutcrop(13.1f, 44.1f, 1.42f, 1.65f, 2.65f);
            AddBankRock(6.15f, 45.65f, 1.42f, .95f, 1.12f, 247f);
            AddBankRock(10.25f, 47.2f, .58f, 1.13f, .86f, 153f);

            // 식은 껍질과 떨어져 나온 판 때문에 일부 물길이 잠깐 두 갈래가 된다.
            AddOutcrop(8.22f, 23.7f, .25f, 1.42f, .54f);
            AddOutcrop(8.72f, 29.9f, .18f, 1.65f, .43f);
            AddOutcrop(8.52f, 35.6f, .25f, 1.65f, .31f);
            AddOutcrop(8.83f, 39.8f, .25f, 1.30f, .56f);
            for (int cluster = 0; cluster < 16; cluster++)
            {
                float row = Next(16f, 50f);
                float column = cluster % 3 == 0 ? Next(9.95f, 13f) : Next(1.45f, 6.8f);
                for (int piece = 0; piece < 5; piece++)
                {
                    float size = Next(.22f, .81f);
                    AddOutcrop(column + Next(-.50f, .50f), row + Next(-2.2f, 2.2f),
                        size, size * Next(.60f, 1.45f), Next(.28f, 1.62f) * size);
                }
            }
            AddMesh("Fractured basalt ledges", vertices, uv, indices, bank, true);

            float Next(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());

            void AddLedge(float column, float row, float width, float height, float depth, float yaw)
            {
                Vector3 size = new Vector3(width, height, depth) * heightScale;
                if (boulder != null && TryAddScannedRock(obstacle, rows, boulder, bank, SampleBank(column, row),
                    size, yaw, column < LeftLip, cutBend, ledge: true))
                {
                    ScannedLedgeCount++;
                    return;
                }
                AddOutcrop(column, row, 1.11f, 1.20f, height * .44f);
            }

            void AddBankRock(float column, float row, float columnRadius, float rowRadius, float height, float yaw)
            {
                Vector3 center = SampleBank(column, row);
                float width = SampleBank(column + columnRadius, row).x - SampleBank(column - columnRadius, row).x;
                float length = SampleBank(column, row + rowRadius).z - SampleBank(column, row - rowRadius).z;
                if (boulder != null && TryAddScannedRock(obstacle, rows, boulder, bank, center,
                    new Vector3(width, height * heightScale, length), yaw, column < LeftLip, cutBend))
                {
                    ScannedBankRockCount++;
                    return;
                }
                AddOutcrop(column, row, columnRadius, rowRadius, height);
            }

            void AddOutcrop(float column, float row, float columnRadius, float rowRadius, float height)
            {
                Vector3 center = SampleBank(column, row);
                int sides = random.Next(5, 9);
                float yaw = Next(-Mathf.PI, Mathf.PI);
                float shoulder = Next(.30f, .58f);
                float lean = Next(-.12f, .12f);
                var rings = new Vector3[4, sides];
                for (int corner = 0; corner < sides; corner++)
                {
                    float angle = yaw + Mathf.PI * 2f * (corner + Next(-.14f, .14f)) / sides;
                    Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Next(.66f, 1f);
                    float rise = height * Next(-.23f, .23f);
                    rings[0, corner] = RingPoint(1f, 0f, 0f, 0f, true);
                    rings[1, corner] = RingPoint(Next(.86f, .99f), 0f, -.06f, height * shoulder + rise * .45f, false);
                    rings[2, corner] = RingPoint(Next(.67f, .81f), lean * .6f, .04f, height * (shoulder + .13f) + rise, false);
                    rings[3, corner] = RingPoint(Next(.45f, .66f), lean, .08f, height * .94f + rise, false);

                    Vector3 RingPoint(float scale, float shiftX, float shiftZ, float riseFromCenter, bool embedded)
                    {
                        Vector3 point = SampleBank(column + columnRadius * (offset.x * scale + shiftX),
                            row + rowRadius * (offset.y * scale + shiftZ));
                        point.y = embedded ? point.y - .45f : center.y + riseFromCenter * heightScale;
                        ValidateFootprint(obstacle, point);
                        return point;
                    }
                }

                Vector3 top = SampleBank(column + lean * columnRadius, row + .09f * rowRadius);
                top.y = center.y + heightScale * height * Next(.88f, 1.22f);
                if (cutBend)
                {
                    var bounds = new Bounds(top, Vector3.zero);
                    foreach (Vector3 point in rings) bounds.Encapsulate(point);
                    if (OverlapsSculptedStrip(rows, bounds)) return;
                }
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides;
                    for (int layer = 0; layer < rings.GetLength(0) - 1; layer++)
                    {
                        Triangle(rings[layer, side], rings[layer + 1, side], rings[layer, next]);
                        Triangle(rings[layer, next], rings[layer + 1, side], rings[layer + 1, next]);
                    }
                    Triangle(top, rings[3, next], rings[3, side]);
                }
            }

            Vector3 SampleBank(float column, float row)
            {
                row *= SurfaceSteps;
                int west = Mathf.FloorToInt(column);
                int south = Mathf.FloorToInt(row);
                Vector3 near = Vector3.Lerp(rows[south, west], rows[south, west + 1], column - west);
                Vector3 far = Vector3.Lerp(rows[south + 1, west], rows[south + 1, west + 1], column - west);
                return Vector3.Lerp(near, far, row - south);
            }

            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                // 서로 다른 암석 면의 노멀을 평균내면 절벽의 각진 단면이 사라진다.
                AddVertex(a);
                AddVertex(b);
                AddVertex(c);
            }

            void AddVertex(Vector3 point)
            {
                indices.Add(vertices.Count);
                vertices.Add(point);
                uv.Add(new Vector2(point.x, point.z));
            }
        }

        private static bool OverlapsSculptedStrip(Vector3[,] rows, Bounds bounds)
        {
            Vector3 min = bounds.min, max = bounds.max;
            for (int row = BendSouthRow; row < BendNorthRow; row++)
            {
                float south = rows[row, BendWestColumn].z, north = rows[row + 1, BendWestColumn].z;
                if (min.z >= north || max.z <= south) continue;
                float from = Mathf.InverseLerp(south, north, min.z), to = Mathf.InverseLerp(south, north, max.z);
                float westA = rows[row, BendWestColumn].x, westB = rows[row + 1, BendWestColumn].x;
                float eastA = rows[row, BendEastColumn].x, eastB = rows[row + 1, BendEastColumn].x;
                float west = Mathf.Min(Mathf.Lerp(westA, westB, from), Mathf.Lerp(westA, westB, to));
                float east = Mathf.Max(Mathf.Lerp(eastA, eastB, from), Mathf.Lerp(eastA, eastB, to));
                if (max.x > west && min.x < east) return true;
            }
            return false;
        }

        private bool TryAddScannedRock(MapObstacle obstacle, Vector3[,] rows, GameObject boulder, Material bank,
            Vector3 center, Vector3 targetSize, float yaw, bool west, bool cutBend, bool ledge = false)
        {
            string name = ledge ? "Scanned basalt ledge" : "Scanned basalt boulder";
            var placement = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = root.layer };
            placement.transform.SetParent(root.transform, false);
            placement.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            bool placed = false;
            try
            {
                GameObject model = Object.Instantiate(boulder, placement.transform, false);
                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) return false;

                Bounds original = ReadBounds();
                if (!(original.size.x > 0f && original.size.y > 0f && original.size.z > 0f)) return false;
                float fit = Mathf.Min(targetSize.x / original.size.x, targetSize.z / original.size.z);
                if (!(fit > 0f) || !float.IsFinite(fit)) return false;

                for (int attempt = 0; attempt < 3; attempt++, fit *= .86f)
                {
                    float height = Mathf.Min(targetSize.y / original.size.y, fit * 2f);
                    placement.transform.localScale = new Vector3(fit, height, fit);
                    Bounds bounds = ReadBounds();
                    float centerX = center.x;
                    if (ledge && !TryFitRockCenter(obstacle, rows, west, center, bounds.extents, out centerX)) continue;
                    placement.transform.position += new Vector3(centerX - bounds.center.x, 0f, center.z - bounds.center.z);
                    bounds = ReadBounds();

                    if (cutBend && OverlapsSculptedStrip(rows, bounds)) continue;
                    if (!TryFindRockBed(obstacle, rows, bounds, west, out float bed, out float centerBed)) continue;
                    // 중앙은 지형에 묻고, 낮은 쪽 단면이 바닥에서 멀리 뜨지 않도록 상승량을 제한한다.
                    float bottom = ledge ? Mathf.Min(centerBed - .27f, bed + .72f) : bed - .13f;
                    placement.transform.position += Vector3.up * (bottom - bounds.min.y);

                    foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                        Object.DestroyImmediate(collider);
                    foreach (Renderer renderer in renderers)
                    {
                        renderer.gameObject.layer = root.layer;
                        var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                        Array.Fill(materials, bank);
                        renderer.sharedMaterials = materials;
                    }
                    placed = true;
                    return true;
                }
                return false;

                Bounds ReadBounds()
                {
                    Bounds bounds = renderers[0].bounds;
                    for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
                    return bounds;
                }
            }
            finally
            {
                if (!placed) Object.DestroyImmediate(placement);
            }
        }

        private static bool TryFitRockCenter(MapObstacle obstacle, Vector3[,] rows, bool west, Vector3 center,
            Vector3 extents, out float centerX)
        {
            centerX = center.x;
            float zMin = center.z - extents.z, zMax = center.z + extents.z;
            float margin = Mathf.Min(.28f, obstacle.Radius * .04f);
            float radius = obstacle.Radius - margin;
            float farthestZ = Mathf.Max(Mathf.Abs(zMin - obstacle.Position.Y), Mathf.Abs(zMax - obstacle.Position.Y));
            if (farthestZ >= radius) return false;
            float radialX = Mathf.Sqrt(radius * radius - farthestZ * farthestZ);
            float left = obstacle.Position.X - radialX, right = obstacle.Position.X + radialX;
            int first = west ? 0 : RightLip, last = west ? LeftLip : Columns - 1;

            for (int row = 0; row < Segments; row++)
            {
                float south = rows[row, 0].z, north = rows[row + 1, 0].z;
                float start = Mathf.Max(south, zMin), end = Mathf.Min(north, zMax);
                if (start > end) continue;
                IncludeSection(row, Mathf.InverseLerp(south, north, start));
                IncludeSection(row, Mathf.InverseLerp(south, north, end));
            }
            left += extents.x;
            right -= extents.x;
            if (left > right) return false;
            centerX = Mathf.Clamp(center.x, left, right);
            return Mathf.Abs(centerX - center.x) <= Mathf.Min(4.2f, obstacle.Radius * .10f);

            void IncludeSection(int row, float fraction)
            {
                left = Mathf.Max(left, Mathf.Lerp(rows[row, first].x, rows[row + 1, first].x, fraction) + margin);
                right = Mathf.Min(right, Mathf.Lerp(rows[row, last].x, rows[row + 1, last].x, fraction) - margin);
            }
        }

        private static bool TryFindRockBed(MapObstacle obstacle, Vector3[,] rows, Bounds rock, bool west,
            out float bed, out float centerBed)
        {
            bed = float.PositiveInfinity;
            centerBed = float.PositiveInfinity;
            Vector3 minimum = rock.min, maximum = rock.max;
            float margin = Mathf.Min(.27f, obstacle.Radius * .04f);
            float outerX = Mathf.Max(Mathf.Abs(minimum.x - obstacle.Position.X), Mathf.Abs(maximum.x - obstacle.Position.X));
            float outerZ = Mathf.Max(Mathf.Abs(minimum.z - obstacle.Position.Y), Mathf.Abs(maximum.z - obstacle.Position.Y));
            float availableRadius = obstacle.Radius - margin;
            if (outerX * outerX + outerZ * outerZ >= availableRadius * availableRadius) return false;

            int firstColumn = west ? 0 : RightLip;
            int lastColumn = west ? LeftLip : Columns - 1;
            float lowest = float.PositiveInfinity;
            float middle = float.PositiveInfinity;
            Vector3 center = rock.center;
            for (int row = 0; row < Segments; row++)
            {
                float south = rows[row, 0].z, north = rows[row + 1, 0].z;
                float start = Mathf.Max(south, minimum.z), end = Mathf.Min(north, maximum.z);
                if (start > end) continue;
                if (!CheckSection(row, Mathf.InverseLerp(south, north, start)) ||
                    !CheckSection(row, Mathf.InverseLerp(south, north, end))) return false;
                if (center.z >= start && center.z <= end)
                    CheckSection(row, Mathf.InverseLerp(south, north, center.z), sampleCenter: true);
            }
            bed = lowest;
            centerBed = middle;
            return float.IsFinite(bed) && float.IsFinite(centerBed);

            bool CheckSection(int row, float fraction, bool sampleCenter = false)
            {
                Vector3 left = Vector3.Lerp(rows[row, firstColumn], rows[row + 1, firstColumn], fraction);
                Vector3 right = Vector3.Lerp(rows[row, lastColumn], rows[row + 1, lastColumn], fraction);
                if (minimum.x < left.x + margin || maximum.x > right.x - margin) return false;

                for (int column = firstColumn + 1; column <= lastColumn; column++)
                {
                    right = Vector3.Lerp(rows[row, column], rows[row + 1, column], fraction);
                    if (left.x <= maximum.x && right.x >= minimum.x)
                    {
                        Vector3 split = Vector3.Lerp(rows[row, column], rows[row + 1, column - 1], fraction);
                        if (sampleCenter && left.x <= center.x && right.x >= center.x) middle = HeightAt(center.x);
                        lowest = Mathf.Min(lowest, HeightAt(minimum.x), HeightAt(maximum.x));
                        if (minimum.x <= split.x && split.x <= maximum.x) lowest = Mathf.Min(lowest, split.y);

                        float HeightAt(float x) => x <= split.x
                            ? Mathf.Lerp(left.y, split.y, Mathf.InverseLerp(left.x, split.x, x))
                            : Mathf.Lerp(split.y, right.y, Mathf.InverseLerp(split.x, right.x, x));
                    }
                    left = right;
                }
                return true;
            }
        }

        private void AddSurface(string name, Vector3[,] rows, int firstColumn, int lastColumn, Material material,
            float[] flowDistances = null, bool cutBend = false)
        {
            bool isLava = flowDistances != null;
            bool west = firstColumn == 0;
            int lip = west ? LeftLip : RightLip;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            List<Vector2> shoreUv = isLava ? null : new List<Vector2>();
            for (int row = 0; row <= Segments; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    Vector3 point = rows[row, column];
                    vertices.Add(point);
                    uv.Add(isLava
                        ? new Vector2(column - firstColumn, flowDistances[Segments] - flowDistances[row])
                        : new Vector2(point.x, point.z));
                    // 같은 단면에서는 Z가 같아 물가까지의 XZ 거리는 X 차이와 같다.
                    shoreUv?.Add(new Vector2(Mathf.Abs(point.x - rows[row, lip].x), west ? 1f : -1f));
                }
            }

            int columns = lastColumn - firstColumn + 1;
            for (int row = 0; row < Segments; row++)
            {
                for (int column = 0; column < columns - 1; column++)
                {
                    int absoluteColumn = firstColumn + column;
                    if (cutBend && row >= BendSouthRow && row < BendNorthRow &&
                        absoluteColumn >= BendWestColumn && absoluteColumn < BendEastColumn)
                        continue;
                    int first = row * columns + column;
                    AddTriangle(first, first + columns, first + 1);
                    AddTriangle(first + 1, first + columns, first + columns + 1);
                }
            }
            if (indices.Count == 0) throw new InvalidOperationException($"화산 프리뷰 표면이 비었습니다. ({name})");

            AddMesh(name, vertices, uv, indices, material, !isLava, shoreUv);

            void AddTriangle(int a, int b, int c)
            {
                // 원의 양 끝과 물길이 닫히는 지점에서 면적이 없는 삼각형은 만들지 않는다.
                float upward = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y;
                if (upward < 0f) throw new InvalidOperationException($"화산 프리뷰 메시의 면 방향이 뒤집혔습니다. ({name})");
                if (upward == 0f) return;
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }
        }

        private void AddMesh(string name, List<Vector3> vertices, List<Vector2> uv, List<int> indices,
            Material material, bool castShadows, List<Vector2> shoreUv = null)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            meshes.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            // 월드 XZ로 탄젠트를 만든 뒤 둑의 UV0만 열 입력으로 넘긴다.
            if (shoreUv != null) mesh.SetUVs(0, shoreUv);
            mesh.RecalculateBounds();

            var surface = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer))
                { hideFlags = HideFlags.DontSave, layer = root.layer };
            surface.transform.SetParent(root.transform, false);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (shoreUv != null)
            {
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_VolcanicShoreHeat", 1f);
                renderer.SetPropertyBlock(properties);
            }
        }

        private void AddSteam(Vector3 position, uint seed, float scale)
        {
            var vent = new GameObject("Steam vent") { hideFlags = HideFlags.DontSave, layer = root.layer };
            vent.transform.SetParent(root.transform, false);
            vent.transform.position = position;
            vent.SetActive(false);
            var particles = vent.AddComponent<ParticleSystem>();
            particles.useAutoRandomSeed = false;
            particles.randomSeed = seed;
            var main = particles.main;
            main.playOnAwake = false;
            main.maxParticles = 36;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.32f * scale, 2.43f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(2.30f * scale, 3.72f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(-.45f, .45f);
            var emission = particles.emission;
            emission.rateOverTime = 10.1f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.rotation = new Vector3(-79f, 22f, 0f);
            shape.angle = 17f;
            shape.radius = .52f * scale;
            var sheet = particles.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 5;
            sheet.numTilesY = 5;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .06f, 1f, .97f));
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.85f));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(new Color(.99f, .92f, .84f), 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.52f, .23f),
                    new GradientAlphaKey(.29f, .73f), new GradientAlphaKey(0f, 1f) });
            var color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var renderer = vent.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = steam;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            vent.SetActive(true);
            particles.Simulate(3.7f, withChildren: false);
            if (particles.particleCount == 0)
                throw new InvalidOperationException("화산 프리뷰 증기를 시뮬레이션했지만 입자가 생성되지 않았습니다.");
        }
    }
}
