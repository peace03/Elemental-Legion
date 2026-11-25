using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ElementalLegion.Client.Legion
{
    /// <summary>MapTest 카메라의 구형 성운을 적분하고, 월드 오브젝트가 그려지기 전에 우주 배경을 합성한다.</summary>
    public sealed class MapTestSpaceRendererFeature : ScriptableRendererFeature
    {
        private SpacePass pass;

        public override void Create() => pass = new SpacePass();

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref CameraData cameraData = ref renderingData.cameraData;
            var camera = cameraData.camera;
            if (cameraData.renderType != CameraRenderType.Base || cameraData.cameraType != CameraType.Game
                || !cameraData.isDefaultViewport || camera == null || camera.stereoEnabled
                || !camera.TryGetComponent(out MapTestSpacePreview preview) || !preview.isActiveAndEnabled
                || preview.SpaceMaterial == null || !preview.SpaceMaterial.shader.isSupported)
                return;

            pass.Preview = preview;
            renderer.EnqueuePass(pass);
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
                AddPass(graph, FogSampler, preview.SpaceMaterial, frame, time, fog, TextureHandle.nullHandle, 0);
                AddPass(graph, CompositeSampler, preview.SpaceMaterial, frame, time, target, fog, 1);
            }

            private void AddPass(RenderGraph graph, ProfilingSampler sampler, Material material,
                MapTestSpacePreview.Frame frame, float time, TextureHandle output, TextureHandle fog, int shaderPass)
            {
                using var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out PassData data, sampler);
                data.Material = material;
                data.Properties = properties;
                data.Frame = frame;
                data.Time = time;
                data.Fog = fog;
                data.ShaderPass = shaderPass;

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
                    if (draw.Fog.IsValid()) block.SetTexture(FogId, (Texture)draw.Fog);
                    context.cmd.DrawProcedural(Matrix4x4.identity, draw.Material,
                        draw.ShaderPass, MeshTopology.Triangles, 3, 1, block);
                });
            }
        }
    }
}
