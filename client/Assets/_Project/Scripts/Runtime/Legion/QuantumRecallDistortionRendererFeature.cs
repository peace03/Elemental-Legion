using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.Legion
{
    /// <summary>시전 중인 분대·원시핵이나 도착 위치 주변에 월드 색 굴절을 합성한다. 자기 연출과 시야 안 상대 연출을 한 패스에서 함께 그린다.</summary>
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

        /// <summary>한 화면에 합성하는 굴절의 기술 상한이다. 셰이더 배열 크기(MAX_LENSES)와 같아야 한다.
        /// 자기 연출 1개와 관측한 상대 연출 최대 7개를 함께 그리며, 초과한 상대 연출은 그 프레임에 생략한다.</summary>
        internal const int MaxLenses = 8;

        // 자기 연출은 프레임마다 한 개를 교체하고, 상대 연출은 프레임마다 다시 모은다.
        private sealed class CameraLenses
        {
            internal ElementalVisuals Owner;
            internal Lens Primary;
            internal int PrimaryFrame = -1, ObservedFrame = -1, ObservedCount;
            internal readonly Lens[] Observed = new Lens[MaxLenses - 1];
        }

        private static readonly Dictionary<WorldCamera, CameraLenses> Cameras = new Dictionary<WorldCamera, CameraLenses>();
        private DistortionPass pass;
        private Material material;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearCameras() => Cameras.Clear();

        internal static void Publish(WorldCamera camera, ElementalVisuals owner, Lens lens)
        {
            if (lens.Strength <= 0) { Clear(camera, owner); return; }
            CameraLenses entry = Entry(camera, owner);
            entry.Primary = lens;
            entry.PrimaryFrame = Time.frameCount;
        }

        /// <summary>
        /// 이번 그리기의 상대 연출 목록을 비운다. 편집기에서는 Time.frameCount가 멈춰 있어 프레임 번호만으로는
        /// 이전 그리기의 렌즈가 지워지지 않고 같은 렌즈가 겹쳐 쌓이므로, 매 그리기 시작에 명시적으로 비운다.
        /// </summary>
        internal static void BeginObserved(WorldCamera camera, ElementalVisuals owner)
        {
            if (ReferenceEquals(camera, null)) return;
            CameraLenses entry = Entry(camera, owner);
            entry.ObservedFrame = Time.frameCount;
            entry.ObservedCount = 0;
        }

        /// <summary>시야 안 상대의 양자 연출을 이번 프레임에 추가한다. 상한을 넘으면 false다.</summary>
        internal static bool PublishObserved(WorldCamera camera, ElementalVisuals owner, Lens lens)
        {
            if (ReferenceEquals(camera, null) || lens.Strength <= 0) return true;
            CameraLenses entry = Entry(camera, owner);
            if (entry.ObservedFrame != Time.frameCount)
            {
                entry.ObservedFrame = Time.frameCount;
                entry.ObservedCount = 0;
            }
            if (entry.ObservedCount == entry.Observed.Length) return false;
            entry.Observed[entry.ObservedCount++] = lens;
            return true;
        }

        internal static void Clear(WorldCamera camera, ElementalVisuals owner)
        {
            if (!ReferenceEquals(camera, null) && Cameras.TryGetValue(camera, out CameraLenses entry) && entry.Owner == owner)
                entry.PrimaryFrame = -1;
        }

        private static CameraLenses Entry(WorldCamera camera, ElementalVisuals owner)
        {
            if (!Cameras.TryGetValue(camera, out CameraLenses entry)) Cameras[camera] = entry = new CameraLenses();
            if (entry.Owner != owner)
            {
                entry.Owner = owner;
                entry.PrimaryFrame = entry.ObservedFrame = -1;
            }
            return entry;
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
                !Cameras.TryGetValue(camera, out CameraLenses entry) ||
                entry.Owner == null || !entry.Owner.isActiveAndEnabled)
                return;

            int frame = Time.frameCount, count = 0;
            if (entry.ObservedFrame == frame)
                for (int index = 0; index < entry.ObservedCount; index++) Add(camera, entry.Observed[index], ref count);
            // 자기 연출을 마지막에 합성해 상대 연출과 겹쳐도 자기 분대의 형상이 우선한다.
            if (entry.PrimaryFrame == frame) Add(camera, entry.Primary, ref count);
            if (count == 0) return;
            pass.Count = count;
            renderer.EnqueuePass(pass);
        }

        private void Add(WorldCamera camera, Lens lens, ref int count)
        {
            if (count == MaxLenses || !TryProject(camera, lens, out Vector4 area)) return;
            pass.Areas[count] = area;
            pass.Motions[count++] = new Vector4(lens.Strength, lens.Wave, lens.Contraction, 0);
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
            private static readonly int LensesId = Shader.PropertyToID("_RecallLenses");
            private static readonly int MotionsId = Shader.PropertyToID("_RecallMotions");
            private static readonly int CountId = Shader.PropertyToID("_RecallLensCount");

            private readonly Material material;
            private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            internal readonly Vector4[] Areas = new Vector4[MaxLenses], Motions = new Vector4[MaxLenses];
            internal int Count;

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
                internal readonly Vector4[] Areas = new Vector4[MaxLenses], Motions = new Vector4[MaxLenses];
                internal int Count;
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
                    System.Array.Copy(Areas, data.Areas, Count);
                    System.Array.Copy(Motions, data.Motions, Count);
                    data.Count = Count;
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
                Vector4[] areas = data.Areas;
                if (origin == TextureUVOrigin.TopLeft)
                    for (int index = 0; index < data.Count; index++) areas[index].y = 1 - areas[index].y;

                MaterialPropertyBlock block = data.Properties;
                block.SetTexture(SourceId, (Texture)data.Source);
                block.SetVector(ScaleBiasId, flip ? new Vector4(scale.x, -scale.y, 0, scale.y) : new Vector4(scale.x, scale.y, 0, 0));
                block.SetVector(SourceScaleId, scale);
                block.SetVectorArray(LensesId, areas);
                block.SetVectorArray(MotionsId, data.Motions);
                block.SetFloat(CountId, data.Count);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 0, MeshTopology.Triangles, 3, 1, block);
            }
        }
    }
}
