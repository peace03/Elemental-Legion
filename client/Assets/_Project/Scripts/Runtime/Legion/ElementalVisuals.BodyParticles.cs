using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private const int MinimumLiveBodyParticles = 8;
        private const int MaximumBodyParticles = 24;
        private const float GoldenAngle = 2.399963f;
        private const float SmokeWispAspect = .64f;
        private static readonly float SmokeWispHalfWidth = Mathf.Sqrt(1 + SmokeWispAspect * SmokeWispAspect) * .5f;
        // Phase 3 불: 비대칭으로 갈라진 혀 3갈래의 방위(rad)·바깥 기울기·높이 배율. 연소 밀도를 높이고 끝이 갈라져 읽힌다.
        private static readonly float[] FlameTongueAzimuth = { 0f, 2.25f, 4.1f };
        private static readonly float[] FlameTongueLean = { .085f, .065f, .05f };
        private static readonly float[] FlameTongueHeight = { 1f, .82f, .66f };
        // Phase 3 연기: 시차 층(정점색 R로 셰이더가 플립북을 고른다). 뒤 Cloud02 뭉게 / 가운데 WispySmoke03 / 앞 WispySmoke03b 가닥.
        // 시선 방향 깊이(m): 뒤 층은 멀리, 앞 가닥은 가까이 두어 카메라가 움직이면 층이 서로 다르게 밀린다.
        internal const float SmokeBackLayer = .5f, SmokeMidLayer = 1f, SmokeFrontLayer = 0f;
        private const float SmokeBackDepth = .16f, SmokeFrontDepth = -.12f;
        private static readonly int BodySheet = Shader.PropertyToID("_BodySheet");
        private static readonly List<ParticleSystemVertexStream> bodyFlipbookStreams = new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Tangent,
            ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2,
            ParticleSystemVertexStream.AnimBlend
        };
        private bool particleBodiesEnabled;
        // 바람 회오리 메시의 최저·최고 높이(WindBattle/Detail.fbx, uv2.x의 h와 같은 기준).
        private const float WindBottom = -.46f, WindTop = .48f;
        private Vector3 currentTrailLag;

        private void InitializeBodyParticleLayers()
        {
            bodyLayers = new ParticleSystem[profiles.Length];
            bodyRenderers = new ParticleSystemRenderer[profiles.Length];
            facilityBodyLayers = new ParticleSystem[profiles.Length];
            facilityBodyRenderers = new ParticleSystemRenderer[profiles.Length];
            for (int index = 0; index < profiles.Length; index++)
            {
                ElementArtProfile profile = profiles[index];
                bodyLayers[index] = CreateBodyParticleLayer(profile, profile.UnitParticles,
                    " Body Particles", out bodyRenderers[index],
                    // 3D 본체를 쓰는 원소의 전용 보조 입자는 플립북이 아닌 광점이다.
                    profile.ParticleBody || !profile.HasBodyParticleOverride);
                if (profile.HasBodyParticleOverride)
                    facilityBodyLayers[index] = CreateBodyParticleLayer(profile, profile.Particles,
                        " Facility Body Particles", out facilityBodyRenderers[index]);
            }
        }

        private ParticleSystem CreateBodyParticleLayer(ElementArtProfile profile, Material material, string suffix,
            out ParticleSystemRenderer renderer, bool flipbook = true)
        {
            var root = new GameObject(profile.ElementId + suffix);
            root.transform.SetParent(poolRoot.transform, false);
            var layer = root.AddComponent<ParticleSystem>();
            layer.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = layer.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = bodyParticles.Length;
            main.startSpeed = 0;
            main.startSize3D = profile.ParticleBody || Mathf.Abs(profile.ParticleAspect - 1) > .001f;
            var emission = layer.emission;
            emission.enabled = false;
            renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ConfigureParticleSheet(layer, profile, flipbook && profile.ParticleColumns > 1 && profile.ParticleRows > 1);
            ConfigureBodyParticleRenderer(renderer, profile);
            return layer;
        }

        private static void ConfigureBodyParticleRenderer(ParticleSystemRenderer renderer, ElementArtProfile profile)
        {
            if (!profile.ParticleBody) return;
            bool flipbook = profile.ParticleColumns > 1 && profile.ParticleRows > 1;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.SetActiveVertexStreams(bodyFlipbookStreams);
            var properties = new MaterialPropertyBlock();
            properties.SetVector(BodySheet, new Vector4(flipbook ? profile.ParticleColumns : 1,
                flipbook ? profile.ParticleRows : 1, 1, flipbook ? 1 : 0));
            renderer.SetPropertyBlock(properties);
        }

        private void DrawBodyParticles(float seconds)
        {
            int budget = Mathf.Clamp(maxParticles - auxiliaryParticles - collectorParticleCount, 0, bodyParticles.Length);
            Span<int> perUnit = stackalloc int[profiles.Length];
            AllocateBodyParticles(budget, perUnit);
            Vector3 viewRight = targetCamera.transform.right;
            Vector3 viewUp = targetCamera.transform.up;
            bodyParticleCount = 0;
            for (int element = 0; element < profiles.Length; element++)
            {
                int amount = perUnit[element];
                var facility = facilityBodyLayers[element];
                int split = facility == null ? counts[element] : liveBodyCounts[element];
                bodyParticleCount += DrawBodyParticleLayer(element, bodyLayers[element], amount, 0, split,
                    seconds, viewRight, viewUp, profiles[element].HasBodyParticleOverride);
                if (facility != null)
                    bodyParticleCount += DrawBodyParticleLayer(element, facility, amount, split, counts[element],
                        seconds, viewRight, viewUp, false);
            }
            Debug.Assert(bodyParticleCount <= budget);
        }

        private int DrawBodyParticleLayer(int element, ParticleSystem layer, int amount, int first, int end,
            float seconds, Vector3 viewRight, Vector3 viewUp, bool react)
        {
            if (amount == 0 || first >= end)
            {
                if (layer.particleCount != 0) layer.Clear(false);
                return 0;
            }
            var profile = profiles[element];
            int written = 0;
            for (int unit = first; unit < end; unit++)
            {
                int start = written;
                currentTrailLag = bodyTrailLags[element][unit];
                WriteBodyParticles(profile, matrices[element][unit], bodyUnitIds[element][unit], amount,
                    seconds, bodyFootprints[element][unit], viewRight, viewUp, ref written,
                    react ? bodyActionStates[element][unit] : Vector4.zero);
                byte squad = bodySquadIds[element][unit];
                if (squad < 1 || squad > 4) continue;
                for (int index = start; index < written; index++)
                {
                    ref ParticleSystem.Particle particle = ref bodyParticles[index];
                    float radians = particle.rotation * Mathf.Deg2Rad;
                    Vector3 size = particle.startSize3D;
                    float sine = Mathf.Abs(Mathf.Sin(radians)), cosine = Mathf.Abs(Mathf.Cos(radians));
                    Vector3 extent = viewRight * ((cosine * size.x + sine * size.y) * .5f) +
                        viewUp * ((sine * size.x + cosine * size.y) * .5f);
                    var bounds = new Bounds(targetCamera.WorldToScreenPoint(particle.position - extent), Vector3.zero);
                    bounds.Encapsulate(targetCamera.WorldToScreenPoint(particle.position + extent));
                    IncludeSquadBounds(squad, bounds);
                }
            }
            Debug.Assert(written == amount * (end - first));
            if (!layer.isPlaying) layer.Play(false);
            layer.SetParticles(bodyParticles, written);
            return written;
        }

        private void AllocateBodyParticles(int budget, Span<int> perUnit)
        {
            Span<int> requested = stackalloc int[profiles.Length];
            int liveMinimum = 0;
            int fullCost = 0;
            for (int element = 0; element < profiles.Length; element++)
            {
                var profile = profiles[element];
                requested[element] = Mathf.Clamp(profile.BodyParticleCount,
                    profile.ParticleBody ? MinimumLiveBodyParticles : 2, MaximumBodyParticles);
                if (profile.ParticleBody) liveMinimum += counts[element] * MinimumLiveBodyParticles;
                fullCost += counts[element] * requested[element];
            }

            particleBodiesEnabled = liveMinimum <= budget;
            if (fullCost <= budget)
            {
                requested.CopyTo(perUnit);
                return;
            }

            // 각 원소의 순서에 관계없이 주 몸체를 먼저 확보하고, 남은 예산은 한 겹씩 나눈다.
            for (int element = 0; element < profiles.Length; element++)
                perUnit[element] = particleBodiesEnabled && profiles[element].ParticleBody ? MinimumLiveBodyParticles : 0;
            int remaining = particleBodiesEnabled ? budget - liveMinimum : budget;
            for (int tier = 1; tier <= MaximumBodyParticles; tier++)
            {
                int cost = 0;
                for (int element = 0; element < profiles.Length; element++)
                    if (perUnit[element] < tier && tier <= requested[element]) cost += counts[element];
                if (cost > remaining) break;
                for (int element = 0; element < profiles.Length; element++)
                    if (perUnit[element] < tier && tier <= requested[element]) perUnit[element] = tier;
                remaining -= cost;
            }
        }

        private void WriteBodyParticles(ElementArtProfile profile, Matrix4x4 pose, int identity, int amount,
            float seconds, float footprint, Vector3 viewRight, Vector3 viewUp, ref int written, Vector4 action)
        {
            Vector3 center = pose.GetColumn(3);
            Vector3 forward = pose.GetColumn(2);
            float sideScale = ((Vector3)pose.GetColumn(0)).magnitude;
            float forwardScale = forward.magnitude;
            float movement = Mathf.Clamp01((forwardScale / Mathf.Max(.001f, sideScale) - 1) / Mathf.Max(.01f, profile.MovementStretch));
            Vector3 direction = forward.normalized;
            Vector3 trailing = direction * (-movement * profile.ParticleTrailLength);
            int tailCount = Mathf.Max(1, amount / 3);
            int tailStart = amount - tailCount;
            bool hasTrail = movement > .01f && profile.ParticleTrailLength > .001f;
            bool live = profile.ParticleBody;
            int style = profile.Style;
            float baseAspect = Mathf.Clamp(profile.ParticleAspect, .1f, 4);
            float baseHalfWidth = Mathf.Sqrt(1 + baseAspect * baseAspect) * .5f;
            float particleScale = Mathf.Min(1.6f, Mathf.Sqrt(sideScale * forwardScale)) * profile.Size * profile.BodyParticleSize;
            float clock = seconds * profile.MotionFrequency * .35f;
            float tilt = 24 * movement * Vector3.Dot(direction, viewRight);
            uint seed = unchecked((uint)identity * 2654435761u);
            float offsetPhase = (seed >> 16) / 65536f;
            for (int index = 0; index < amount; index++)
            {
                float phase = Mathf.Repeat(clock + index * .618034f + offsetPhase, 1);
                // 불의 혀는 천천히만 돌아야 갈래가 유지된다(혀 방위는 LiveBodyParticle이 더한다).
                float angle = live && style == 1 ? offsetPhase * 6.283185f + seconds * .4f
                    : index * GoldenAngle + offsetPhase * 6.283185f + seconds * 1.6f;
                bool smokeWisp = live && style == 3 && index % 7 == 6;
                float aspect = smokeWisp ? SmokeWispAspect : baseAspect;
                float halfBillboard = smokeWisp ? SmokeWispHalfWidth : baseHalfWidth;
                float size;
                Vector3 local;
                float rotation;
                Color tint = profile.Tint;
                float opacity = live
                    ? Mathf.SmoothStep(0, 1, phase / .12f) * (1 - Mathf.SmoothStep(0, 1, (phase - .72f) / .28f))
                    : Mathf.Sin(phase * Mathf.PI);
                if (live)
                {
                    LiveBodyParticle(style, index, phase, angle, smokeWisp, out local, out size, out rotation, out tint);
                    if (action.x > 0 || action.y > 0)
                        ReactLiveParticle(style, phase, action, ref local, ref size, ref opacity, ref tint);
                    if (style == 1) rotation += tilt;
                    opacity *= tint.a;
                }
                else if (style == 2)
                {
                    WindDustParticle(index, phase, angle, seconds, out local, out size, out tint);
                    // rev4: 둥근 광점(방울처럼 읽힘) 대신 흐름 방향으로 늘린 가는 먼지 줄기다. 조금 뒤 위치와의 차이로 화면 속 진행 방향을 잡는다.
                    WindDustParticle(index, phase + .02f, angle, seconds, out Vector3 ahead, out _, out _);
                    Vector3 flow = pose.MultiplyVector(ahead - local);
                    rotation = -Mathf.Atan2(Vector3.Dot(flow, viewUp), Vector3.Dot(flow, viewRight)) * Mathf.Rad2Deg;
                    aspect = WindStreakAspect;
                    halfBillboard = Mathf.Sqrt(1 + aspect * aspect) * .5f;
                    opacity *= tint.a;
                }
                else
                {
                    BodyParticle(style, index, seconds, phase, angle, out local, out size);
                    rotation = style == 1 ? Mathf.Sin(index * GoldenAngle) * 5 : angle * Mathf.Rad2Deg;
                    if (style == 12 && index % 2 == 0) tint = new Color(.85f, .58f, .22f);
                    else if (style != 1 && style != 3 && index % 3 == 0) tint = Color.Lerp(tint, Color.white, .35f);
                }

                Vector3 offset = pose.MultiplyVector(local);
                if (live && style == 3)
                {
                    // 연기 시차 층: 뒤 뭉게는 시선 반대쪽, 앞 가닥은 카메라 쪽으로 민다.
                    // 반경 맞춤(fit) 전에 더해 시차 이동도 할당 반경 안에 남는다.
                    float depth = tint.r > .75f ? 0 : tint.r > .25f ? SmokeBackDepth : SmokeFrontDepth;
                    offset += Vector3.Cross(viewRight, viewUp) * depth;
                }
                size *= particleScale;
                if (hasTrail && index >= tailStart)
                {
                    float trailPhase = (index - tailStart + phase) / tailCount;
                    offset += trailing * trailPhase;
                    opacity *= 1 - trailPhase;
                    size *= 1 - .45f * trailPhase;
                }
                float travel = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
                float fit;
                if (live && (style == 1 || style == 3))
                {
                    // 반경 안에서 중심 이동부터 줄여 불·연기의 겹치는 물질층을 유지한다.
                    size = Mathf.Min(size, footprint * .88f / halfBillboard);
                    fit = Mathf.Min(1, (footprint - size * halfBillboard) / Mathf.Max(.001f, travel));
                }
                else
                {
                    fit = Mathf.Min(1, footprint / Mathf.Max(.001f, travel + size * halfBillboard));
                    size *= fit;
                }
                offset.x *= fit;
                offset.z *= fit;
                tint.a = profile.BodyParticleOpacity * opacity;
                ref ParticleSystem.Particle particle = ref bodyParticles[written++];
                if (style == 2)
                {
                    // 하단은 유닛을 바로 따르고 위로 갈수록(h²) 늦게 따라온다. 표시 반경 밖으로 나가는 순수 표현이다.
                    float h = Mathf.Clamp01((local.y - WindBottom) / (WindTop - WindBottom));
                    offset += currentTrailLag * (h * h);
                }
                particle.position = center + offset;
                particle.startColor = tint;
                particle.startSize3D = new Vector3(size * aspect, size, size);
                particle.startLifetime = 2;
                particle.remainingLifetime = Mathf.Max(.01f, 2 * (1 - phase));
                particle.randomSeed = unchecked(seed + (uint)index + 1);
                particle.rotation = rotation;
            }
        }

        // Phase 3 rev3 바람 레이어 3(다층 먼지): 기존 바람 입자 풀(새 오브젝트·드로우콜 없음, bodyParticleCount 안)을
        // 높이·반경 3층으로 나눠 코어 깔때기와 바깥 나선 띠를 입체로 감싼다. 정점색은 입자 셰이더의 광점 색에 곱해진다.
        //  0 하단 흡입 먼지 고리: 깔때기 꼭지 둘레(y ≈ -.40)에서 안쪽으로 빨려 들며 빠르게 돈다.
        //  1 중단 나선 수증기·먼지: 코어 바깥(반경 = 높이에 따라 .24 → .54)을 반시계로 감아 오른다.
        //  2 상단 미세 파편: 깔때기 입구 높이(y ≈ .30~.50)에서 바깥으로 흩날린다(저채도 민트).
        //  3·4 rev6 바깥 감김 수증기: 베일 띠 바깥(반경 .40 → .56)을 띠와 같은 반시계로 감아 오르는 넓은 줄기. 오너 피드백
        //      "바깥이 빈약하다"에 따라 입자 수를 12 → 20으로 늘리고 늘어난 8개를 모두 여기에 쓴다(0~2층은 4개씩 그대로).
        // rev4 바람 먼지 줄기의 길이/폭 비. 크기(폭)는 rev3 광점의 약 절반이고 길이는 약 1.6배다.
        private const float WindStreakAspect = 3.4f;
        // rev7 바깥 입자 가속(rad/s): 0·1·3·4층에 더해 띠·베일과 함께 빨라진다(순 회전 3층·4층 4.17 → 4.77rad/s).
        // 2층(상단 유출 파편)은 실제 태풍 윗면처럼 느리게 바깥으로 흩어지도록 그대로 둔다.
        private const float WindDustExtraSpin = .6f;
        // rev7 하단 흡입 고리의 각운동량 보존(ω ∝ 1/r²): 반경 .36 → .20으로 빨려 들수록 빨라진다.
        // 수명 동안 감는 총각 3rad(rev6 2.4rad)를 맞추는 계수 = 3 / ((1/.20 - 1/.36) / .16).
        private const float WindInflowSwirl = .216f;

        private static void WindDustParticle(int index, float age, float angle, float seconds, out Vector3 offset,
            out float size, out Color tint)
        {
            float variance = Mathf.Sin(index * GoldenAngle);
            float radius, height;
            switch (index % 5)
            {
                case 0:
                    radius = .36f - .16f * age;
                    angle += seconds * (1.1f + WindDustExtraSpin) + WindInflowSwirl * (1 / radius - 1 / .36f) / .16f;
                    height = -.40f + .10f * age + .03f * variance;
                    size = .042f + .014f * Mathf.Sin(age * Mathf.PI);
                    tint = new Color(.80f, .84f, .82f, .85f);
                    break;
                case 1:
                    angle += age * Mathf.PI * 2.2f + seconds * WindDustExtraSpin;
                    height = -.18f + .55f * age;
                    radius = .24f + .30f * Mathf.Clamp01((height - WindBottom) / (WindTop - WindBottom)) + .03f * variance;
                    size = .040f + .016f * Mathf.Sin(age * Mathf.PI);
                    tint = new Color(.90f, .95f, .97f, 1f);
                    break;
                case 3:
                case 4:
                    angle += age * Mathf.PI * 1.6f + (index % 5 - 3) * Mathf.PI + seconds * WindDustExtraSpin;
                    height = -.24f + .70f * age + .03f * variance;
                    radius = .40f + .16f * Mathf.Clamp01((height - WindBottom) / (WindTop - WindBottom)) + .02f * variance;
                    size = .055f + .02f * Mathf.Sin(age * Mathf.PI);
                    tint = new Color(.86f, .95f, .95f, .8f);
                    break;
                default:
                    angle += age * 1.2f - seconds * .4f;
                    height = .30f + .16f * age + .04f * variance;
                    radius = .40f + .24f * age;
                    size = .026f + .010f * (1 - age);
                    tint = new Color(.66f, .90f, .82f, .9f * (1 - .4f * age));
                    break;
            }
            offset = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }

        private static void ReactLiveParticle(int style, float age, Vector4 action, ref Vector3 local,
            ref float size, ref float opacity, ref Color tint)
        {
            float attack = action.x;
            float hit = action.y;
            // 본체 층의 압축과 흩어짐이 발원·충돌 효과로 이어지도록 색과 위치를 같은 위상으로 바꾼다.
            if (style == 1)
            {
                local.y += attack * (.15f + age * .26f);
                local.z += attack * .15f;
                local.x *= 1 + hit * .8f;
                tint.g = Mathf.Clamp01(tint.g + attack * .3f);
            }
            else
            {
                float radialDistance = local.x * local.x + local.z * local.z;
                opacity *= 1 - hit * .64f * (1 - Mathf.SmoothStep(0, 1, radialDistance / .12f));
                local.x *= 1 + hit * .64f - attack * .18f;
                local.z = local.z * (1 + hit * .49f) + attack * .18f;
            }
        }

        private static void LiveBodyParticle(int style, int index, float age, float angle, bool smokeWisp, out Vector3 offset,
            out float size, out float rotation, out Color tint)
        {
            float radius;
            float height;
            float variance = Mathf.Sin(index * GoldenAngle);
            rotation = 0;
            // 주 몸체 셰이더는 정점 색으로 잔불 여부, 열과 입자별 밝기를 받는다.
            if (style == 1)
            {
                // 정점색 R: 0 불꽃 판 / .5 심지 아래 연료 그을음(#2A0E05) / 1 위로 흩어지는 불씨.
                bool soot = index % 8 == 0;
                bool ember = !soot && index % 4 == 2;
                if (soot)
                {
                    // 심지 아래에 낮게 깔린 어두운 연료 그을음. 천천히 피어올라 불꽃 밑동을 가린다.
                    angle += index * GoldenAngle;
                    radius = .05f + .06f * age;
                    height = -.38f + age * .22f;
                    size = (.62f + age * .30f) * (1 + .12f * variance);
                    rotation = variance * 30 + angle * 12;
                    tint = new Color(.5f, 1 - age * .5f, .7f, .9f);
                }
                else if (ember)
                {
                    // 불씨: 바깥으로 흩어지며 날아오른다(Phase 3: 6개로 늘리고 반경 .38 → .47로 더 넓게 흩는다).
                    angle += index * GoldenAngle;
                    radius = .15f + .32f * age;
                    height = .04f + age * 1.1f;
                    size = .075f + variance * .025f;
                    rotation = variance * 26 + Mathf.Sin(angle * 1.2f) * 9;
                    tint = new Color(1, 1 - age * .58f, .69f + variance * .27f, .88f * (1 - .5f * age));
                }
                else
                {
                    // 비대칭 혀 3갈래: 같은 뿌리에서 올라가며 각자 방위로 벌어지고 높이가 다르다.
                    int tongue = index % 3;
                    angle += FlameTongueAzimuth[tongue] + .25f * variance;
                    radius = .04f + FlameTongueLean[tongue] * (.4f + 1.6f * age);
                    height = (-.28f + age * .87f) * FlameTongueHeight[tongue];
                    size = (1.08f - age * .64f) * (1 + .18f * variance) * (1 - .1f * tongue);
                    rotation = variance * 10 + Mathf.Sin(angle * 1.2f) * 9;
                    tint = new Color(0, 1 - age * .58f, .69f + variance * .27f, 1);
                }
            }
            else
            {
                bool billow = !smokeWisp && index % 3 == 0;
                // 겹마다 반대로 돌고 숨 쉬듯 부풀어 뭉게뭉게 피어오른다. 시차 층마다 속도가 다르다(Phase 3):
                // 뒤 Cloud02 뭉게는 크고 느리게, 가운데 층은 기존 속도, 앞 가닥은 빠르게 오른다.
                angle += age * (2.9f + variance * 1.6f) * (billow ? -.5f : smokeWisp ? 1.3f : 1);
                // 뒤 뭉게는 둘레(.26~.46m)에서 혹처럼 부풀어 둥근 원판이 아닌 울퉁불퉁한 덩어리 윤곽을 만들고, 그늘져 어둡다.
                radius = smokeWisp ? .12f + age * .31f : billow ? .26f + age * .20f : .10f + age * .26f;
                radius *= 1 + .12f * Mathf.Sin(angle * 2 + index);
                height = (smokeWisp ? .12f + age * .70f : billow ? -.22f + age * .40f : -.27f + age * .57f) + variance * .10f;
                size = (smokeWisp ? .25f + age * .35f : billow ? .50f + age * .48f : .36f + age * .42f) * (1 + variance * .17f);
                rotation = angle * Mathf.Rad2Deg * (billow ? .5f : 1) + variance * 21;
                float layer = billow ? SmokeBackLayer : smokeWisp ? SmokeFrontLayer : SmokeMidLayer;
                float shade = smokeWisp ? .95f : billow ? .40f + variance * .15f : .60f + variance * .33f;
                tint = new Color(layer, 1, shade, smokeWisp ? .70f : 1 - age * .16f);
            }
            offset = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }
    }
}
