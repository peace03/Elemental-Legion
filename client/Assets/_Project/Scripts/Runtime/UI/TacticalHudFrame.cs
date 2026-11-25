using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal enum TacticalFrameKind
    {
        Legacy, Resources, Base, Minimap, SquadSlot, AllSquads, TrainingAction, ConstructionAction,
        TrainingWindow, ConstructionWindow, DashboardWindow
    }

    /// <summary>전술 UI의 용도별 금색 테두리와 반투명 바탕을 그린다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TacticalHudFrame : MaskableGraphic
    {
        internal static readonly Color32 Accent = new Color32(255, 232, 178, 255);
        internal static readonly Color32 Divider = new Color32(208, 168, 111, 255);
        internal static readonly Color32 Text = new Color32(249, 239, 219, 255);

        [SerializeField, Min(0), Tooltip("모서리 장식의 크기(Canvas 픽셀)입니다.")] private float cornerLength = 10;
        [SerializeField, Min(0), Tooltip("금색 외곽선의 두께(Canvas 픽셀)입니다.")] private float lineWidth = 1;
        [SerializeField, Tooltip("금색 테두리의 기본색입니다.")] private Color borderColor = Divider;
        [SerializeField, Tooltip("자원 패널처럼 위쪽 가장자리를 평평하게 표시합니다.")] private bool flatTop;

        private static readonly Vector2[] WindowCorner =
        {
            new Vector2(0, 14), new Vector2(4, 14), new Vector2(4, 9), new Vector2(9, 9),
            new Vector2(9, 4), new Vector2(14, 4), new Vector2(14, 0)
        };

        private readonly Vector2[] contour = new Vector2[52];
        private readonly Vector2[] insetDirections = new Vector2[52];
        private bool window;
        private TacticalFrameKind shape;
        internal float CornerLength => cornerLength;

        internal bool FlatTop
        {
            get => flatTop;
            set { flatTop = value; SetVerticesDirty(); }
        }

        internal void Configure(Color32 glass, float corner)
        {
            color = glass;
            cornerLength = corner;
            SetVerticesDirty();
        }

        internal void Style(float corner, float line, Color border)
        {
            if (corner == cornerLength && line == lineWidth && border == borderColor) return;
            cornerLength = corner;
            lineWidth = line;
            borderColor = border;
            SetVerticesDirty();
        }

        internal void ConfigureWindow(Color fill, Color edge)
        {
            window = true;
            color = fill;
            borderColor = edge;
            SetVerticesDirty();
        }

        internal void UseShape(TacticalFrameKind kind)
        {
            if (shape == kind) return;
            shape = kind;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            float shortSide = Mathf.Min(rect.width, rect.height);
            if (shortSide < 2) return;
            if (shape != TacticalFrameKind.Legacy)
            {
                PopulateShape(mesh, rect);
                return;
            }

            int count = window ? BuildWindowContour(rect) : BuildContour(rect);
            FillContour(mesh, rect, count);
            if (window)
            {
                AddBand(mesh, count, 2, 3, borderColor);
                AddBand(mesh, count, 6.5f, 7.5f, new Color32(123, 105, 79, 255));
                return;
            }

            float line = Mathf.Clamp(lineWidth, 0, shortSide * .05f);
            if (line <= 0) return;
            AddBand(mesh, count, 0, line * 1.9f, new Color32(46, 32, 19, 230));
            AddBand(mesh, count, line * .25f, line * 1.25f, borderColor);
            float gap = Mathf.Min(2.6f, shortSide * .07f);
            Color highlight = Color.Lerp(borderColor, Accent, .7f);
            AddBand(mesh, count, line + gap, line * 1.7f + gap, highlight);
        }

        private void FillContour(VertexHelper mesh, Rect rect, int count)
        {
            mesh.AddVert(rect.center, color, Vector2.zero);
            for (int i = 0; i < count; i++)
                mesh.AddVert(contour[i], color, Vector2.zero);
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                mesh.AddTriangle(0, i + 1, next + 1);
                Vector2 before = (contour[i] - contour[(i + count - 1) % count]).normalized;
                Vector2 after = (contour[next] - contour[i]).normalized;
                Vector2 sum = before + after;
                // 시계 방향 윤곽에서 양쪽 선을 같은 거리만큼 안으로 옮긴 교점이다.
                insetDirections[i] = new Vector2(sum.y, -sum.x) / (1 + Vector2.Dot(before, after));
            }
        }

        private void PopulateShape(VertexHelper mesh, Rect rect)
        {
            float left = rect.xMin, right = rect.xMax, top = rect.yMax, bottom = rect.yMin;
            float mid = rect.center.x;
            float line = Mathf.Max(0.7f, lineWidth);
            Color softEdge = Color.Lerp(borderColor, new Color32(134, 105, 72, 255), .52f);
            switch (shape)
            {
                case TacticalFrameKind.Resources:
                    FillRect(mesh, rect, color, new Color(color.r, color.g, color.b, 0));
                    Edge(mesh, left + 1, bottom, left + 1, top, line, borderColor);
                    break;
                case TacticalFrameKind.Base:
                    float cut = Mathf.Min(10, rect.height * .18f);
                    float shoulder = bottom + cut * .8f;
                    contour[0] = new Vector2(left + cut, top);
                    contour[1] = new Vector2(right - cut, top);
                    contour[2] = new Vector2(right, top - cut);
                    contour[3] = new Vector2(right, shoulder + cut);
                    contour[4] = new Vector2(right - cut, shoulder);
                    contour[5] = new Vector2(mid + 6, shoulder - 2);
                    contour[6] = new Vector2(mid, bottom);
                    contour[7] = new Vector2(mid - 6, shoulder - 2);
                    contour[8] = new Vector2(left + cut, shoulder);
                    contour[9] = new Vector2(left, shoulder + cut);
                    contour[10] = new Vector2(left, top - cut);
                    FillContour(mesh, rect, 11);
                    AddBand(mesh, 11, .5f, .5f + Mathf.Max(1.2f, line), borderColor);
                    break;
                case TacticalFrameKind.Minimap:
                    FillRect(mesh, rect, color, color);
                    Edge(mesh, left + 1, top - 1, right - 1, top - 1, .8f, softEdge);
                    Edge(mesh, left + 1, bottom + 1, right - 1, bottom + 1, .8f, softEdge);
                    Edge(mesh, left + 1, top - 1, left + 1, bottom + 1, .8f, softEdge);
                    Edge(mesh, right - 1, top - 1, right - 1, bottom + 1, .8f, softEdge);
                    Corners(mesh, rect, 1.5f, 10, line, borderColor);
                    Corners(mesh, rect, 4, 7, .65f, borderColor);
                    Edge(mesh, mid, top - 2.5f, mid, top + .5f, 1.5f, borderColor);
                    Edge(mesh, mid, bottom - .5f, mid, bottom + 2.5f, 1.5f, borderColor);
                    Edge(mesh, left, rect.center.y, left + 3, rect.center.y, 1.5f, borderColor);
                    Edge(mesh, right - 3, rect.center.y, right, rect.center.y, 1.5f, borderColor);
                    break;
                case TacticalFrameKind.SquadSlot:
                    FillRect(mesh, rect, color, color);
                    Edge(mesh, right - .5f, bottom + 7, right - .5f, top - 7, .7f, softEdge);
                    if (lineWidth > 1)
                    {
                        Edge(mesh, left + 4, bottom + 1, right - 4, bottom + 1, 2.4f, borderColor);
                        Edge(mesh, left + 4, bottom + 1, left + 4, bottom + 5, 1.25f, borderColor);
                        Edge(mesh, right - 4, bottom + 1, right - 4, bottom + 5, 1.25f, borderColor);
                    }
                    break;
                case TacticalFrameKind.AllSquads:
                    int octagon = BuildOctagon(rect, Mathf.Min(12, rect.height * .32f));
                    FillContour(mesh, rect, octagon);
                    AddBand(mesh, octagon, .5f, .5f + line, borderColor);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float sideX = side < 0 ? left + 4 : right - 4;
                        Edge(mesh, sideX, rect.center.y + 4, sideX - side * 6, top - 7, .75f, borderColor);
                        Edge(mesh, sideX, rect.center.y - 4, sideX - side * 6, bottom + 7, .75f, borderColor);
                    }
                    break;
                case TacticalFrameKind.TrainingAction:
                    float radius = Mathf.Min(rect.width, rect.height) * .46f;
                    for (int i = 0; i < 4; i++)
                        Arc(mesh, rect.center, radius, i * 90 + 9, (i + 1) * 90 - 9, line, borderColor);
                    break;
                case TacticalFrameKind.ConstructionAction:
                    Edge(mesh, left + 2, bottom + 2, right - 2, bottom + 2, line, borderColor);
                    Edge(mesh, left + 2, bottom + 2, left + 2, top - 10, line, borderColor);
                    Edge(mesh, left + 2, top - 10, left + 10, top - 2, line, borderColor);
                    Edge(mesh, left + 10, top - 2, right - 2, top - 2, line, borderColor);
                    break;
                case TacticalFrameKind.TrainingWindow:
                    int rounded = BuildTrainingWindow(rect);
                    FillContour(mesh, rect, rounded);
                    AddBand(mesh, rounded, 1, 2.6f, borderColor);
                    AddBand(mesh, rounded, 6, 7.2f, softEdge);
                    break;
                case TacticalFrameKind.ConstructionWindow:
                    FillRect(mesh, rect, color, color);
                    Outline(mesh, rect, 3, .85f, borderColor);
                    Outline(mesh, rect, 8, .6f, softEdge);
                    Corners(mesh, rect, 0, 16, .65f, softEdge);
                    Corners(mesh, rect, 5.5f, 12, .9f, borderColor);
                    break;
                case TacticalFrameKind.DashboardWindow:
                    FillRect(mesh, rect, color, color);
                    Edge(mesh, left + 12, top - 2, right - 12, top - 2, 1, borderColor);
                    Edge(mesh, left + 12, bottom + 2, right - 12, bottom + 2, 1, borderColor);
                    Edge(mesh, left + 2, bottom + 10, left + 2, top - 10, 1, softEdge);
                    Edge(mesh, right - 2, bottom + 10, right - 2, top - 10, 1, softEdge);
                    Corners(mesh, rect, 4, 11, .75f, borderColor);
                    Corners(mesh, rect, 0, 10, .65f, softEdge);
                    break;
            }
        }

        private int BuildOctagon(Rect rect, float cut)
        {
            float l = rect.xMin, r = rect.xMax, t = rect.yMax, b = rect.yMin;
            contour[0] = new Vector2(l + cut, t);
            contour[1] = new Vector2(r - cut, t);
            contour[2] = new Vector2(r, t - cut);
            contour[3] = new Vector2(r, b + cut);
            contour[4] = new Vector2(r - cut, b);
            contour[5] = new Vector2(l + cut, b);
            contour[6] = new Vector2(l, b + cut);
            contour[7] = new Vector2(l, t - cut);
            return 8;
        }

        private int BuildTrainingWindow(Rect rect)
        {
            float l = rect.xMin, r = rect.xMax, t = rect.yMax, b = rect.yMin, mid = rect.center.x;
            float radius = Mathf.Min(40, Mathf.Min(rect.width, rect.height) * .2f);
            int count = 0;
            contour[count++] = new Vector2(mid, t - radius * .25f);
            for (int i = 1; i <= 10; i++)
            {
                float u = i * .1f;
                float arch = (Mathf.Sin(u * Mathf.PI) - .72f * u) * radius * .84f;
                contour[count++] = new Vector2(Mathf.Lerp(mid, r - radius, u), t - radius * .25f + arch);
            }
            for (int side = 0; side < 4; side++)
            {
                bool right = side < 2;
                bool top = side == 0 || side == 3;
                var center = new Vector2(right ? r - radius : l + radius, top ? contour[10].y - radius : b + radius);
                for (int i = side == 0 ? 1 : 0; i <= 7; i++)
                {
                    float angle = (90 - side * 90 - i * (90f / 7)) * Mathf.Deg2Rad;
                    contour[count++] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                }
            }
            // 오른쪽 어깨의 윤곽을 좌우 대칭으로 이어 중앙의 원소 문장 뒤에서 만난다.
            for (int i = 9; i >= 1; i--)
            {
                Vector2 otherSide = contour[i];
                contour[count++] = new Vector2(2 * mid - otherSide.x, otherSide.y);
            }
            return count;
        }

        private static void FillRect(VertexHelper mesh, Rect rect, Color left, Color right)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), left, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMax), right, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin), right, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMin), left, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private static void Outline(VertexHelper mesh, Rect rect, float inset, float width, Color ink)
        {
            float l = rect.xMin + inset, r = rect.xMax - inset, t = rect.yMax - inset, b = rect.yMin + inset;
            Edge(mesh, l, t, r, t, width, ink);
            Edge(mesh, r, t, r, b, width, ink);
            Edge(mesh, r, b, l, b, width, ink);
            Edge(mesh, l, b, l, t, width, ink);
        }

        private static void Corners(VertexHelper mesh, Rect rect, float inset, float length, float width, Color ink)
        {
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            {
                float startX = x < 0 ? rect.xMin + inset : rect.xMax - inset;
                float startY = y < 0 ? rect.yMin + inset : rect.yMax - inset;
                Edge(mesh, startX, startY, startX - x * length, startY, width, ink);
                Edge(mesh, startX, startY, startX, startY - y * length, width, ink);
            }
        }

        private static void Arc(VertexHelper mesh, Vector2 center, float radius, float start, float end, float width, Color ink)
        {
            Vector2 last = center + new Vector2(Mathf.Cos(start * Mathf.Deg2Rad), Mathf.Sin(start * Mathf.Deg2Rad)) * radius;
            for (int i = 1; i <= 8; i++)
            {
                float angle = Mathf.Lerp(start, end, i / 8f) * Mathf.Deg2Rad;
                Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Edge(mesh, last.x, last.y, point.x, point.y, width, ink);
                last = point;
            }
        }

        private static void Edge(VertexHelper mesh, float x1, float y1, float x2, float y2, float width, Color ink)
        {
            Vector2 start = new Vector2(x1, y1), end = new Vector2(x2, y2);
            Vector2 offset = new Vector2(y2 - y1, x1 - x2).normalized * (width * .5f);
            int first = mesh.currentVertCount;
            mesh.AddVert(start - offset, ink, Vector2.right);
            mesh.AddVert(end - offset, ink, Vector2.right);
            mesh.AddVert(end + offset, ink, Vector2.right);
            mesh.AddVert(start + offset, ink, Vector2.right);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }

        private int BuildWindowContour(Rect rect)
        {
            for (int i = 0; i < WindowCorner.Length; i++)
            {
                Vector2 p = WindowCorner[i];
                contour[i] = new Vector2(rect.xMin + p.x, rect.yMax - p.y);
                contour[i + 7] = new Vector2(rect.xMax - p.y, rect.yMax - p.x);
                contour[i + 14] = new Vector2(rect.xMax - p.x, rect.yMin + p.y);
                contour[i + 21] = new Vector2(rect.xMin + p.y, rect.yMin + p.x);
            }
            return WindowCorner.Length * 4;
        }

        private int BuildContour(Rect rect)
        {
            float l = rect.xMin, r = rect.xMax, t = rect.yMax, b = rect.yMin, mid = rect.center.x;
            float unit = Mathf.Clamp(cornerLength / 15f, 0, Mathf.Min(rect.width / 72f, rect.height / 40f));
            if (unit <= 0)
            {
                contour[0] = new Vector2(l, t);
                contour[1] = new Vector2(r, t);
                contour[2] = new Vector2(r, b);
                contour[3] = new Vector2(l, b);
                return 4;
            }

            float top = t - (flatTop ? 0 : 7 * unit);
            float bottom = b + 12 * unit;
            contour[0] = new Vector2(l + 13 * unit, top);
            contour[1] = new Vector2(mid - 14 * unit, top);
            contour[2] = new Vector2(mid, t);
            contour[3] = new Vector2(mid + 14 * unit, top);
            contour[4] = new Vector2(r - 13 * unit, top);
            contour[5] = new Vector2(r - 13 * unit, top - 4 * unit);
            contour[6] = new Vector2(r - 4 * unit, top - 4 * unit);
            contour[7] = new Vector2(r - 4 * unit, top - 11 * unit);
            contour[8] = new Vector2(r, top - 11 * unit);
            contour[9] = new Vector2(r, bottom + 9 * unit);
            contour[10] = new Vector2(r - 13 * unit, bottom);
            contour[11] = new Vector2(mid + 18 * unit, bottom);
            contour[12] = new Vector2(mid, b);
            contour[13] = new Vector2(mid - 18 * unit, bottom);
            contour[14] = new Vector2(l + 13 * unit, bottom);
            contour[15] = new Vector2(l, bottom + 9 * unit);
            contour[16] = new Vector2(l, top - 11 * unit);
            contour[17] = new Vector2(l + 4 * unit, top - 11 * unit);
            contour[18] = new Vector2(l + 4 * unit, top - 4 * unit);
            contour[19] = new Vector2(l + 13 * unit, top - 4 * unit);
            return 20;
        }

        private void AddBand(VertexHelper mesh, int count, float outer, float inner, Color32 ink)
        {
            int start = mesh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                // UV.x가 1인 금속 테두리에는 배경 블러를 적용하지 않는다.
                mesh.AddVert(contour[i] + insetDirections[i] * outer, ink, Vector2.right);
                mesh.AddVert(contour[i] + insetDirections[i] * inner, ink, Vector2.right);
            }
            for (int i = 0; i < count; i++)
            {
                int a = start + i * 2;
                int b = start + (i + 1) % count * 2;
                mesh.AddTriangle(a, b, b + 1);
                mesh.AddTriangle(a, b + 1, a + 1);
            }
        }
    }
}
