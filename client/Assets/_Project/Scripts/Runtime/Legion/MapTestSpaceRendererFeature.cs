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
        private static readonly int DustFlowId = Shader.PropertyToID("_MapTestDustFlow");
        private static readonly int DustDensityId = Shader.PropertyToID("_MapTestDustDensity");
        private static readonly int DustColorId = Shader.PropertyToID("_MapTestDustColor");

        private SpacePass pass;
        private DustGeometryPass dustGeometry;
        private ClearDustPass clearDust;

        public override void Create()
        {
            pass = new SpacePass();
            dustGeometry = new DustGeometryPass();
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
                return;

            Material material = preview.SpaceMaterial;
            var dust = new DustFrame(material, preview.AnimationSeconds);
            pass.Preview = preview;
            pass.Dust = dust;
            renderer.EnqueuePass(pass);
            if (!dust.Enabled) return;

            dustGeometry.Material = material;
            dustGeometry.Dust = dust;
            renderer.EnqueuePass(dustGeometry);
            renderer.EnqueuePass(clearDust);
        }

        private readonly struct DustFrame
        {
            internal readonly int GeometryPass;
            internal readonly Vector4 Flow, Density, Color;
            internal bool Enabled => Density.w > 0;

            internal DustFrame(Material material, float time)
            {
                GeometryPass = material.FindPass("TravelDustGeometry");
                Flow = Density = Color = Vector4.zero;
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
                Color = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            }
        }

        private sealed class SpacePass : ScriptableRenderPass
        {
            private static readonly int SphereId = Shader.PropertyToID("_MapSphere");
            private static readonly int StarsId = Shader.PropertyToID("_StarLayer");
            private static readonly int BurstId = Shader.PropertyToID("_BurstLayer");
            private static readonly int StepsId = Shader.PropertyToID("_FogSteps");
            private static readonly int TimeId = Shader.PropertyToID("_SpaceTime");
            private static readonly int FogId = Shader.PropertyToID("_MapTestFog");

            private static readonly ProfilingSampler FogSampler = new("MapTest Nebula Volume");
            private static readonly ProfilingSampler CompositeSampler = new("MapTest Space Background");
            private readonly MaterialPropertyBlock properties = new();
            internal MapTestSpacePreview Preview;
            internal DustFrame Dust;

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
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var preview = Preview;
                Preview = null;
                if (preview == null) return;
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                var camera = frameData.Get<UniversalCameraData>().camera;
                TextureHandle target = resources.activeColorTexture;
                if (!target.IsValid()) return;
                RenderTargetInfo size = graph.GetRenderTargetInfo(target);
                // 광학 깊이는 카메라 색상과 별도로 저장하고, 배경보다 낮은 해상도에서 계산한다.
                var descriptor = new TextureDesc(Mathf.Max(1, size.width / 2), Mathf.Max(1, size.height / 2))
                {
                    name = "MapTest Nebula Optical Depth",
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear
                };

                TextureHandle fog = graph.CreateTexture(descriptor);
                var frame = preview.CaptureFrame(camera);
                float time = preview.AnimationSeconds;
                AddPass(graph, FogSampler, preview.SpaceMaterial, frame, time, fog, TextureHandle.nullHandle, 0, default);
                AddPass(graph, CompositeSampler, preview.SpaceMaterial, frame, time, target, fog, 1, Dust);
            }

            private void AddPass(RenderGraph graph, ProfilingSampler sampler, Material material,
                MapTestSpacePreview.Frame frame, float time, TextureHandle output, TextureHandle fog, int shaderPass,
                DustFrame dust)
            {
                using var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out PassData data, sampler);
                data.Material = material;
                data.Properties = properties;
                data.Frame = frame;
                data.Time = time;
                data.Fog = fog;
                data.ShaderPass = shaderPass;
                data.Dust = dust;

                if (fog.IsValid()) builder.UseTexture(fog, AccessFlags.Read);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData draw, RasterGraphContext context) =>
                {
                    MaterialPropertyBlock block = draw.Properties;
                    block.Clear();
                    block.SetVector(SphereId, draw.Frame.Sphere);
                    block.SetVector(StarsId, draw.Frame.Stars);
                    block.SetVector(BurstId, draw.Frame.Burst);
                    block.SetFloat(StepsId, draw.Frame.FogSteps);
                    block.SetFloat(TimeId, draw.Time);
                    block.SetVector(DustFlowId, draw.Dust.Flow);
                    block.SetVector(DustDensityId, draw.Dust.Density);
                    block.SetVector(DustColorId, draw.Dust.Color);
                    if (draw.Fog.IsValid()) block.SetTexture(FogId, (Texture)draw.Fog);
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material,
                        draw.ShaderPass, MeshTopology.Triangles, 3, 1, block);
                });
            }
        }

        private sealed class DustGeometryPass : ScriptableRenderPass
        {
            private static readonly int DepthId = Shader.PropertyToID("_MapTestDustDepth");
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
                    if (!draw.Depth.IsValid()) return;

                    draw.Properties.SetTexture(DepthId, (Texture)draw.Depth);
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material, draw.Dust.GeometryPass,
                        MeshTopology.Triangles, 3, 1, draw.Properties);
                    draw.Properties.Clear();
                });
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
