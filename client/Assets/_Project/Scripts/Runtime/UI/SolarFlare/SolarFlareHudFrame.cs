using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>고정 HUD의 어두운 바탕을 그리고 가장자리를 따라 플레어를 흘려보낸다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SolarFlareHudFrame : MaskableGraphic
    {
        private const int SamplesPerSegment = 12;
        private const int Samples = 8 * SamplesPerSegment;
        private static readonly Color32 Background = new(3, 12, 17, 253);
        private static readonly Color32 TransparentEdge = new(3, 12, 17, 0);

        private static readonly int LayerId = Shader.PropertyToID("_Layer");
        private static readonly int PerimeterId = Shader.PropertyToID("_Perimeter");
        private static readonly int StartId = Shader.PropertyToID("_StartDistance");
        private static readonly int HeadId = Shader.PropertyToID("_FlowHead");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int OpeningId = Shader.PropertyToID("_Opening");
        private static readonly int ElapsedId = Shader.PropertyToID("_Elapsed");
        private static readonly int MotionId = Shader.PropertyToID("_Motion");
        private static readonly int WidthId = Shader.PropertyToID("_SpreadWidth");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int BranchId = Shader.PropertyToID("_BranchStrength");
        private static readonly int HaloId = Shader.PropertyToID("_HaloStrength");

        private SolarFlareGraphic flow;
        private Material flowSource;
        private Material flowMaterial;
        private float flowWidth;
        private float flowSpeed;
        private float phase;
        private float perimeter = -1f;
        private double? startedAt;
        private bool reducedMotion;

        /// <summary>폭과 속도는 로컬 UI 단위이며 시작 위치는 둘레의 비율이다.</summary>
        internal void ConfigureFlow(Material source, float width, float brightness, float haloStrength, float speed, float phaseOffset)
        {
            if (source == null) return;
            if (flow == null)
            {
                var child = new GameObject("HUD Flare Flow", typeof(RectTransform));
                var rect = (RectTransform)child.transform;
                rect.SetParent(rectTransform, false);
                rect.SetAsFirstSibling();
                rect.pivot = rectTransform.pivot;
                ObservatoryUi.Fill(rect);
                flow = child.AddComponent<SolarFlareGraphic>();
                flow.raycastTarget = false;
            }

            if (flowSource != source)
            {
                Release(flowMaterial);
                flowSource = source;
                flowMaterial = new Material(source) { name = "HUD Flare Flow (Instance)" };
                flow.material = flowMaterial;
            }

            flowWidth = Mathf.Max(1f, width);
            flowSpeed = Mathf.Max(0f, speed);
            phase = Mathf.Repeat(phaseOffset, 1f);
            perimeter = -1f;
            startedAt = null;
            brightness = Mathf.Max(0f, brightness);
            haloStrength = Mathf.Clamp01(haloStrength);
            UpdatePerimeter();
            SetStyle(flowMaterial, brightness, haloStrength);
            SetFrame(flowMaterial, phase * perimeter, 0f);
            Material rendered = RenderedCopy();
            if (rendered != null)
            {
                SetStyle(rendered, brightness, haloStrength);
                SetFrame(rendered, phase * perimeter, 0f);
            }
            RefreshVisibility();
        }

        internal void SetReducedMotion(bool reduced)
        {
            if (reducedMotion == reduced) return;
            reducedMotion = reduced;
            if (flow == null) return;

            float motion = reducedMotion ? 0f : 1f;
            flowMaterial.SetFloat(MotionId, motion);
            Material rendered = RenderedCopy();
            if (rendered != null) rendered.SetFloat(MotionId, motion);
        }

        internal void TickFlow(double now)
        {
            if (flow == null || !flow.IsActive() || (reducedMotion && perimeter >= 0f)) return;
            UpdatePerimeter();
            if (perimeter <= 0f) return;

            double elapsed = 0d;
            if (!reducedMotion)
            {
                startedAt ??= now;
                elapsed = System.Math.Max(0d, now - startedAt.Value);
            }
            float head = (float)((phase * perimeter + elapsed * flowSpeed) % perimeter);
            SetFrame(flowMaterial, head, (float)elapsed);
            Material rendered = RenderedCopy();
            if (rendered != null) SetFrame(rendered, head, (float)elapsed);
        }

        private void Update() => TickFlow(Time.unscaledTimeAsDouble);

        protected override void OnEnable()
        {
            base.OnEnable();
            RefreshVisibility();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (gameObject.activeInHierarchy) RefreshVisibility();
        }

        protected override void OnDestroy()
        {
            if (flow != null) Release(flow.gameObject);
            Release(flowMaterial);
            base.OnDestroy();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            perimeter = -1f;
        }

        private void RefreshVisibility()
        {
            if (flow == null) return;
            bool visible = IsActive();
            if (flow.gameObject.activeSelf != visible) flow.gameObject.SetActive(visible);
        }

        private void UpdatePerimeter()
        {
            if (perimeter >= 0f) return;
            flow.Configure(CornerRadius(rectTransform.rect), flowWidth);
            perimeter = flow.PerimeterLength;
        }

        private void SetStyle(Material material, float brightness, float haloStrength)
        {
            material.SetFloat(LayerId, 0f);
            material.SetFloat(StartId, 0f);
            material.SetFloat(RevealId, 1f);
            material.SetFloat(OpeningId, 0f);
            material.SetFloat(MotionId, reducedMotion ? 0f : 1f);
            material.SetFloat(WidthId, flowWidth);
            material.SetFloat(BrightnessId, brightness);
            material.SetFloat(BranchId, 0f);
            material.SetFloat(HaloId, haloStrength);
        }

        private void SetFrame(Material material, float head, float elapsed)
        {
            material.SetFloat(PerimeterId, perimeter);
            material.SetFloat(HeadId, head);
            material.SetFloat(ElapsedId, elapsed);
        }

        private Material RenderedCopy()
        {
            if (flow.canvasRenderer.materialCount == 0) return null;
            Material rendered = flow.canvasRenderer.GetMaterial(0);
            return rendered != null && rendered != flowMaterial && rendered.shader == flowMaterial.shader ? rendered : null;
        }

        private static void Release(Object owned)
        {
            if (owned == null) return;
            if (Application.isPlaying) Destroy(owned);
            else DestroyImmediate(owned);
        }

        private static float CornerRadius(Rect rect) => Mathf.Min(33f, Mathf.Min(rect.width, rect.height) * .3f);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width < 1 || rect.height < 1) return;

            float radius = CornerRadius(rect);
            Vector2 cornerOffset = rect.size * .5f - Vector2.one * radius;
            mesh.AddVert(rect.center, Background, Vector2.zero);
            for (int i = 0; i < Samples; i++)
            {
                float phase = 2 * Mathf.PI * i / Samples;
                int segment = i / SamplesPerSegment;
                float portion = i % SamplesPerSegment / (float)SamplesPerSegment;
                int corner = segment / 2;
                float angle = (90 - 90 * corner) * Mathf.Deg2Rad;
                Vector2 normal, point;
                Vector2 center = Corner(rect.center, cornerOffset, corner);
                if ((segment & 1) == 0)
                {
                    float arcAngle = angle - portion * Mathf.PI * .5f;
                    normal = new Vector2(Mathf.Cos(arcAngle), Mathf.Sin(arcAngle));
                    point = center;
                }
                else
                {
                    normal = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
                    Vector2 next = Corner(rect.center, cornerOffset, (corner + 1) % 4);
                    point = Vector2.Lerp(center, next, portion);
                }

                float ripple = Mathf.Sin(phase * 7 + .4f) * .9f + Mathf.Sin(phase * 11 - .9f) * .4f;
                float height = radius + ripple;
                mesh.AddVert(point + normal * height, Background, Vector2.zero);
                mesh.AddVert(point + normal * (height + 2f), TransparentEdge, Vector2.zero);
            }

            for (int i = 0; i < Samples; i++)
            {
                int from = 1 + i * 2;
                int to = 1 + ((i + 1) % Samples) * 2;
                mesh.AddTriangle(0, from, to);
                mesh.AddTriangle(from, from + 1, to + 1);
                mesh.AddTriangle(from, to + 1, to);
            }
        }

        private static Vector2 Corner(Vector2 center, Vector2 offset, int corner) => center + new Vector2(
            corner < 2 ? offset.x : -offset.x, corner == 0 || corner == 3 ? offset.y : -offset.y);
    }
}
