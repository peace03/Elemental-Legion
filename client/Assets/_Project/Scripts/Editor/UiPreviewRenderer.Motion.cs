using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using LegionCameraFollow = ElementalLegion.Client.Camera.LegionCamera;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Editor
{
    public static partial class UiPreviewRenderer
    {
        [Serializable]
        private sealed class MotionProbeResult
        {
            public string device, api, scope, gpuScope;
            public int gpuSamples, frames, returnedPixelDifference;
            public float metersPerPixel;
            public double gpuMedianMs, gpuP95Ms, alignedMeanDifference, alignedP95Difference;
        }

        /// <summary>고정 관측의 카메라만 이동해 정렬 후 지면 차이와 실제 GPU 타임스탬프를 수집한다.</summary>
        public static IEnumerator CaptureVolcanicMotionProbe()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("이동 검증은 PlayMode에서 실행하세요.");
            UnityEngine.Camera camera = null;
            RenderTexture target = null;
            Action cleanup = null;
            CapturePage("Hud", 1920, 1080, 100, true,
                new VolcanicSample(true, true, worldOnly: true, plain: true),
                (view, texture, release) => { camera = view; target = texture; cleanup = release; });
            var frames = new List<double>();
            var gpu = new List<double>();
            var sampler = CustomSampler.Create("Volcanic motion camera", true);
            Recorder recorder = sampler.GetRecorder();
            bool originalGpu = UnityEditorInternal.ProfilerDriver.profileGPU;
            Texture2D pixels = null;
            try
            {
                foreach (GameObject root in camera.gameObject.scene.GetRootGameObjects())
                {
                    foreach (var follow in root.GetComponentsInChildren<LegionCameraFollow>()) follow.enabled = false;
                    foreach (var particles in root.GetComponentsInChildren<ParticleSystem>()) particles.Pause(false);
                }
                UnityEditorInternal.ProfilerDriver.profileGPU = true;
                recorder.enabled = true;
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath,
                    "../../.artifacts/volcanic-battlefield/walkable-flat/motion"));
                Directory.CreateDirectory(directory);
                Vector3 origin = camera.transform.position;
                float metersPerPixel = camera.orthographicSize * 2 * camera.aspect / target.width;
                pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                Color32[] baseline = null;
                int returnedDifference = 0;
                for (int frame = 0; frame < 150; frame++)
                {
                    if (frame > 60 && recorder.gpuSampleBlockCount > 0 && recorder.gpuElapsedNanoseconds > 0)
                        gpu.Add(recorder.gpuElapsedNanoseconds / (1000000.0 * recorder.gpuSampleBlockCount));
                    int index = frame - 60;
                    int offset = index >= 0 && index < 16 ? index : 0;
                    camera.transform.position = origin + Vector3.right * (offset * metersPerPixel);
                    sampler.Begin();
                    RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                    sampler.End();
                    var completion = AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1);
                    completion.WaitForCompletion();
                    if (completion.hasError) throw new InvalidOperationException("이동 검증의 GPU 렌더 완료를 확인하지 못했습니다.");
                    if (index >= 0 && index <= 16)
                    {
                        RenderTexture previous = RenderTexture.active;
                        try
                        {
                            RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                            pixels.Apply();
                        }
                        finally { RenderTexture.active = previous; }
                        Color32[] current = pixels.GetPixels32();
                        File.WriteAllBytes(Path.Combine(directory, $"motion-{index:D2}.png"), pixels.EncodeToPNG());
                        if (baseline == null) baseline = current;
                        else
                        {
                            double difference = AlignedGroundDifference(baseline, current, target.width, target.height, offset,
                                out int differing);
                            if (index == 16) returnedDifference = differing;
                            else frames.Add(difference);
                        }
                    }
                    yield return null;
                }
                gpu.Sort();
                frames.Sort();
                var result = new MotionProbeResult
                {
                    device = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(),
                    scope = "PlayMode, same fixed simulation observation, paused unit particles, maximum zoom-out, 15 one-pixel X translations and return. Ground ROI x=8..31%, y=60..82%. RGB difference 0..255.",
                    gpuScope = gpu.Count > 0 ? "CustomSampler GPU camera blocks after 60-frame warmup, synchronized one-pixel completion readback. Includes all camera rendering, not isolated ground or Player frame time." :
                        "GPU timestamps unavailable from this Editor/device. No GPU timing claim.",
                    gpuSamples = gpu.Count, frames = 17, metersPerPixel = metersPerPixel,
                    gpuMedianMs = gpu.Count > 0 ? gpu[gpu.Count / 2] : 0,
                    gpuP95Ms = gpu.Count > 0 ? gpu[Math.Min(gpu.Count - 1, (int)Math.Ceiling(gpu.Count * .95) - 1)] : 0,
                    alignedMeanDifference = frames.Count > 0 ? frames.Average() : 0,
                    alignedP95Difference = frames.Count > 0 ? frames[Math.Min(frames.Count - 1, (int)Math.Ceiling(frames.Count * .95) - 1)] : 0,
                    returnedPixelDifference = returnedDifference
                };
                File.WriteAllText(Path.Combine(directory, "motion-and-gpu.json"), JsonUtility.ToJson(result, true));
                Debug.Log("화산 지면 이동·GPU 검사 기록 · " + directory);
            }
            finally
            {
                recorder.enabled = false;
                UnityEditorInternal.ProfilerDriver.profileGPU = originalGpu;
                if (pixels != null) Object.DestroyImmediate(pixels);
                cleanup?.Invoke();
            }
        }

        private static double AlignedGroundDifference(Color32[] reference, Color32[] current, int width, int height,
            int offset, out int differing)
        {
            long total = 0;
            int count = 0;
            differing = 0;
            for (int y = (int)(height * .60f); y < height * .82f; y++)
            for (int x = (int)(width * .08f); x < width * .31f; x++)
            {
                Color32 a = reference[y * width + x + offset], b = current[y * width + x];
                int difference = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                total += difference;
                if (difference > 0) differing++;
                count++;
            }
            return count > 0 ? total / (3.0 * count) : 0;
        }
    }
}
