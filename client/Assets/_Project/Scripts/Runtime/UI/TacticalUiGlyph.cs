using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal enum TacticalGlyph
    {
        Core, Population, Transfer, Base, Grow, Build, Attack, Range, Health, Time, Satellite, Victory, Convert, Guard
    }

    /// <summary>폰트에 의존하지 않는 전술 HUD의 금색 기호를 그린다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TacticalUiGlyph : MaskableGraphic
    {
        private TacticalGlyph glyph;

        /// <summary>부모의 왼쪽 위를 기준으로 Canvas 픽셀 위치에 기호를 배치한다.</summary>
        internal static RectTransform Add(Transform parent, string name, TacticalGlyph glyph,
            float x, float y, float width, float height, Color color)
        {
            var icon = new GameObject(name, typeof(RectTransform), typeof(TacticalUiGlyph)).GetComponent<TacticalUiGlyph>();
            var rect = icon.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            icon.glyph = glyph;
            icon.color = color;
            icon.raycastTarget = false;
            return rect;
        }

        internal static string Roman(int number) => number switch
        {
            1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V",
            _ => number.ToString(CultureInfo.InvariantCulture)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (Mathf.Min(rect.width, rect.height) < 2) return;
            var pen = new GlyphPen(mesh, rect, color, glyph == TacticalGlyph.Transfer ? 46 : 24);
            switch (glyph)
            {
                case TacticalGlyph.Core:
                    pen.Path(12, 1, 21, 6, 21, 18, 12, 23, 3, 18, 3, 6, 12, 1);
                    pen.Path(12, 6, 17, 9, 17, 15, 12, 18, 7, 15, 7, 9, 12, 6);
                    pen.Path(7, 9, 12, 12, 17, 9);
                    pen.Path(12, 12, 12, 18);
                    break;
                case TacticalGlyph.Population:
                    DrawPeople(pen, 12);
                    break;
                case TacticalGlyph.Transfer:
                    DrawPeople(pen, 10);
                    pen.Path(19, 12, 28, 12, 25.5f, 9.5f);
                    pen.Path(28, 12, 25.5f, 14.5f);
                    DrawPeople(pen, 37);
                    break;
                case TacticalGlyph.Base:
                    pen.Path(12, 2, 22, 21, 2, 21, 12, 2);
                    pen.Path(5, 19, 12, 14, 19, 19);
                    pen.Path(7, 19, 12, 8, 17, 19);
                    pen.Path(3, 21, 12, 18, 21, 21);
                    break;
                case TacticalGlyph.Grow:
                    pen.Path(12, 22, 12, 13, 11, 9, 8, 6, 3, 5, 4, 10, 7, 13, 12, 13);
                    pen.Path(12, 13, 14, 8, 17, 6, 22, 5, 20, 10, 17, 13, 12, 13);
                    break;
                case TacticalGlyph.Build:
                    pen.Path(2, 21, 22, 21, 22, 15, 18, 15, 18, 10, 15, 10, 15, 5, 9, 5, 9, 10, 6, 10, 6, 15, 2, 15, 2, 21);
                    pen.Path(10, 20, 10, 16, 14, 16, 14, 20);
                    pen.Path(12, 8, 12, 10);
                    break;
                case TacticalGlyph.Attack:
                    pen.Path(5, 19, 19, 5, 21, 3, 21, 7, 11, 17, 5, 19, 3, 21);
                    pen.Path(5, 14, 10, 19);
                    pen.Path(3, 3, 7, 3, 16, 12);
                    pen.Path(3, 3, 3, 7, 9, 13);
                    pen.Path(15, 15, 21, 21);
                    pen.Path(14, 19, 19, 14);
                    break;
                case TacticalGlyph.Range:
                    pen.Path(2, 8, 2, 16);
                    pen.Path(22, 8, 22, 16);
                    pen.Path(8, 9, 4, 12, 8, 15);
                    pen.Path(4, 12, 20, 12, 16, 9);
                    pen.Path(20, 12, 16, 15);
                    break;
                case TacticalGlyph.Health:
                    pen.Path(12, 21, 3.8f, 13, 2.2f, 10, 2.5f, 7, 4.4f, 4.8f, 7.5f, 4.3f, 10, 5.4f, 12, 7.4f,
                        14, 5.4f, 16.5f, 4.3f, 19.6f, 4.8f, 21.5f, 7, 21.8f, 10, 20.2f, 13, 12, 21);
                    break;
                case TacticalGlyph.Time:
                    pen.Path(5, 2, 19, 2);
                    pen.Path(5, 22, 19, 22);
                    pen.Path(7, 2, 7, 6, 8, 9, 12, 12, 16, 15, 17, 18, 17, 22);
                    pen.Path(17, 2, 17, 6, 16, 9, 12, 12, 8, 15, 7, 18, 7, 22);
                    pen.Path(7, 20, 12, 17, 17, 20);
                    break;
                case TacticalGlyph.Satellite:
                    pen.Oval(12, 12, 6.8f, 6.8f, 0, 0, 360);
                    pen.Oval(12, 12, 11.5f, 4.2f, -32, 0, 360);
                    break;
                case TacticalGlyph.Victory:
                    pen.Path(6, 3, 18, 3, 17.5f, 10, 16, 13, 12, 16, 8, 13, 6.5f, 10, 6, 3);
                    pen.Path(6, 5, 2, 5, 2, 8, 3.5f, 11, 8, 12);
                    pen.Path(18, 5, 22, 5, 22, 8, 20.5f, 11, 16, 12);
                    pen.Path(12, 16, 12, 21);
                    pen.Path(7, 22, 17, 22);
                    break;
                case TacticalGlyph.Convert:
                    pen.Path(2, 11, 5, 7, 21, 7, 17, 3);
                    pen.Path(21, 7, 17, 11);
                    pen.Path(22, 13, 19, 17, 3, 17, 7, 13);
                    pen.Path(3, 17, 7, 21);
                    break;
                case TacticalGlyph.Guard:
                    pen.Path(12, 2, 21, 5.5f, 20, 14, 17, 18, 12, 22, 7, 18, 4, 14, 3, 5.5f, 12, 2);
                    pen.Path(12, 7, 12, 17);
                    pen.Path(8, 12, 16, 12);
                    break;
            }
        }

        private static void DrawPeople(GlyphPen pen, float x)
        {
            pen.Oval(x, 7.5f, 2.5f, 2.5f, 0, 0, 360);
            pen.Oval(x - 6, 9.3f, 1.85f, 1.85f, 0, 0, 360);
            pen.Oval(x + 6, 9.3f, 1.85f, 1.85f, 0, 0, 360);
            pen.Path(x - 4, 19, x - 4, 16, x - 2.5f, 13, x + 2.5f, 13, x + 4, 16, x + 4, 19, x - 4, 19);
            pen.Path(x - 6, 18.5f, x - 10, 18.5f, x - 9.8f, 16, x - 8, 13.6f, x - 5.5f, 13.6f);
            pen.Path(x + 6, 18.5f, x + 10, 18.5f, x + 9.8f, 16, x + 8, 13.6f, x + 5.5f, 13.6f);
        }

        /// <summary>아이콘 설계 좌표를 비율에 맞춰 Canvas 메시의 선으로 옮긴다.</summary>
        private readonly struct GlyphPen
        {
            private readonly VertexHelper mesh;
            private readonly Color32 ink;
            private readonly Vector2 origin;
            private readonly float scale;
            private readonly float weight;

            internal GlyphPen(VertexHelper mesh, Rect target, Color32 ink, float width)
            {
                this.mesh = mesh;
                this.ink = ink;
                scale = Mathf.Min(target.width / width, target.height / 24);
                origin = target.center + new Vector2(-width * .5f, 12) * scale;
                weight = Mathf.Max(.8f, 1.35f * scale);
            }

            internal void Path(params float[] coordinates)
            {
                for (int i = 2; i < coordinates.Length; i += 2)
                    Line(new Vector2(coordinates[i - 2], coordinates[i - 1]), new Vector2(coordinates[i], coordinates[i + 1]));
            }

            internal void Oval(float x, float y, float radiusX, float radiusY, float tilt, float first, float last)
            {
                var center = new Vector2(x, y);
                float sine = Mathf.Sin(tilt * Mathf.Deg2Rad), cosine = Mathf.Cos(tilt * Mathf.Deg2Rad);
                Vector2 Point(float degrees)
                {
                    float angle = degrees * Mathf.Deg2Rad;
                    float dx = radiusX * Mathf.Cos(angle), dy = radiusY * Mathf.Sin(angle);
                    return center + new Vector2(dx * cosine - dy * sine, dx * sine + dy * cosine);
                }
                const int segments = 20;
                Vector2 previous = Point(first);
                for (int i = 1; i <= segments; i++)
                {
                    Vector2 next = Point(Mathf.Lerp(first, last, i / (float)segments));
                    Line(previous, next);
                    previous = next;
                }
            }

            private void Line(Vector2 first, Vector2 last)
            {
                Vector2 start = origin + new Vector2(first.x, -first.y) * scale;
                Vector2 end = origin + new Vector2(last.x, -last.y) * scale;
                Vector2 tangent = (end - start).normalized;
                Vector2 normal = new Vector2(tangent.y, -tangent.x) * (weight * .5f);
                start -= tangent * (weight * .15f);
                end += tangent * (weight * .15f);
                int index = mesh.currentVertCount;
                mesh.AddVert(start - normal, ink, Vector2.zero);
                mesh.AddVert(end - normal, ink, Vector2.zero);
                mesh.AddVert(end + normal, ink, Vector2.zero);
                mesh.AddVert(start + normal, ink, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
        }
    }
}
