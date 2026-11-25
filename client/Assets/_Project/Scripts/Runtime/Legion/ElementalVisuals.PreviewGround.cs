using System;
using System.Collections.Generic;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private GameObject previewGroundOwner;
        private Rect previewGroundBounds;
        private ushort[] previewGroundSamples;
        private int previewGroundWidth, previewGroundHeight;
        private float previewGroundMin, previewGroundMax, previewGroundStep;
        private bool previewHasSurroundingPlane;
        private Mesh previewMoveRing;
        private Vector3[] previewMoveRingSource, previewMoveRingVertices;
        private Vector3[][] bodySupports;
        private Vector4[] bodyContactBands;
        private MaterialPropertyBlock groundedBodyProperties;
        private static readonly int GroundContactBand = Shader.PropertyToID("_GroundContactBand");

        private void PrepareBodySupports()
        {
            bodySupports = new Vector3[profiles.Length][];
            bodyContactBands = new Vector4[profiles.Length];
            groundedBodyProperties = new MaterialPropertyBlock();
            for (int element = 0; element < profiles.Length; element++)
            {
                Mesh mesh = profiles[element].Mesh;
                // 메시 전체 bounds에는 셰이더 변형 여백이 있다. 실제로 그릴 서브메시의 하단을 쓴다.
                Bounds bounds = mesh.GetSubMesh(0).bounds;
                bodyContactBands[element] = new Vector4(bounds.min.y, 1 / Mathf.Max(.001f, bounds.size.y), 0, 0);
                if (!mesh.isReadable)
                {
                    bodySupports[element] = new[] { new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) };
                    continue;
                }
                Vector3[] vertices = mesh.vertices;
                var supports = new List<Vector3>(17);
                // 몸체를 평균 경사로 기울인 뒤, 실제 삼각면의 국소 경사에 닿을 수 있는 아래쪽 정점만 보관한다.
                for (int direction = 0; direction < 17; direction++)
                {
                    float angle = direction * Mathf.PI / 4;
                    float slope = direction == 0 ? 0 : direction <= 8 ? .09f : .23f;
                    var normal = new Vector3(slope * Mathf.Cos(angle), 1, slope * Mathf.Sin(angle));
                    Vector3 lowest = vertices[0];
                    float minimum = Vector3.Dot(normal, lowest);
                    foreach (Vector3 vertex in vertices)
                    {
                        float height = Vector3.Dot(normal, vertex);
                        if (height >= minimum) continue;
                        lowest = vertex;
                        minimum = height;
                    }
                    if (!supports.Contains(lowest)) supports.Add(lowest);
                }
                bodySupports[element] = supports.ToArray();
            }
        }

        private void DrawBodyBatch(Mesh mesh, Material material, int group, MaterialPropertyBlock properties, int element,
            bool grounded, int start = 0, int end = -1)
        {
            if (start >= (end < 0 ? counts[group] : end)) return;
            if (grounded)
            {
                properties ??= groundedBodyProperties;
                properties.SetVector(GroundContactBand, bodyContactBands[element]);
            }
            DrawBatch(mesh, material, group, properties, start, end);
            if (grounded) properties.SetVector(GroundContactBand, Vector4.zero);
        }

        private bool PreviewGroundActive => previewGroundSamples != null && previewGroundOwner != null && previewGroundOwner.activeInHierarchy;

        /// <summary>프리뷰 메시와 같은 XZ 격자의 R16 높이 표본을 연결한다.</summary>
        internal void SetPreviewGround(GameObject preview, Texture2D heights, Rect worldBounds, float minimumHeight, float maximumHeight,
            bool hasSurroundingPlane = true)
        {
            if (preview == null) throw new ArgumentNullException(nameof(preview));
            if (heights == null || !heights.isReadable || heights.format != TextureFormat.R16 || heights.width < 2 || heights.height < 2)
                throw new ArgumentException("읽기 가능한 R16 높이 텍스처가 필요합니다.", nameof(heights));
            if (!float.IsFinite(worldBounds.xMin) || !float.IsFinite(worldBounds.yMin) ||
                !float.IsFinite(worldBounds.xMax) || !float.IsFinite(worldBounds.yMax) ||
                worldBounds.width <= 0 || worldBounds.height <= 0)
                throw new ArgumentOutOfRangeException(nameof(worldBounds));
            if (!float.IsFinite(minimumHeight) || !float.IsFinite(maximumHeight) ||
                minimumHeight > 0 || maximumHeight < 0 || maximumHeight <= minimumHeight)
                throw new ArgumentOutOfRangeException(nameof(minimumHeight));

            var samples = heights.GetPixelData<ushort>(0).ToArray();
            previewGroundSamples = samples;
            previewGroundBounds = worldBounds;
            previewGroundWidth = heights.width;
            previewGroundHeight = heights.height;
            previewGroundMin = minimumHeight;
            previewGroundMax = maximumHeight;
            previewGroundStep = (maximumHeight - minimumHeight) / ushort.MaxValue;
            previewHasSurroundingPlane = hasSurroundingPlane;
            previewGroundOwner = preview;
        }

        private float SamplePreviewGround(float x, float z)
        {
            if (x < previewGroundBounds.xMin || x > previewGroundBounds.xMax ||
                z < previewGroundBounds.yMin || z > previewGroundBounds.yMax) return 0;
            float u = (x - previewGroundBounds.xMin) / previewGroundBounds.width * (previewGroundWidth - 1);
            float v = (z - previewGroundBounds.yMin) / previewGroundBounds.height * (previewGroundHeight - 1);
            int ix = Mathf.Min((int)u, previewGroundWidth - 2), iz = Mathf.Min((int)v, previewGroundHeight - 2);
            int a = iz * previewGroundWidth + ix;
            float fx = u - ix, fz = v - iz;
            float h00 = previewGroundSamples[a], h10 = previewGroundSamples[a + 1];
            float h01 = previewGroundSamples[a + previewGroundWidth], h11 = previewGroundSamples[a + previewGroundWidth + 1];
            // 메시와 같은 우하단–좌상단 대각선을 써야 좁은 요철에서도 표식이 같은 높이에 놓인다.
            float sample = fx + fz <= 1
                ? h00 + fx * (h10 - h00) + fz * (h01 - h00)
                : h11 + (1 - fx) * (h01 - h11) + (1 - fz) * (h10 - h11);
            return previewGroundMin + sample * previewGroundStep;
        }

        private bool TryProjectPreviewGround(Ray ray, float flatDistance, ref Vector3 point)
        {
            float near = Mathf.Max(0, (previewGroundMax - ray.origin.y) / ray.direction.y);
            float far = (previewGroundMin - ray.origin.y) / ray.direction.y;
            Vector3 a = ray.GetPoint(near), b = ray.GetPoint(far);
            const float gridTolerance = .0005f;
            float toleranceX = previewHasSurroundingPlane ? 0 : gridTolerance * previewGroundBounds.width / (previewGroundWidth - 1);
            float toleranceZ = previewHasSurroundingPlane ? 0 : gridTolerance * previewGroundBounds.height / (previewGroundHeight - 1);
            if (Mathf.Max(a.x, b.x) < previewGroundBounds.xMin - toleranceX || Mathf.Min(a.x, b.x) > previewGroundBounds.xMax + toleranceX ||
                Mathf.Max(a.z, b.z) < previewGroundBounds.yMin - toleranceZ || Mathf.Min(a.z, b.z) > previewGroundBounds.yMax + toleranceZ)
                return previewHasSurroundingPlane;

            var scale = new Vector2((previewGroundWidth - 1) / previewGroundBounds.width,
                (previewGroundHeight - 1) / previewGroundBounds.height);
            var gridOrigin = Vector2.Scale(new Vector2(ray.origin.x - previewGroundBounds.xMin,
                ray.origin.z - previewGroundBounds.yMin), scale);
            var gridDirection = Vector2.Scale(new Vector2(ray.direction.x, ray.direction.z), scale);
            var start = gridOrigin + gridDirection * near;
            var end = gridOrigin + gridDirection * far;
            int minX = CellIndex(Mathf.Min(start.x, end.x), previewGroundWidth);
            int maxX = CellIndex(Mathf.Max(start.x, end.x), previewGroundWidth);
            int minZ = CellIndex(Mathf.Min(start.y, end.y), previewGroundHeight);
            int maxZ = CellIndex(Mathf.Max(start.y, end.y), previewGroundHeight);
            // 구간 프리뷰만 경계 밖에 평면이 있다. 맵 전체를 덮으면 음수 높이의 가장자리도 끝까지 검사한다.
            float nearest = !previewHasSurroundingPlane || previewGroundBounds.Contains(new Vector2(point.x, point.z))
                ? far + .001f : flatDistance;
            bool hit = false;
            for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
            {
                int index = z * previewGroundWidth + x;
                float h00 = previewGroundMin + previewGroundSamples[index] * previewGroundStep;
                float h10 = previewGroundMin + previewGroundSamples[index + 1] * previewGroundStep;
                float h01 = previewGroundMin + previewGroundSamples[index + previewGroundWidth] * previewGroundStep;
                float h11 = previewGroundMin + previewGroundSamples[index + previewGroundWidth + 1] * previewGroundStep;
                var localOrigin = gridOrigin - new Vector2(x, z);
                TestTriangle(h00, h10 - h00, h01 - h00, localOrigin, false);
                TestTriangle(h01 + h10 - h11, h11 - h01, h11 - h10, localOrigin, true);
            }
            if (!hit) return previewHasSurroundingPlane;
            point = ray.GetPoint(nearest);
            point.x = Mathf.Clamp(point.x, previewGroundBounds.xMin, previewGroundBounds.xMax);
            point.z = Mathf.Clamp(point.z, previewGroundBounds.yMin, previewGroundBounds.yMax);
            return true;

            void TestTriangle(float height, float dx, float dz, Vector2 local, bool upper)
            {
                float slope = ray.direction.y - dx * gridDirection.x - dz * gridDirection.y;
                if (Mathf.Abs(slope) < .000001f) return;
                float distance = (height + dx * local.x + dz * local.y - ray.origin.y) / slope;
                if (distance < Mathf.Max(0, near - .001f) || distance > far + .001f || distance >= nearest) return;
                Vector2 uv = local + gridDirection * distance;
                if (uv.x < -gridTolerance || uv.x > 1 + gridTolerance || uv.y < -gridTolerance || uv.y > 1 + gridTolerance) return;
                if (upper ? uv.x + uv.y < 1 - gridTolerance : uv.x + uv.y > 1 + gridTolerance) return;
                nearest = distance;
                hit = true;
            }
        }

        private static int CellIndex(float position, int pointCount) =>
            Mathf.FloorToInt(Mathf.Clamp(position, 0, pointCount - 2));

        private Mesh ShapePreviewMoveRing(Vector3 center, float radius, float lift)
        {
            if (previewMoveRing == null)
            {
                previewMoveRing = Instantiate(ring);
                previewMoveRing.name = "Preview terrain move ring";
                previewMoveRing.hideFlags = HideFlags.HideAndDontSave;
                previewMoveRing.MarkDynamic();
                previewMoveRingSource = ring.vertices;
                previewMoveRingVertices = new Vector3[previewMoveRingSource.Length];
            }
            for (int i = 0; i < previewMoveRingVertices.Length; i++)
            {
                Vector3 point = previewMoveRingSource[i];
                float height = SamplePreviewGround(center.x + point.x * radius, center.z + point.z * radius);
                point.y += (height + lift - center.y) / radius;
                previewMoveRingVertices[i] = point;
            }
            previewMoveRing.vertices = previewMoveRingVertices;
            previewMoveRing.RecalculateBounds();
            return previewMoveRing;
        }

        private void ReleasePreviewGround()
        {
            previewGroundOwner = null;
            previewGroundSamples = null;
            if (previewMoveRing == null) return;
            if (Application.isPlaying) Destroy(previewMoveRing);
            else DestroyImmediate(previewMoveRing);
            previewMoveRing = null;
            previewMoveRingSource = previewMoveRingVertices = null;
        }

        internal float GroundHeight(float x, float z)
        {
            if (PreviewGroundActive) return SamplePreviewGround(x, z);
            return 0;
        }

        internal Quaternion GroundRotation(float x, float z, float step)
        {
            if (!PreviewGroundActive || step <= 0) return Quaternion.identity;
            if (previewHasSurroundingPlane)
            {
                if (!previewGroundBounds.Contains(new Vector2(x, z))) return Quaternion.identity;
                float dx = SamplePreviewGround(x + step, z) - SamplePreviewGround(x - step, z);
                float dz = SamplePreviewGround(x, z + step) - SamplePreviewGround(x, z - step);
                return Quaternion.FromToRotation(Vector3.up, new Vector3(-dx, 2 * step, -dz));
            }
            if (x < previewGroundBounds.xMin || x > previewGroundBounds.xMax ||
                z < previewGroundBounds.yMin || z > previewGroundBounds.yMax) return Quaternion.identity;
            float left = Mathf.Max(x - step, previewGroundBounds.xMin), right = Mathf.Min(x + step, previewGroundBounds.xMax);
            float back = Mathf.Max(z - step, previewGroundBounds.yMin), front = Mathf.Min(z + step, previewGroundBounds.yMax);
            if (right <= left || front <= back) return Quaternion.identity;
            float slopeX = (SamplePreviewGround(right, z) - SamplePreviewGround(left, z)) / (right - left);
            float slopeZ = (SamplePreviewGround(x, front) - SamplePreviewGround(x, back)) / (front - back);
            return Quaternion.FromToRotation(Vector3.up, new Vector3(-slopeX, 1, -slopeZ));
        }

        internal bool TryProjectGround(Ray ray, out Vector3 point)
        {
            bool hitPlane = new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance);
            point = ray.GetPoint(distance);
            if (!PreviewGroundActive) return hitPlane;
            if (ray.direction.y < 0 && (!previewHasSurroundingPlane || ray.origin.y >= previewGroundMax))
                return TryProjectPreviewGround(ray, distance, ref point);
            return previewHasSurroundingPlane && hitPlane;
        }
    }
}
