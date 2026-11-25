using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.UI
{
    public sealed class TacticalHudBackdropRendererFeature : ScriptableRendererFeature
    {
        private static readonly int BackdropId = Shader.PropertyToID("_MapTestHudBackdrop");
        private static WorldCamera boundCamera;
        private CapturePass pass;

        internal static Material Bind(WorldCamera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game)
                return null;

            Material material = Resources.Load<Material>("MapTestHud/TacticalHudBackdrop");
            if (material == null || !material.shader.isSupported) return null;
            boundCamera = camera;
            Shader.SetGlobalTexture(BackdropId, Texture2D.blackTexture);
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBinding() => boundCamera = null;

        public override void Create() => pass = new CapturePass();

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref CameraData cameraData = ref renderingData.cameraData;
            WorldCamera camera = cameraData.camera;
            if (!Application.isPlaying || camera == null || camera != boundCamera
                || cameraData.renderType != CameraRenderType.Base || !cameraData.resolveFinalTarget
                || !cameraData.isDefaultViewport || !cameraData.rendersOverlayUI || cameraData.isHDROutputActive
                || camera.stereoEnabled || camera.targetDisplay != 0) return;

            renderer.EnqueuePass(pass);
        }

        private sealed class CapturePass : ScriptableRenderPass
        {
            private const string PassName = "Tactical HUD Backdrop";
            private static readonly ProfilingSampler Sampler = new ProfilingSampler(PassName);

            private sealed class PassData
            {
                public TextureHandle Source, DisplayTarget;
            }

            internal CapturePass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                TextureHandle source = resources.activeColorTexture;
                RenderTargetInfo sourceInfo = graph.GetRenderTargetInfo(source);
                if (sourceInfo.bindMS || sourceInfo.width < 16 || sourceInfo.height < 16) return;

                var descriptor = new TextureDesc(sourceInfo.width / 2, sourceInfo.height / 2)
                {
                    name = PassName,
                    colorFormat = sourceInfo.format,
                    filterMode = FilterMode.Bilinear
                };
                TextureHandle backdrop = graph.CreateTexture(descriptor);
                using IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass<PassData>(PassName, out PassData data, Sampler);
                data.Source = source;
                data.DisplayTarget = resources.backBufferColor;
                builder.UseTexture(source, AccessFlags.Read);
                builder.SetRenderAttachment(backdrop, 0, AccessFlags.WriteAll);
                // 화면 오버레이의 uGUI 셰이더가 이 텍스처를 읽는다. Render Graph가 카메라 렌더링이 끝날 때 바인딩을 해제한다.
                builder.SetGlobalTextureAfterPass(backdrop, BackdropId);
                builder.SetRenderFunc(static (PassData payload, RasterGraphContext context) =>
                {
                    RTHandle sourceHandle = payload.Source;
                    Vector4 scale = sourceHandle.rtHandleProperties.rtHandleScale;
                    float x = sourceHandle.useScaling ? scale.x : 1f;
                    float y = sourceHandle.useScaling ? scale.y : 1f;
                    // URP의 최종 블릿과 같은 방향으로 복사해 화면 픽셀과 캡처 픽셀을 맞춘다.
                    bool flip = context.GetTextureUVOrigin(payload.Source) != context.GetTextureUVOrigin(payload.DisplayTarget);
                    Vector4 scaleBias = flip ? new Vector4(x, -y, 0, y) : new Vector4(x, y, 0, 0);
                    Blitter.BlitTexture(context.cmd, sourceHandle, scaleBias, 0, true);
                });
            }
        }
    }
}
