using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>전장 밖 메뉴의 미리보기 옆에 얇은 타원 궤도를 그린다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuOrbitGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            const int segments = 80;
            for (int orbit = 0; orbit < 3; orbit++)
            {
                float phase = (orbit * 21 - 19) * Mathf.Deg2Rad;
                float sine = Mathf.Sin(phase), cosine = Mathf.Cos(phase);
                float x = rect.width * (.39f - orbit * .064f);
                float y = rect.height * (.24f - orbit * .035f);
                if (x <= 0 || y <= 0) continue;
                Vector2 Rotate(Vector2 value) => new(
                    value.x * cosine - value.y * sine,
                    value.x * sine + value.y * cosine);
                int start = mesh.currentVertCount;
                for (int index = 0; index <= segments; index++)
                {
                    float angle = index * (2 * Mathf.PI / segments);
                    var p = new Vector2(Mathf.Cos(angle) * x, Mathf.Sin(angle) * y);
                    Vector2 position = rect.center + Rotate(p);
                    Vector2 offset = Rotate(new Vector2(p.x / (x * x), p.y / (y * y))).normalized * .52f;
                    mesh.AddVert(position - offset, color, Vector2.zero);
                    mesh.AddVert(position + offset, color, Vector2.zero);
                    if (index == 0) continue;
                    int vertex = start + 2 * index;
                    mesh.AddTriangle(vertex - 2, vertex, vertex + 1);
                    mesh.AddTriangle(vertex - 2, vertex + 1, vertex - 1);
                }
            }
        }
    }
}
