using UnityEngine;

namespace ElementalLegion.Client.UI
{
    /// <summary>메뉴의 설계 비율을 유지하고 작은 캔버스나 큰 UI 배율에서 가장자리가 잘리지 않게 한다.</summary>
    [RequireComponent(typeof(RectTransform))]
    internal sealed class MenuCanvasFit : MonoBehaviour
    {
        private RectTransform canvas, panel;
        private float cap;

        internal void Initialize(RectTransform parentCanvas, float maximumScale = 1)
        {
            canvas = parentCanvas;
            panel = (RectTransform)transform;
            cap = maximumScale;
            Fit();
        }

        private void OnEnable() => Fit();
        private void OnRectTransformDimensionsChange() => Fit();

        private void Fit()
        {
            if (canvas == null || panel == null || panel.rect.width <= 0 || panel.rect.height <= 0) return;
            float scale = Mathf.Clamp(Mathf.Min((canvas.rect.width - 34) / panel.rect.width,
                (canvas.rect.height - 32) / panel.rect.height), .01f, cap);
            if (!Mathf.Approximately(panel.localScale.x, scale)) panel.localScale = Vector3.one * scale;
        }
    }
}
