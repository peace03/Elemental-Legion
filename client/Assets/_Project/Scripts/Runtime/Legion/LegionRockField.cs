using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.Legion
{
    /// <summary>전투면 뒤의 암석을 그린다. 공개된 전장 크기와 고정 시드로만 무리를 배치한다.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MapTestSpacePreview))]
    public sealed class LegionRockField : MonoBehaviour
    {
        [SerializeField] private Mesh[] rocks;
        [SerializeField] private Material rockMaterial;
        [SerializeField, Min(24), Tooltip("암석을 배치하는 격자 칸의 가로·세로 길이(m)입니다.")]
        private float spacing = 65f;
        [SerializeField, Range(1, 2), Tooltip("암석이 있는 격자 칸마다 함께 배치할 무리 수입니다. 두 무리는 같은 수의 암석을 배치합니다.")]
        private int clustersPerCell = 1;
        [SerializeField, Min(8), Tooltip("전투면 아래로 잰 중경 암석의 평균 깊이(m)입니다.")]
        private float depth = 32f;
        [SerializeField, Range(0.25f, 2), Tooltip("기준 암석과 주변 파편의 크기를 함께 조절합니다.")]
        private float scale = 1f;
        [SerializeField] private int layoutSeed = 199283497;

        private static readonly int StateId = Shader.PropertyToID("_RockFrame");
        private static readonly int DustTintId = Shader.PropertyToID("_NearDustTint");
        private static readonly int DustStrengthId = Shader.PropertyToID("_NearDustStrength");
        private static readonly int DustSpacingId = Shader.PropertyToID("_NearDustSpacing");
        private static readonly int FlowId = Shader.PropertyToID("_RockDustFlow");
        private static readonly int BurstSourceId = Shader.PropertyToID("_RockBurstSource");
        private static readonly int BurstWaveId = Shader.PropertyToID("_RockBurstWave");
        private static readonly int RimGainId = Shader.PropertyToID("_BurstRockRimGain");
        private static readonly int CrossLightId = Shader.PropertyToID("_BurstCrossLight");
        private static readonly int ParticleSettingsId = Shader.PropertyToID("_BurstParticleSettings");
        private static readonly int AmbientRimId = Shader.PropertyToID("_BurstAmbientRim");
        private static readonly int DustGainId = Shader.PropertyToID("_BurstDustGain");
        private static readonly int OutsideId = Shader.PropertyToID("_RockOutside");
        private static readonly int ClipToWorldId = Shader.PropertyToID("_ClipSpaceToWorld");
        private static readonly int OutsideDimId = Shader.PropertyToID("_OutsideWorldDim");
        private static readonly int OutsideFadeId = Shader.PropertyToID("_OutsideWorldFade");
        // 맵 밖으로 비치는 암석을 위해 맵 바깥에 더 배치할 격자 칸 수입니다. 카메라가 맵 안쪽에서 멈추므로 몇 칸이면 충분합니다.
        private const int OutsideCells = 3;
        private ProfilingSampler sampler;
        private MaterialPropertyBlock properties;
        private readonly Batch[] batches = { new(), new(), new(), new() };
        private RectInt cachedCells;
        private float cachedWorldSize;

        private sealed class Batch
        {
            internal const int PageSize = 128;
            internal readonly List<Matrix4x4[]> Pages = new();
            internal int Count;

            internal void Add(Matrix4x4 transform)
            {
                int page = Count / PageSize;
                if (page == Pages.Count) Pages.Add(new Matrix4x4[PageSize]);
                Pages[page][Count++ % PageSize] = transform;
            }
        }

        private sealed class DrawData
        {
            internal LegionRockField Field;
            internal Vector4 State, Flow, Dust, BurstSource, BurstWave, Outside;
            internal float Spacing;
        }

        private void OnValidate() => cachedWorldSize = 0;

        internal void Record(RenderGraph graph, TextureHandle color, TextureHandle cameraDepth, WorldCamera camera,
            MapTestSpacePreview.Frame frame, float time, Vector4 flow, Material sky, bool usesWorldBurst)
        {
            float opening = frame.Opening.x;
            float worldSize = frame.WorldSize;
            float visibility = opening < 0 ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7.9f, 9.75f, opening));
            if (visibility <= 0 || worldSize <= 0 || !cameraDepth.IsValid() || rockMaterial == null
                || rocks == null || rocks.Length != batches.Length) return;

            RectInt cells = VisibleCells(camera, worldSize);
            if (cachedWorldSize != worldSize || cachedCells != cells)
            {
                foreach (Batch batch in batches) batch.Count = 0;
                for (int z = cells.yMin; z < cells.yMax; z++)
                    for (int x = cells.xMin; x < cells.xMax; x++)
                        PlaceCluster(x, z);
                cachedCells = cells;
                cachedWorldSize = worldSize;
            }

            // 씬 역직렬화 스레드에서 Unity 네이티브 객체를 생성하지 않습니다.
            properties ??= new MaterialPropertyBlock();
            sampler ??= new ProfilingSampler("Legion floating rocks");
            using var builder = graph.AddRasterRenderPass<DrawData>(sampler.name, out var data, sampler);
            data.Field = this;
            data.State = new Vector4(worldSize, visibility, time, opening);
            data.Flow = flow;
            // 화면의 섬광과 같은 빅뱅 월드 위치에서 바위 표면까지 빛이 이동한 시간만큼 늦게 외곽이 빛난다.
            var burst = frame.Burst;
            data.BurstSource = new Vector4(burst.x, burst.z, burst.y, usesWorldBurst ? sky.GetFloat(RimGainId) : 0f);
            data.BurstWave = usesWorldBurst
                ? new Vector4(sky.GetVector(CrossLightId).w, sky.GetVector(ParticleSettingsId).w, sky.GetFloat(AmbientRimId), sky.GetFloat(DustGainId))
                : Vector4.zero;
            Color tint = sky.GetColor(DustTintId);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
            data.Dust = new Vector4(tint.r, tint.g, tint.b, sky.GetFloat(DustStrengthId));
            data.Spacing = sky.GetFloat(DustSpacingId);
            data.Outside = sky.GetFloat(ClipToWorldId) > .5f
                ? new Vector4(sky.GetFloat(OutsideDimId), sky.GetFloat(OutsideFadeId), 0f, 0f)
                : new Vector4(1f, 1f, 0f, 0f);
            builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
            builder.SetRenderAttachmentDepth(cameraDepth, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (DrawData draw, RasterGraphContext context) => draw.Field.Draw(context.cmd, draw));
        }

        private RectInt VisibleCells(WorldCamera camera, float worldSize)
        {
            Vector2 min = new(float.MaxValue, float.MaxValue), max = new(float.MinValue, float.MinValue);
            for (int corner = 0; corner < 4; corner++)
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(corner & 1, corner >> 1, 0));
                if (ray.direction.y >= -.001f) continue;
                // 양 끝 깊이에서 계산해 넓은 화각과 비스듬한 카메라에서도 가장자리 파편이 튀지 않게 합니다.
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Vector3 hit = ray.GetPoint((-depth + edge * 12f - ray.origin.y) / ray.direction.y);
                    Vector2 point = new(hit.x, hit.z);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }
            int first = -1 - OutsideCells;
            int last = Mathf.CeilToInt(worldSize / spacing) + 1 + OutsideCells;
            int left = Mathf.Clamp(Mathf.FloorToInt(min.x / spacing) - 1, first, last);
            int bottom = Mathf.Clamp(Mathf.FloorToInt(min.y / spacing) - 1, first, last);
            int right = Mathf.Clamp(Mathf.FloorToInt(max.x / spacing) + 2, left, last);
            int top = Mathf.Clamp(Mathf.FloorToInt(max.y / spacing) + 2, bottom, last);
            return new RectInt(left, bottom, right - left, top - bottom);
        }

        private void PlaceCluster(int x, int z)
        {
            uint seed = unchecked((uint)((x * 73856093) ^ (z * 19349663) ^ layoutSeed));
            if (Next(ref seed) < .25f) return;
            float px = (x + .12f + .76f * Next(ref seed)) * spacing;
            float pz = (z + .12f + .76f * Next(ref seed)) * spacing;
            int pieces = PlaceRockGroup(px, pz, ref seed);
            if (clustersPerCell < 2) return;

            // 같은 칸의 반대편에 한 무리를 더 놓아 기존 암석의 위치와 크기를 보존한다.
            float secondaryX = px + (px < (x + .5f) * spacing ? .5f : -.5f) * spacing;
            float secondaryZ = pz + (pz < (z + .5f) * spacing ? .5f : -.5f) * spacing;
            uint secondarySeed = seed ^ 0x9E3779B9u;
            PlaceRockGroup(secondaryX, secondaryZ, ref secondarySeed, pieces);
        }

        private int PlaceRockGroup(float px, float pz, ref uint seed, int? matchingPieces = null)
        {
            var anchor = new Vector3(px, -depth + (Next(ref seed) - .5f) * 15f, pz);
            int parent = (int)(Next(ref seed) * 3f);
            float width = Mathf.Lerp(2.2f, 5.8f, Next(ref seed)) * scale;
            AddRock(parent, anchor, width, ref seed);

            float heading = Next(ref seed) * Mathf.PI * 2f;
            Vector3 axis = new(Mathf.Cos(heading), 0, Mathf.Sin(heading));
            Vector3 side = new(-axis.z, 0, axis.x);
            int pieces = matchingPieces ?? (2 + (int)(Next(ref seed) * 4f));
            for (int i = 0; i < pieces; i++)
            {
                float distance = (i + 1.1f + Next(ref seed)) * width * .69f;
                Vector3 chip = anchor + axis * distance + side * ((Next(ref seed) - .5f) * width * 1.85f);
                chip.y += (Next(ref seed) - .5f) * 4.2f;
                int shape = i == 0 ? (parent + 1) % 3 : 3;
                float chipWidth = width * Mathf.Lerp(.10f, i == 0 ? .54f : .34f, Next(ref seed));
                AddRock(shape, chip, chipWidth, ref seed);
            }
            return pieces;
        }

        private void AddRock(int shape, Vector3 position, float width, ref uint seed)
        {
            Quaternion rotation = Quaternion.Euler(Next(ref seed) * 95f, Next(ref seed) * 360f, Next(ref seed) * 120f);
            Mesh mesh = rocks[shape];
            if (mesh != null)
                batches[shape].Add(Matrix4x4.TRS(position, rotation, Vector3.one * (width / Mathf.Max(.01f, mesh.bounds.size.x))));
        }

        private static float Next(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 8) * (1f / 16777216f);
        }

        private void Draw(RasterCommandBuffer cmd, DrawData draw)
        {
            properties.SetVector(StateId, draw.State);
            properties.SetVector(FlowId, draw.Flow);
            properties.SetVector(BurstSourceId, draw.BurstSource);
            properties.SetVector(BurstWaveId, draw.BurstWave);
            properties.SetVector(DustTintId, draw.Dust);
            properties.SetFloat(DustSpacingId, draw.Spacing);
            properties.SetVector(OutsideId, draw.Outside);
            for (int shape = 0; shape < batches.Length; shape++)
            {
                Batch batch = batches[shape];
                for (int start = 0; start < batch.Count; start += Batch.PageSize)
                {
                    Matrix4x4[] page = batch.Pages[start / Batch.PageSize];
                    int count = Mathf.Min(Batch.PageSize, batch.Count - start);
                    if (SystemInfo.supportsInstancing)
                        cmd.DrawMeshInstanced(rocks[shape], 0, rockMaterial, 0, page, count, properties);
                    else
                        for (int i = 0; i < count; i++) cmd.DrawMesh(rocks[shape], page[i], rockMaterial, 0, 0, properties);
                }
            }
        }
    }
}
