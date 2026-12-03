using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ElementalLegion.Client.Legion
{
    /// <summary>우주 배경을 합성하고, 활성화한 카메라의 월드 오브젝트에 전장 먼지를 적용한다.</summary>
    public sealed class MapTestSpaceRendererFeature : ScriptableRendererFeature
    {
        [SerializeField, Tooltip("재질에서 켠 카메라에 깊이 기반 빅뱅 산란 패스를 사용합니다.")]
        private bool enableVolumetricLighting;

        private static readonly int SphereId = Shader.PropertyToID("_MapSphere");
        private static readonly int WorldSizeId = Shader.PropertyToID("_MapTestSpaceWorldSize");
        private static readonly int LayoutSizeId = Shader.PropertyToID("_LegionLayoutWorldSize");
        private static readonly int BurstId = Shader.PropertyToID("_BurstLayer");
        private static readonly int BurstImageOffsetId = Shader.PropertyToID("_BurstImageOffset");
        private static readonly int TimeId = Shader.PropertyToID("_SpaceTime");
        private static readonly int BacklightSourceId = Shader.PropertyToID("_LegionBacklightSource");
        private static readonly int BacklightWaveId = Shader.PropertyToID("_LegionBacklightWave");
        private static readonly int BacklightGainId = Shader.PropertyToID("_BurstBacklightGain");
        private static readonly int CrossLightId = Shader.PropertyToID("_BurstCrossLight");
        private static readonly int ParticleSettingsId = Shader.PropertyToID("_BurstParticleSettings");
        private static readonly int AmbientRimId = Shader.PropertyToID("_BurstAmbientRim");
        private static readonly int OpeningId = Shader.PropertyToID("_SpaceOpening");
        private static readonly int DepthId = Shader.PropertyToID("_MapTestDustDepth");
        private static readonly int DustFlowId = Shader.PropertyToID("_MapTestDustFlow");
        private static readonly int DustDensityId = Shader.PropertyToID("_MapTestDustDensity");
        private static readonly int DustColorId = Shader.PropertyToID("_MapTestDustColor");
        private static readonly int DustLightId = Shader.PropertyToID("_MapTestDustLight");
        private static readonly int DustLightColorId = Shader.PropertyToID("_MapTestDustLightColor");
        private static readonly int BurstPropagationId = Shader.PropertyToID("_MapTestBurstPropagation");

        private SpacePass pass;
        private DustGeometryPass dustGeometry;
        private VolumetricLightingPass volumetricLighting;
        private BurstParticlePass burstParticles;
        private ClearDustPass clearDust;

        public override void Create()
        {
            pass = new SpacePass();
            dustGeometry = new DustGeometryPass();
            burstParticles = new BurstParticlePass();
            volumetricLighting = enableVolumetricLighting && SystemInfo.IsFormatSupported(
                VolumetricLightingPass.BufferFormat, GraphicsFormatUsage.Render | GraphicsFormatUsage.Sample)
                ? new VolumetricLightingPass() : null;
            clearDust = new ClearDustPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref CameraData cameraData = ref renderingData.cameraData;
            var camera = cameraData.camera;
            if (cameraData.renderType != CameraRenderType.Base || cameraData.cameraType != CameraType.Game
                || !cameraData.isDefaultViewport || camera == null || camera.stereoEnabled
                || !camera.TryGetComponent(out MapTestSpacePreview preview) || !preview.isActiveAndEnabled
                || preview.SpaceMaterial == null || !preview.SpaceMaterial.shader.isSupported)
            {
                // 우주 배경이 없는 카메라에서는 이전 전장의 역광이 남지 않게 끈다.
                if (cameraData.renderType == CameraRenderType.Base) Shader.SetGlobalVector(BacklightSourceId, Vector4.zero);
                return;
            }

            Material material = preview.SpaceMaterial;
            var frame = preview.CaptureFrame(camera);
            float time = preview.AnimationSeconds;
            SetBacklight(material, frame, time, preview.UsesWorldBurst);
            var dust = new DustFrame(material, time, frame.Burst, frame.Opening);
            bool crossParticles = preview.UsesWorldBurst;
            bool useVolumetric = !crossParticles && volumetricLighting != null
                && volumetricLighting.TrySetup(material, frame, time, dust);
            pass.Preview = preview;
            pass.Frame = frame;
            pass.Time = time;
            pass.Dust = dust;
            pass.UseVolumetricLighting = useVolumetric;
            renderer.EnqueuePass(pass);
            if (crossParticles && burstParticles.TrySetup(material, frame, time))
                renderer.EnqueuePass(burstParticles);

            if (dust.Enabled)
            {
                dustGeometry.Material = material;
                dustGeometry.Dust = dust;
                renderer.EnqueuePass(dustGeometry);
                renderer.EnqueuePass(clearDust);
            }

            if (useVolumetric)
                renderer.EnqueuePass(volumetricLighting);
        }

        private readonly struct DustFrame
        {
            internal readonly int GeometryPass;
            internal readonly Vector4 Flow, Density, Color, Light, LightColor, BurstPropagation;
            internal bool Enabled => Density.w > 0;

            internal DustFrame(Material material, float time, Vector4 burst, Vector4 opening)
            {
                GeometryPass = material.FindPass("TravelDustGeometry");
                Flow = Density = Color = LightColor = Vector4.zero;
                float reach = Mathf.Max(1, material.GetFloat("_TravelDustBurstReach"));
                Light = new Vector4(burst.x, burst.z, burst.y, 1 / (reach * reach));
                float pulseOffset = material.GetFloat("_BurstPulseOffset") * (2 * Mathf.PI);
                float pulsePhase = Mathf.Repeat(time * material.GetFloat("_BurstPulseSpeed") * 1.75f + pulseOffset,
                    2 * Mathf.PI);
                // 원점의 순간 섬광보다 성운 전체에 퍼지는 빛을 낮춰 먼지 가닥 사이의 어둠을 남긴다.
                float scatterGain = Mathf.Min(1f, opening.y) + .16f * Mathf.Max(0f, opening.y - 1f);
                float pulseStrength = Mathf.Lerp(.2f, 1f, MapTestSpacePreview.SettledLightBlend(opening.x));
                BurstPropagation = new Vector4(material.GetFloat("_BurstPropagationStrength"), pulsePhase,
                    material.GetFloat("_BurstPulseStrength") * pulseStrength, scatterGain);
                if (GeometryPass < 0) return;

                float baseDensity = Mathf.Max(0, material.GetFloat("_TravelDustBase"));
                float patches = Mathf.Max(0, material.GetFloat("_TravelDustPatches"));
                if (baseDensity + patches <= 0) return;

                float angle = material.GetFloat("_TravelDustAngle") * Mathf.Deg2Rad;
                float distance = Mathf.Max(0, material.GetFloat("_TravelDustSpeed")) * time;
                float width = Mathf.Max(1, material.GetFloat("_TravelDustWidth"));
                Flow = new Vector4(Mathf.Cos(angle), Mathf.Sin(angle), distance, 1 / width);
                Density = new Vector4(baseDensity, patches, Mathf.Max(1, material.GetFloat("_TravelDustHalfHeight")),
                    Mathf.Clamp01(material.GetFloat("_TravelDustMaxOpacity")));
                Color color = material.GetColor("_TravelDustColor");
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Color = linear ? color.linear : color;
                if (opening.x >= 0)
                    Color *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.7f, 2.5f, opening.x));

                float lightStrength = material.GetFloat("_TravelDustBurstStrength") * material.GetFloat("_BurstIntensity") * scatterGain;
                if (lightStrength <= 0) return;

                Color lightColor = material.GetColor("_BurstFogColor");
                Color scaledLight = (linear ? lightColor.linear : lightColor) * lightStrength;
                LightColor = new Vector4(scaledLight.r, scaledLight.g, scaledLight.b, lightStrength);
            }
        }

        // 원소·시설 셰이더가 화면의 빅뱅과 같은 위치·광파로 외곽 역광을 계산하게 한다.
        private static void SetBacklight(Material sky, MapTestSpacePreview.Frame frame, float time, bool usesWorldBurst)
        {
            Vector4 burst = frame.Burst;
            float gain = usesWorldBurst && sky.HasProperty(BacklightGainId) ? sky.GetFloat(BacklightGainId) : 0f;
            Shader.SetGlobalVector(BacklightSourceId, new Vector4(burst.x, burst.z, burst.y, gain));
            if (gain <= 0f) return;
            Shader.SetGlobalVector(BacklightWaveId, new Vector4(sky.GetVector(CrossLightId).w,
                sky.GetVector(ParticleSettingsId).w, sky.GetFloat(AmbientRimId), time));
        }

        private sealed class SpacePass : ScriptableRenderPass
        {
            private static readonly int StarsId = Shader.PropertyToID("_StarLayer");
            private static readonly int OpeningNucleusId = Shader.PropertyToID("_OpeningNucleus");
            private static readonly int OpeningNucleusVortexId = Shader.PropertyToID("_OpeningNucleusVortex");
            private static readonly int StepsId = Shader.PropertyToID("_FogSteps");
            private static readonly int FogId = Shader.PropertyToID("_MapTestFog");
            private static readonly int VolumetricActiveId = Shader.PropertyToID("_MapTestVolumetricActive");

            private static readonly ProfilingSampler FogSampler = new("MapTest Nebula Volume");
            private static readonly ProfilingSampler CompositeSampler = new("MapTest Space Background");
            private readonly MaterialPropertyBlock properties = new();
            internal MapTestSpacePreview Preview;
            internal MapTestSpacePreview.Frame Frame;
            internal float Time;
            internal DustFrame Dust;
            internal bool UseVolumetricLighting;

            internal SpacePass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
                requiresIntermediateTexture = true;
            }

            private sealed class PassData
            {
                internal Material Material;
                internal MaterialPropertyBlock Properties;
                internal MapTestSpacePreview.Frame Frame;
                internal TextureHandle Fog;
                internal float Time;
                internal int ShaderPass;
                internal DustFrame Dust;
                internal bool UseVolumetricLighting;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var preview = Preview;
                Preview = null;
                if (preview == null) return;
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                TextureHandle target = resources.activeColorTexture;
                if (!target.IsValid()) return;
                bool useVolumetricLighting = UseVolumetricLighting && VolumetricLightingPass.HasRequiredTextures(resources);
                RenderTargetInfo size = graph.GetRenderTargetInfo(target);
                // 광학 깊이는 카메라 색상과 별도로 저장하고, 배경보다 낮은 해상도에서 계산한다.
                var descriptor = new TextureDesc(Mathf.Max(1, size.width / 2), Mathf.Max(1, size.height / 2))
                {
                    name = "MapTest Nebula Optical Depth",
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear
                };

                TextureHandle fog = graph.CreateTexture(descriptor);
                AddPass(graph, FogSampler, preview.SpaceMaterial, fog, TextureHandle.nullHandle, 0, useVolumetricLighting);
                AddPass(graph, CompositeSampler, preview.SpaceMaterial, target, fog, 1, useVolumetricLighting);
                if (preview.TryGetComponent(out LegionRockField rocks) && rocks.isActiveAndEnabled)
                    rocks.Record(graph, target, resources.activeDepthTexture, frameData.Get<UniversalCameraData>().camera,
                        Frame, Time, Dust.Flow, preview.SpaceMaterial, preview.UsesWorldBurst);
            }

            private void AddPass(RenderGraph graph, ProfilingSampler sampler, Material material,
                TextureHandle output, TextureHandle fog, int shaderPass, bool useVolumetricLighting)
            {
                using var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out PassData data, sampler);
                data.Material = material;
                data.Properties = properties;
                data.Frame = Frame;
                data.Time = Time;
                data.Fog = fog;
                data.ShaderPass = shaderPass;
                data.Dust = Dust;
                data.UseVolumetricLighting = useVolumetricLighting;

                if (fog.IsValid()) builder.UseTexture(fog, AccessFlags.Read);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData draw, RasterGraphContext context) =>
                {
                    MaterialPropertyBlock block = draw.Properties;
                    block.Clear();
                    block.SetVector(SphereId, draw.Frame.Sphere);
                    block.SetFloat(WorldSizeId, draw.Frame.WorldSize);
                    block.SetFloat(LayoutSizeId, draw.Frame.LayoutWorldSize);
                    block.SetVector(StarsId, draw.Frame.Stars);
                    block.SetVector(BurstId, draw.Frame.Burst);
                    block.SetVector(BurstImageOffsetId, draw.Frame.BurstImageOffset);
                    block.SetVector(OpeningId, draw.Frame.Opening);
                    block.SetFloat(StepsId, draw.Frame.FogSteps);
                    block.SetFloat(TimeId, draw.Time);
                    block.SetVector(DustFlowId, draw.Dust.Flow);
                    block.SetVector(DustDensityId, draw.Dust.Density);
                    block.SetVector(DustColorId, draw.Dust.Color);
                    block.SetVector(DustLightId, draw.Dust.Light);
                    block.SetVector(DustLightColorId, draw.Dust.LightColor);
                    block.SetVector(BurstPropagationId, draw.Dust.BurstPropagation);
                    block.SetFloat(VolumetricActiveId, draw.UseVolumetricLighting ? 1f : 0f);
                    if (draw.Fog.IsValid())
                    {
                        block.SetTexture(FogId, (Texture)draw.Fog);
                        block.SetVector(OpeningNucleusId, draw.Frame.OpeningNucleus);
                        block.SetVector(OpeningNucleusVortexId, draw.Frame.OpeningNucleusVortex);
                    }
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material,
                        draw.ShaderPass, MeshTopology.Triangles, 3, 1, block);
                });
            }
        }

        private sealed class BurstParticlePass : ScriptableRenderPass
        {
            // 셰이더의 LEGION_BURST_RADIAL_PARTICLES와 같아야 합니다. 그 뒤 번호는 카메라 옆을 스치는 입자입니다.
            private const int RadialParticleCount = 1152, CameraStreamCount = 288;
            private const int ParticleCount = RadialParticleCount + CameraStreamCount;
            private static readonly int SettingsId = Shader.PropertyToID("_BurstParticleSettings");
            private static readonly ProfilingSampler Sampler = new("Legion Big Bang Particles");
            private readonly MaterialPropertyBlock properties = new();
            private Material material;
            private int shaderPass;
            private MapTestSpacePreview.Frame frame;
            private float time;

            internal BurstParticlePass() => renderPassEvent = RenderPassEvent.AfterRenderingSkybox;

            internal bool TrySetup(Material space, MapTestSpacePreview.Frame spaceFrame, float animationTime)
            {
                Vector4 settings = space.GetVector(SettingsId);
                if (settings.x <= 0f || settings.y <= 0f) return false;
                shaderPass = space.FindPass("LegionBurstParticles");
                if (shaderPass < 0) return false;
                material = space;
                frame = spaceFrame;
                time = animationTime;
                return true;
            }

            private sealed class PassData
            {
                internal Material Material;
                internal int ShaderPass;
                internal MapTestSpacePreview.Frame Frame;
                internal float Time;
                internal MaterialPropertyBlock Properties;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid() || !resources.activeDepthTexture.IsValid()) return;
                using var builder = graph.AddRasterRenderPass<PassData>(Sampler.name, out var data, Sampler);
                data.Material = material;
                data.ShaderPass = shaderPass;
                data.Frame = frame;
                data.Time = time;
                data.Properties = properties;
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (PassData draw, RasterGraphContext context) =>
                {
                    var block = draw.Properties;
                    block.Clear();
                    block.SetVector(BurstId, draw.Frame.Burst);
                    block.SetVector(BurstImageOffsetId, draw.Frame.BurstImageOffset);
                    block.SetVector(OpeningId, draw.Frame.Opening);
                    block.SetFloat(WorldSizeId, draw.Frame.WorldSize);
                    block.SetFloat(LayoutSizeId, draw.Frame.LayoutWorldSize);
                    block.SetFloat(TimeId, draw.Time);
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material, draw.ShaderPass,
                        MeshTopology.Triangles, 6, ParticleCount, block);
                });
            }
        }

        private sealed class DustGeometryPass : ScriptableRenderPass
        {
            private static readonly ProfilingSampler Sampler = new("MapTest Dust Geometry");
            private readonly MaterialPropertyBlock properties = new();
            internal Material Material;
            internal DustFrame Dust;

            internal DustGeometryPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            private sealed class PassData
            {
                internal Material Material;
                internal MaterialPropertyBlock Properties;
                internal TextureHandle Depth;
                internal DustFrame Dust;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid()) return;

                using var builder = graph.AddRasterRenderPass<PassData>(Sampler.name, out var data, Sampler);
                data.Material = Material;
                data.Properties = properties;
                data.Depth = resources.cameraDepthTexture;
                data.Dust = Dust;
                if (data.Depth.IsValid()) builder.UseTexture(data.Depth, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (PassData draw, RasterGraphContext context) =>
                {
                    // 불투명 물체를 그린 뒤에만 공개해서 깊이 패스와 재질에서 먼지를 중복 적용하지 않습니다.
                    context.cmd.SetGlobalVector(DustFlowId, draw.Dust.Flow);
                    context.cmd.SetGlobalVector(DustDensityId, draw.Dust.Density);
                    context.cmd.SetGlobalVector(DustColorId, draw.Dust.Color);
                    context.cmd.SetGlobalVector(DustLightId, draw.Dust.Light);
                    context.cmd.SetGlobalVector(DustLightColorId, draw.Dust.LightColor);
                    context.cmd.SetGlobalVector(BurstPropagationId, draw.Dust.BurstPropagation);
                    if (!draw.Depth.IsValid()) return;

                    draw.Properties.SetTexture(DepthId, (Texture)draw.Depth);
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material, draw.Dust.GeometryPass,
                        MeshTopology.Triangles, 3, 1, draw.Properties);
                    draw.Properties.Clear();
                });
            }
        }

        private sealed class VolumetricLightingPass : ScriptableRenderPass
        {
            internal const GraphicsFormat BufferFormat = GraphicsFormat.R16G16B16A16_SFloat;
            private static readonly int EnabledId = Shader.PropertyToID("_VolumetricLighting");
            private static readonly int StrengthId = Shader.PropertyToID("_VolumetricLightStrength");
            private static readonly int DownsampleId = Shader.PropertyToID("_VolumetricLightDownsample");
            private static readonly int DepthScaleId = Shader.PropertyToID("_MapTestVolumetricDepthScale");
            private static readonly int LightId = Shader.PropertyToID("_MapTestVolumetricLight");
            private static readonly int SizeId = Shader.PropertyToID("_MapTestVolumetricSize");
            private static readonly ProfilingSampler ScatterSampler = new("Legion Volumetric Lighting Scatter");
            private static readonly ProfilingSampler CompositeSampler = new("Legion Volumetric Lighting Composite");

            private readonly MaterialPropertyBlock properties = new();
            private Material material;
            private MapTestSpacePreview.Frame frame;
            private DustFrame dust;
            private float time;
            private int scatterPass, compositePass, downsample;

            internal VolumetricLightingPass()
            {
                // 깊이가 준비된 뒤에 합성하고, 투명 재질의 굴절에 쓰는 불투명 색 복사에도 반영합니다.
                renderPassEvent = RenderPassEvent.AfterRenderingSkybox;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            internal bool TrySetup(Material space, MapTestSpacePreview.Frame spaceFrame, float animationTime, DustFrame dustFrame)
            {
                if (!space.HasProperty(EnabledId) || !(space.GetFloat(EnabledId) > 0.5f)
                    || !space.HasProperty(StrengthId) || !(space.GetFloat(StrengthId) > 0f))
                    return false;

                scatterPass = space.FindPass("VolumetricLightingScatter");
                compositePass = space.FindPass("VolumetricLightingComposite");
                if (scatterPass < 0 || compositePass < 0) return false;

                float scale = space.HasProperty(DownsampleId) ? space.GetFloat(DownsampleId) : 3f;
                downsample = float.IsFinite(scale) ? Mathf.RoundToInt(Mathf.Clamp(scale, 2f, 4f)) : 3;
                material = space;
                frame = spaceFrame;
                dust = dustFrame;
                time = animationTime;
                return true;
            }

            internal static bool HasRequiredTextures(UniversalResourceData resources) =>
                !resources.isActiveTargetBackBuffer
                && resources.activeColorTexture.IsValid()
                && resources.cameraDepthTexture.IsValid();

            private sealed class ScatterData
            {
                internal Material Material;
                internal MaterialPropertyBlock Properties;
                internal MapTestSpacePreview.Frame Frame;
                internal DustFrame Dust;
                internal TextureHandle Depth, Target;
                internal float Time;
                internal int ShaderPass;
            }

            private sealed class CompositeData
            {
                internal Material Material;
                internal MaterialPropertyBlock Properties;
                internal TextureHandle Depth, Light, Target;
                internal Vector4 Size;
                internal float WorldSize;
                internal int ShaderPass;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                Material space = material;
                material = null;
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (space == null || !HasRequiredTextures(resources)) return;

                TextureHandle depth = resources.cameraDepthTexture;
                TextureHandle target = resources.activeColorTexture;
                RenderTargetInfo targetSize = graph.GetRenderTargetInfo(target);
                int width = Mathf.Max(1, (targetSize.width + downsample - 1) / downsample);
                int height = Mathf.Max(1, (targetSize.height + downsample - 1) / downsample);
                TextureHandle light = graph.CreateTexture(new TextureDesc(width, height)
                {
                    name = "Legion Volumetric Lighting Buffer",
                    colorFormat = BufferFormat,
                    filterMode = FilterMode.Point
                });

                using (var builder = graph.AddRasterRenderPass<ScatterData>(ScatterSampler.name, out var data, ScatterSampler))
                {
                    data.Material = space;
                    data.Properties = properties;
                    data.Frame = frame;
                    data.Dust = dust;
                    data.Depth = depth;
                    data.Target = light;
                    data.Time = time;
                    data.ShaderPass = scatterPass;
                    builder.UseTexture(depth, AccessFlags.Read);
                    builder.SetRenderAttachment(light, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (ScatterData draw, RasterGraphContext context) =>
                    {
                        MaterialPropertyBlock block = draw.Properties;
                        BindDepth(block, draw.Depth, draw.Target, context);
                        block.SetVector(SphereId, draw.Frame.Sphere);
                        block.SetVector(BurstId, draw.Frame.Burst);
                        block.SetVector(OpeningId, draw.Frame.Opening);
                        block.SetFloat(LayoutSizeId, draw.Frame.LayoutWorldSize);
                        block.SetFloat(TimeId, draw.Time);
                        block.SetVector(DustFlowId, draw.Dust.Flow);
                        block.SetVector(DustDensityId, draw.Dust.Density);
                        block.SetVector(DustLightId, draw.Dust.Light);
                        block.SetVector(DustLightColorId, Vector4.zero);
                        block.SetVector(BurstPropagationId, draw.Dust.BurstPropagation);
                        context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material, draw.ShaderPass, MeshTopology.Triangles, 3, 1, block);
                        block.Clear();
                    });
                }

                using (var builder = graph.AddRasterRenderPass<CompositeData>(CompositeSampler.name, out var data, CompositeSampler))
                {
                    data.Material = space;
                    data.Properties = properties;
                    data.Depth = depth;
                    data.Light = light;
                    data.Target = target;
                    data.Size = new Vector4(width, height, 1f / width, 1f / height);
                    data.WorldSize = frame.WorldSize;
                    data.ShaderPass = compositePass;
                    builder.UseTexture(depth, AccessFlags.Read);
                    builder.UseTexture(light, AccessFlags.Read);
                    // 가산 블렌딩이 카메라 색을 읽으므로 별도의 색 복사 없이 기존 픽셀을 보존합니다.
                    builder.SetRenderAttachment(target, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc(static (CompositeData draw, RasterGraphContext context) =>
                    {
                        MaterialPropertyBlock block = draw.Properties;
                        BindDepth(block, draw.Depth, draw.Target, context);
                        block.SetTexture(LightId, (Texture)draw.Light);
                        block.SetVector(SizeId, draw.Size);
                        block.SetFloat(WorldSizeId, draw.WorldSize);
                        context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material, draw.ShaderPass, MeshTopology.Triangles, 3, 1, block);
                        block.Clear();
                    });
                }
            }

            private static void BindDepth(MaterialPropertyBlock block, TextureHandle depth, TextureHandle target, RasterGraphContext context)
            {
                RTHandle handle = depth;
                Vector4 scale = handle.useScaling ? handle.rtHandleProperties.rtHandleScale : Vector4.one;
                bool flip = context.GetTextureUVOrigin(depth) != context.GetTextureUVOrigin(target);
                block.SetTexture(DepthId, (Texture)depth);
                block.SetVector(DepthScaleId, new Vector4(scale.x, flip ? -scale.y : scale.y, 0f, flip ? scale.y : 0f));
            }
        }

        private sealed class ClearDustPass : ScriptableRenderPass
        {
            internal ClearDustPass() => renderPassEvent = RenderPassEvent.AfterRenderingTransparents;

            private sealed class PassData { }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                using var builder = graph.AddRasterRenderPass<PassData>("Clear MapTest Dust", out _);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData _, RasterGraphContext context) =>
                    context.cmd.SetGlobalVector(DustDensityId, Vector4.zero));
            }
        }
    }
}
