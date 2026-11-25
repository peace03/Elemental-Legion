using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>둥근 창의 테두리와 바탕을 그리고, 둘레에서의 거리를 계산한다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SolarFlareGraphic : MaskableGraphic
    {
        private const int CornerSteps = 10;

        private readonly List<PathPoint> path = new(4 * (CornerSteps + 1) + 1);
        private Rect pathRect;
        private float pathRadius;
        private float radius;
        private float width;
        private float perimeter;
        private bool fill;

        /// <summary>닫힌 둘레의 총 길이. 단위는 창의 로컬 UI 단위다.</summary>
        public float PerimeterLength
        {
            get
            {
                EnsurePath();
                return perimeter;
            }
        }

        /// <summary>창의 로컬 UI 단위로 모서리 반경과 테두리 양쪽에 쓸 여백을 지정한다.</summary>
        public void Configure(float radius, float width, bool fill = false)
        {
            radius = Mathf.Max(0, radius);
            width = Mathf.Max(0, width);
            bool changed = this.radius != radius || this.fill != fill || (!fill && this.width != width);
            this.radius = radius;
            this.width = width;
            this.fill = fill;
            if (changed)
                SetVerticesDirty();
        }

        /// <summary>로컬 점을 둘레의 가장 가까운 곳에 투영하여 시계 방향 누적 거리를 구한다.</summary>
        public float FindNearestDistance(Vector2 localPoint)
        {
            EnsurePath();
            float bestDistance = 0;
            float bestSquared = float.PositiveInfinity;
            for (int i = 1; i < path.Count; i++)
            {
                PathPoint from = path[i - 1];
                PathPoint to = path[i];
                Vector2 edge = to.Position - from.Position;
                float squared = edge.sqrMagnitude;
                if (squared == 0)
                    continue;

                float portion = Mathf.Clamp01(Vector2.Dot(localPoint - from.Position, edge) / squared);
                float error = (localPoint - (from.Position + edge * portion)).sqrMagnitude;
                if (error >= bestSquared)
                    continue;

                bestSquared = error;
                bestDistance = from.Distance + (to.Distance - from.Distance) * portion;
            }

            return bestDistance < perimeter ? bestDistance : 0;
        }

        /// <summary>누적 거리를 둘레 길이로 감아 해당하는 로컬 점을 구한다.</summary>
        public Vector2 PointAtDistance(float distance)
        {
            EnsurePath();
            if (perimeter == 0)
                return pathRect.center;

            distance = Mathf.Repeat(distance, perimeter);
            for (int i = 1; i < path.Count; i++)
            {
                PathPoint to = path[i];
                if (to.Distance <= distance)
                    continue;

                PathPoint from = path[i - 1];
                return Vector2.Lerp(from.Position, to.Position, (distance - from.Distance) / (to.Distance - from.Distance));
            }

            return path[0].Position;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            EnableCornerChannel();
        }

        protected override void OnCanvasHierarchyChanged()
        {
            base.OnCanvasHierarchyChanged();
            EnableCornerChannel();
        }

        private void EnableCornerChannel()
        {
            if (canvas != null)
                canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
        }

        private void EnsurePath()
        {
            Rect rect = rectTransform.rect;
            float roundedRadius = Mathf.Clamp(radius, 0, Mathf.Max(0, Mathf.Min(rect.width, rect.height) * 0.5f));
            if (pathRect.Equals(rect) && pathRadius == roundedRadius)
                return;

            pathRect = rect;
            pathRadius = roundedRadius;
            path.Clear();
            perimeter = 0;
            if (rect.width <= 0 || rect.height <= 0)
                return;

            AddCorner(new Vector2(rect.xMax - roundedRadius, rect.yMax - roundedRadius), 90);
            AddCorner(new Vector2(rect.xMax - roundedRadius, rect.yMin + roundedRadius), 0);
            AddCorner(new Vector2(rect.xMin + roundedRadius, rect.yMin + roundedRadius), -90);
            AddCorner(new Vector2(rect.xMin + roundedRadius, rect.yMax - roundedRadius), -180);
            PathPoint start = path[0];
            AddPathPoint(start.Position, start.Normal);
        }

        private void AddCorner(Vector2 center, float startDegrees)
        {
            for (int i = 0; i <= CornerSteps; i++)
            {
                float t = (float)i / CornerSteps;
                float angle = (startDegrees - 90 * t) * Mathf.Deg2Rad;
                var normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                AddPathPoint(center + normal * pathRadius, normal);
            }
        }

        private void AddPathPoint(Vector2 position, Vector2 normal)
        {
            if (path.Count > 0)
                perimeter += Vector2.Distance(position, path[path.Count - 1].Position);
            path.Add(new PathPoint(position, normal, perimeter));
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            EnsurePath();
            if (perimeter <= 0)
                return;

            if (fill)
                PopulateFill(vertices);
            else if (width > 0)
                PopulateBorder(vertices);
        }

        private void PopulateFill(VertexHelper vertices)
        {
            AddVertex(vertices, pathRect.center, pathRect.center, Vector4.zero);
            for (int i = 0; i < path.Count; i++)
            {
                Vector2 position = path[i].Position;
                AddVertex(vertices, position, position, Vector4.zero);
                if (i > 0)
                    vertices.AddTriangle(0, i, i + 1);
            }
        }

        private void PopulateBorder(VertexHelper vertices)
        {
            // 안쪽 띠가 모서리 곡선의 중심을 넘으면 삼각형이 겹친다.
            float innerWidth = Mathf.Min(width, pathRadius);
            for (int i = 0; i < path.Count; i++)
            {
                PathPoint point = path[i];
                int inner = vertices.currentVertCount;
                // 띠 양쪽에 같은 중심선 좌표를 넘겨 바탕과 같은 파면에서 테두리를 밝힌다.
                AddVertex(vertices, point.Position - point.Normal * innerWidth,
                    new Vector2(point.Distance, -innerWidth), new Vector4(point.Position.x, -1, 0, point.Position.y));
                AddVertex(vertices, point.Position + point.Normal * width,
                    new Vector2(point.Distance, width), new Vector4(point.Position.x, 1, 0, point.Position.y));
                if (i == 0)
                    continue;
                vertices.AddTriangle(inner - 2, inner - 1, inner + 1);
                vertices.AddTriangle(inner - 2, inner + 1, inner);
            }
            if (pathRadius > 0)
                PopulateCornerCurls(vertices);
        }

        private void PopulateCornerCurls(VertexHelper vertices)
        {
            float span = Mathf.Min(width, Mathf.Min(pathRect.width, pathRect.height) * 0.52f);
            for (int corner = 0; corner < 4; corner++)
            {
                PathPoint apex = path[corner * (CornerSteps + 1) + CornerSteps / 2];
                float direction = corner == 1 || corner == 2 ? -1 : 1;
                float reachAlongEdge = corner == 1 ? 0.96f : 1.46f;
                float reachOutside = corner == 0 || corner == 2 ? 1.28f : 0.95f;
                var tangent = new Vector2(apex.Normal.y, -apex.Normal.x);
                Vector2 side = tangent * (span * reachAlongEdge * direction);
                Vector2 bottom = apex.Position - apex.Normal * (span * 0.44f);
                Vector2 top = apex.Position + apex.Normal * (span * reachOutside);

                // 모서리의 작은 사각형만 바깥으로 넓혀, 가닥 사이의 투명한 부분까지 그릴 수 있게 한다.
                var curl = new Vector4(apex.Distance, direction, 1, corner);
                int first = vertices.currentVertCount;
                AddVertex(vertices, bottom - side, new Vector2(0, 0), curl);
                AddVertex(vertices, top - side, new Vector2(0, 1), curl);
                AddVertex(vertices, top + side, new Vector2(1, 1), curl);
                AddVertex(vertices, bottom + side, new Vector2(1, 0), curl);
                vertices.AddTriangle(first, first + 1, first + 2);
                vertices.AddTriangle(first, first + 2, first + 3);
            }
        }

        private void AddVertex(VertexHelper vertices, Vector2 position, Vector2 uv, Vector4 strip)
        {
            UIVertex vertex = UIVertex.simpleVert;
            vertex.position = position;
            vertex.color = color;
            vertex.uv0 = uv;
            vertex.uv1 = strip;
            vertices.AddVert(vertex);
        }

        private readonly struct PathPoint
        {
            public readonly Vector2 Position;
            public readonly Vector2 Normal;
            public readonly float Distance;
            public PathPoint(Vector2 position, Vector2 normal, float distance)
            {
                Position = position;
                Normal = normal;
                Distance = distance;
            }
        }
    }
}
