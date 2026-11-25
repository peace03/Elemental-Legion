using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>기존 Image 참조를 유지하면서 잘린 모서리와 얇은 테두리를 그린다.</summary>
    [AddComponentMenu("Elemental Legion/UI Frame")]
    public sealed class LegionUiFrame : UnityEngine.UI.Image
    {
        [SerializeField, Min(0), Tooltip("모서리를 잘라 내는 길이(UI 기준 픽셀)입니다.")] private float cornerCut = 10;
        [SerializeField, Min(0), Tooltip("테두리 두께(UI 기준 픽셀)입니다.")] private float lineWidth = 1;
        [SerializeField, Tooltip("표시 전용 테두리 색입니다.")] private Color borderColor = new Color32(177, 155, 113, 220);
        [SerializeField, Min(0.1f), Tooltip("선택과 경보에 반응하는 테두리 빛의 길이(초)입니다.")] private float flareSeconds = .65f;
        private readonly Vector2[] outer = new Vector2[14];
        private readonly Vector2[] inner = new Vector2[14];
        private bool steppedTop;
        private Color flareTint = new Color(0.72f, 1, 1, 1);
        private bool pulseOnEnable, reduceMotion;
        private float flareProgress = -1;
        private Coroutine flare;

        internal void SetSurfaceMotion(bool reduced)
        {
            pulseOnEnable = true;
            reduceMotion = reduced;
            if (reduced && flare != null)
            {
                StopCoroutine(flare);
                flare = null;
                flareProgress = -1;
                SetVerticesDirty();
            }
        }

        internal void Pulse(bool reduced, Color? tint = null)
        {
            reduceMotion = reduced;
            if (!isActiveAndEnabled || reduced || !Application.isPlaying) return;
            flareTint = tint ?? new Color(0.72f, 1, 1, 1);
            if (flare != null) StopCoroutine(flare);
            flare = StartCoroutine(AnimateFlare());
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (pulseOnEnable) Pulse(reduceMotion);
        }

        protected override void OnDisable()
        {
            if (flare != null) StopCoroutine(flare);
            flare = null;
            flareProgress = -1;
            base.OnDisable();
        }

        private IEnumerator AnimateFlare()
        {
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < flareSeconds)
            {
                flareProgress = (Time.unscaledTime - start) / flareSeconds;
                SetVerticesDirty();
                yield return null;
            }
            flareProgress = -1;
            flare = null;
            SetVerticesDirty();
        }

        internal void Style(float corner, float line, Color border)
        {
            cornerCut = corner;
            lineWidth = line;
            borderColor = border;
            SetVerticesDirty();
        }

        internal void UseSteppedTop()
        {
            steppedTop = true;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            float cut = Mathf.Clamp(cornerCut, 0, Mathf.Min(rect.width, rect.height) * 0.5f);
            float line = Mathf.Clamp(lineWidth, 0, Mathf.Min(rect.width, rect.height) * 0.25f);
            int points = Contour(rect, cut, outer);
            Contour(new Rect(rect.x + line, rect.y + line, rect.width - 2 * line, rect.height - 2 * line),
                steppedTop ? cut : Mathf.Max(0, cut - line), inner);
            mesh.AddVert(rect.center, color, Vector2.zero);
            for (int index = 0; index < points; index++) mesh.AddVert(outer[index], color, Vector2.zero);
            for (int index = 0; index < points; index++) mesh.AddTriangle(0, index + 1, (index + 1) % points + 1);
            for (int index = 0; index < points; index++)
            {
                int next = (index + 1) % points;
                int start = mesh.currentVertCount;
                Color from = FlareColor(index);
                Color to = FlareColor(index + 1);
                mesh.AddVert(outer[index], from, Vector2.zero);
                mesh.AddVert(outer[next], to, Vector2.zero);
                mesh.AddVert(inner[next] + (rect.center - inner[next]).normalized * (2 * FlareStrength(index + 1)), to, Vector2.zero);
                mesh.AddVert(inner[index] + (rect.center - inner[index]).normalized * (2 * FlareStrength(index)), from, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private Color FlareColor(int index)
        {
            return Color.Lerp(borderColor, flareTint, FlareStrength(index));
        }

        private float FlareStrength(int index)
        {
            if (flareProgress < 0) return 0;
            float distance = Mathf.Abs(Mathf.DeltaAngle(index * (360f / (steppedTop ? 14 : 8)), flareProgress * 360)) / 90;
            return Mathf.Clamp01(1 - distance) * Mathf.Sin(flareProgress * Mathf.PI);
        }

        private int Contour(Rect rect, float cut, Vector2[] points)
        {
            points[0] = new Vector2(rect.xMin + cut, rect.yMin);
            points[1] = new Vector2(rect.xMax - cut, rect.yMin);
            points[2] = new Vector2(rect.xMax, rect.yMin + cut);
            points[3] = new Vector2(rect.xMax, rect.yMax - cut);
            if (steppedTop)
            {
                float step = cut / 2;
                points[4] = new Vector2(rect.xMax - step, rect.yMax - cut);
                points[5] = new Vector2(rect.xMax - step, rect.yMax - step);
                points[6] = new Vector2(rect.xMax - cut, rect.yMax - step);
                points[7] = new Vector2(rect.xMax - cut, rect.yMax);
                points[8] = new Vector2(rect.xMin + cut, rect.yMax);
                points[9] = new Vector2(rect.xMin + cut, rect.yMax - step);
                points[10] = new Vector2(rect.xMin + step, rect.yMax - step);
                points[11] = new Vector2(rect.xMin + step, rect.yMax - cut);
                points[12] = new Vector2(rect.xMin, rect.yMax - cut);
                points[13] = new Vector2(rect.xMin, rect.yMin + cut);
                return 14;
            }
            points[4] = new Vector2(rect.xMax - cut, rect.yMax);
            points[5] = new Vector2(rect.xMin + cut, rect.yMax);
            points[6] = new Vector2(rect.xMin, rect.yMax - cut);
            points[7] = new Vector2(rect.xMin, rect.yMin + cut);
            return 8;
        }
    }
}
