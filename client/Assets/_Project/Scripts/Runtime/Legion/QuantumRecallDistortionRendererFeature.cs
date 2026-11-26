using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.Legion
{
    /// <summary>시전 중인 분대나 귀환 직후의 위치 주변에 월드 색 굴절을 합성한다.</summary>
    public sealed class QuantumRecallDistortionRendererFeature : ScriptableRendererFeature
    {
        [SerializeField, Tooltip("투명 월드까지 그린 카메라 색을 국소 굴절하는 셰이더입니다.")]
        private Shader distortionShader;

        internal readonly struct Lens
        {
            internal readonly Vector3 Center;
            internal readonly float Radius, Strength, Wave, Contraction;

            internal Lens(Vector3 center, float radius, float strength, float wave, float contraction)
            {
                Center = center;
                Radius = radius;
                Strength = Mathf.Clamp(strength, 0f, 1.5f);
                Wave = wave;
                Contraction = Mathf.Clamp01(contraction);
            }
        }

        private readonly struct CameraLens
        {
            internal readonly ElementalVisuals Owner;
            internal readonly Lens Lens;
            internal readonly int Frame;

            internal CameraLens(ElementalVisuals owner, Lens lens)
            { Owner = owner; Lens = lens; Frame = Time.frameCount; }
        }

        private static readonly Dictionary<WorldCamera, CameraLens> Cameras = new Dictionary<WorldCamera, CameraLens>();
        private DistortionPass pass;
        private Material material;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearCameras() => Cameras.Clear();

        internal static void Publish(WorldCamera camera, ElementalVisuals owner, Lens lens)
        {
            if (lens.Strength > 0) Cameras[camera] = new CameraLens(owner, lens);
            else Clear(camera, owner);
        }

        internal static void Clear(WorldCamera camera, ElementalVisuals owner)
        {
            if (!ReferenceEquals(camera, null) && Cameras.TryGetValue(camera, out CameraLens entry) && entry.Owner == owner)
                Cameras.Remove(camera);
        }

        public override void Create()
        {
            Dispose(true);
            if (distortionShader == null || !distortionShader.isSupported) return;
            material = CoreUtils.CreateEngineMaterial(distortionShader);
            pass = new DistortionPass(material);
        }

        protected override void Dispose(bool disposing)
        {
            pass = null;
            CoreUtils.Destroy(material);
            material = null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref CameraData cameraData = ref renderingData.cameraData;
            WorldCamera camera = cameraData.camera;
            if (pass == null || camera == null || cameraData.cameraType != CameraType.Game ||
                cameraData.renderType != CameraRenderType.Base || !cameraData.resolveFinalTarget ||
                !cameraData.isDefaultViewport || camera.stereoEnabled ||
                !Cameras.TryGetValue(camera, out CameraLens entry) || entry.Frame != Time.frameCount ||
                entry.Owner == null || !entry.Owner.isActiveAndEnabled)
                return;

            Lens lens = entry.Lens;
            if (!TryProject(camera, lens, out Vector4 area)) return;

            pass.Area = area;
            pass.Motion = new Vector4(lens.Strength, lens.Wave, lens.Contraction, 0);
            renderer.EnqueuePass(pass);
        }

        private static bool TryProject(WorldCamera camera, Lens lens, out Vector4 area)
        {
            area = default;
            if (lens.Strength <= 0 || lens.Radius <= 0) return false;
            Vector3 center = camera.WorldToViewportPoint(lens.Center);
            if (center.z <= camera.nearClipPlane) return false;

            Vector3 right = camera.WorldToViewportPoint(lens.Center + camera.transform.right * lens.Radius);
            Vector3 top = camera.WorldToViewportPoint(lens.Center + camera.transform.up * lens.Radius);
            float radiusX = Mathf.Abs(right.x - center.x), radiusY = Mathf.Abs(top.y - center.y);
            if (radiusX <= 0f || radiusY <= 0f) return false;
            // 카메라가 분대에 가까워져도 주변 시야를 가리지 않도록 화면 기준 반경을 제한한다.
            float limit = Mathf.Min(1f, .34f / Mathf.Max(radiusX, radiusY));
            radiusX *= limit;
            radiusY *= limit;
            if (center.x + radiusX < 0 || center.x - radiusX > 1 || center.y + radiusY < 0 || center.y - radiusY > 1)
                return false;
            area = new Vector4(center.x, center.y, radiusX, radiusY);
            return true;
        }

        private sealed class DistortionPass : ScriptableRenderPass
        {
            private const string PassName = "Quantum Recall Refraction";
            private static readonly ProfilingSampler Sampler = new ProfilingSampler(PassName);
            private static readonly int SourceId = Shader.PropertyToID("_BlitTexture");
            private static readonly int ScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int SourceScaleId = Shader.PropertyToID("_RecallSourceScale");
            private static readonly int LensId = Shader.PropertyToID("_RecallLens");
            private static readonly int MotionId = Shader.PropertyToID("_RecallMotion");

            private readonly Material material;
            private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            internal Vector4 Area, Motion;

            internal DistortionPass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            private sealed class PassData
            {
                internal TextureHandle Source, Destination;
                internal Material Material;
                internal MaterialPropertyBlock Properties;
                internal Vector4 Area, Motion;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                TextureHandle source = resources.activeColorTexture;
                if (!source.IsValid() || graph.GetRenderTargetInfo(source).bindMS) return;

                TextureDesc descriptor = graph.GetTextureDesc(source);
                descriptor.name = PassName;
                descriptor.clearBuffer = false;
                descriptor.msaaSamples = MSAASamples.None;
                descriptor.bindTextureMS = false;
                descriptor.depthBufferBits = DepthBits.None;
                TextureHandle destination = graph.CreateTexture(descriptor);
                using (IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass<PassData>(PassName, out PassData data, Sampler))
                {
                    data.Source = source;
                    data.Destination = destination;
                    data.Material = material;
                    data.Properties = properties;
                    data.Area = Area;
                    data.Motion = Motion;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (PassData payload, RasterGraphContext context) => Draw(payload, context));
                }

                // 후처리와 화면 오버레이는 이미 굴절을 적용한 월드 색을 이어서 사용한다.
                resources.cameraColor = destination;
            }

            private static void Draw(PassData data, RasterGraphContext context)
            {
                RTHandle source = data.Source;
                Vector4 scale = source.useScaling ? source.rtHandleProperties.rtHandleScale : Vector4.one;
                TextureUVOrigin origin = context.GetTextureUVOrigin(data.Source);
                bool flip = origin != context.GetTextureUVOrigin(data.Destination);
                Vector4 area = data.Area;
                if (origin == TextureUVOrigin.TopLeft) area.y = 1 - area.y;

                MaterialPropertyBlock block = data.Properties;
                block.SetTexture(SourceId, (Texture)data.Source);
                block.SetVector(ScaleBiasId, flip ? new Vector4(scale.x, -scale.y, 0, scale.y) : new Vector4(scale.x, scale.y, 0, 0));
                block.SetVector(SourceScaleId, scale);
                block.SetVector(LensId, area);
                block.SetVector(MotionId, data.Motion);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 0, MeshTopology.Triangles, 3, 1, block);
            }
        }
    }
}
