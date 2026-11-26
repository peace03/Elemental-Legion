using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>전장 카메라가 보는 지면을 감싸는 직사각형을 미니맵에 그린다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MinimapCameraOutline : MaskableGraphic
    {
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);
        private static readonly Vector2[] ViewportCorners = { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        private Rect viewBounds;
        private float lineWidth;
        private bool hasView;

        internal void Configure(Color tint, float width)
        {
            color = tint;
            lineWidth = Mathf.Clamp(width, .75f, 3);
            raycastTarget = false;
        }

        internal void Observe(UnityEngine.Camera camera, float mapSize)
        {
            if (camera == null || !camera.isActiveAndEnabled || mapSize <= 0)
            {
                Clear();
                return;
            }

            Vector2 min = Vector2.positiveInfinity;
            Vector2 max = Vector2.negativeInfinity;
            foreach (Vector2 corner in ViewportCorners)
            {
                Ray ray = camera.ViewportPointToRay(corner);
                if (!Ground.Raycast(ray, out float distance))
                {
                    Clear();
                    return;
                }

                Vector3 ground = ray.GetPoint(distance);
                if (!float.IsFinite(ground.x) || !float.IsFinite(ground.z))
                {
                    Clear();
                    return;
                }
                var point = new Vector2(ground.x, ground.z);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            // 지도 경계에 닿아도 네 변이 이어지도록 직사각형을 지도 안으로 자른다.
            Rect next = Rect.MinMaxRect(Mathf.Clamp01(min.x / mapSize), Mathf.Clamp01(min.y / mapSize),
                Mathf.Clamp01(max.x / mapSize), Mathf.Clamp01(max.y / mapSize));
            if (next.width <= 0 || next.height <= 0)
            {
                Clear();
                return;
            }
            if (hasView && viewBounds.Equals(next)) return;
            viewBounds = next;
            hasView = true;
            SetVerticesDirty();
        }

        internal void Clear()
        {
            if (!hasView) return;
            hasView = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!hasView) return;

            Rect rect = rectTransform.rect;
            Vector2 min = rect.min + Vector2.Scale(viewBounds.min, rect.size);
            Vector2 size = Vector2.Scale(viewBounds.size, rect.size);
            if (size.x <= 0 || size.y <= 0) return;

            float thickness = Mathf.Min(lineWidth, Mathf.Min(size.x, size.y) * .5f);
            Vector2 inset = Vector2.one * thickness;
            Vector2 innerSize = size - 2 * inset;
            Color32 tint = color;
            foreach (Vector2 corner in ViewportCorners)
            {
                mesh.AddVert(min + Vector2.Scale(size, corner), tint, Vector2.zero);
                mesh.AddVert(min + inset + Vector2.Scale(innerSize, corner), tint, Vector2.zero);
            }
            for (int i = 0; i < ViewportCorners.Length; i++)
            {
                int outer = i * 2;
                int next = (i + 1) % ViewportCorners.Length * 2;
                mesh.AddTriangle(outer, next, next + 1);
                mesh.AddTriangle(outer, next + 1, outer + 1);
            }
        }
    }
}
