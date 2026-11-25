using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>설정 메뉴의 원형 손잡이와 화면 복원까지 남은 시간을 그린다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuSettingsDial : MaskableGraphic
    {
        private const int Segments = 64;
        private bool knob;
        private float progress = 1;

        internal void Knob()
        {
            knob = true;
            SetVerticesDirty();
        }

        internal void SetProgress(float value)
        {
            value = Mathf.Clamp01(value);
            if (progress == value) return;
            progress = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            if (radius <= 0) return;
            if (knob)
            {
                Band(mesh, rect.center, radius, radius * .84f, 1, MenuUiArt.Gold);
                Band(mesh, rect.center, radius * .84f, radius * .67f, 1, MenuUiArt.Surface);
                Band(mesh, rect.center, radius * .67f, 0, 1, MenuUiArt.Gold);
                return;
            }
            Band(mesh, rect.center, radius, radius * .93f, 1, MenuUiArt.Rule);
            Band(mesh, rect.center, radius, radius * .93f, progress, MenuUiArt.Teal);
        }

        private static void Band(VertexHelper mesh, Vector2 center, float outer, float inner, float amount, Color32 color)
        {
            int start = mesh.currentVertCount;
            int count = Mathf.CeilToInt(Segments * amount);
            for (int step = 0; step <= count; step++)
            {
                float angle = Mathf.Min(step / (float)Segments, amount) * Mathf.PI * 2;
                var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                mesh.AddVert(center + direction * outer, color, Vector2.zero);
                mesh.AddVert(center + direction * inner, color, Vector2.zero);
                if (step == 0) continue;
                int next = start + step * 2;
                mesh.AddTriangle(next - 2, next, next + 1);
                mesh.AddTriangle(next - 2, next + 1, next - 1);
            }
        }
    }
}
