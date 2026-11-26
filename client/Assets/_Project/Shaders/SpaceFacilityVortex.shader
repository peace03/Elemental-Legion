Shader "ElementalLegion/SpaceFacilityVortex"
{
    Properties
    {
        [HideInInspector] _FacilityRotation("시설의 월드 회전", Vector) = (0,0,0,1)
        [HideInInspector] _FacilityCenterRadius("시설 중심과 반경", Vector) = (0,0,0,1)
        [HideInInspector] _FacilitySettings("시간·부유폭·주기·불투명도", Vector) = (0,0.2,7,1)
        [HideInInspector] _FacilityActivity("시설 가동 상태", Vector) = (1,0,0,0)
        [HideInInspector] _FacilityShapePreview("시설 단색 검토", Float) = 0
        [HDR] _VortexColor("응집로 소용돌이의 색", Color) = (0.16,0.83,1,1)
        _VortexIntensity("응집로 소용돌이 밝기", Range(0,3)) = 1.35
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-5" }

        Pass
        {
            Name "SpaceFacilityVortex"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FacilityVert
            #pragma fragment VortexFrag
            #include "SpaceFacilityCommon.hlsl"
            #include "MapTestTravelDust.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            static const float3 VortexCenter = float3(0.0, 0.085, 0.0);
            static const float3 VortexExtents = float3(0.64, 0.25, 0.64);
            static const float2 VortexTilt = float2(0.86, 0.510294);

            float2 VortexInterval(float3 localOrigin, float3 localDirection)
            {
                float3 p = localOrigin / VortexExtents;
                float3 d = localDirection / VortexExtents;
                float a = dot(d, d);
                float b = dot(p, d);
                float disc = b * b - a * (dot(p, p) - 1.0);
                clip(disc);
                float chord = sqrt(max(0.0, disc));
                return float2(max(0.0, (-b - chord) / a), (-b + chord) / a);
            }

            float VortexOcclusion(float2 uv, float3 origin, float3 direction, float farDistance)
            {
                float sceneDepth = SampleSceneDepth(uv);
                // 카메라 깊이 복사가 없는 렌더러에서는 클리어 값을 통과시킨다.
                if (sceneDepth <= 0.000001 || sceneDepth >= 0.999999) return farDistance;
                #if !UNITY_REVERSED_Z
                sceneDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, sceneDepth);
                #endif
                float3 opaquePosition = ComputeWorldSpacePosition(uv, sceneDepth, UNITY_MATRIX_I_VP);
                float3 localPoint = FacilityWorldToLocal(opaquePosition);
                float obstruction = dot(localPoint - origin, direction);
                return obstruction > 0.0 ? min(farDistance, obstruction) : farDistance;
            }

            float2 SpiralPhase(float3 p, float radius, float seconds)
            {
                float azimuth = atan2(p.z, p.x + 0.000001);
                float fold = sin(azimuth * 4.0 - radius * 25.0 + p.y * 9.0);
                float wake = 2.0 * azimuth + 6.60 * log(max(0.012, radius) + 0.075) + 4.5 * p.y - seconds * 2.3;
                wake += 0.22 * fold + 0.14 * sin(azimuth * 7.0 + radius * 48.0 - seconds * 1.8);
                return float2(wake, fold);
            }

            float2 VortexDensity(float3 p, float seconds)
            {
                float radius = length(p.xz);
                float2 spiral = SpiralPhase(p, radius, seconds);
                float wake = spiral.x;
                float fold = spiral.y;
                float ridge = sin(wake * 0.5);
                float thread = exp2(-ridge * ridge * (40.0 + 28.0 * radius));
                float secondary = sin(wake * 0.5 + 0.19 + fold * 0.11);
                float outerThread = sin(wake * .5 - .42 + fold * .23 + p.y * 3.4);
                float filaments = thread + 0.34 * exp2(-secondary * secondary * 69.0)
                    + .18 * exp2(-outerThread * outerThread * 92.0);
                float envelope = 1.0 - smoothstep(0.29, 0.54, radius);
                float spiralHeight = p.y - 0.16 * (radius - 0.25) - 0.032 * fold;
                float vertical = exp2(-spiralHeight * spiralHeight * (380.0 + 98.0 * radius));
                float breakup = 0.28 + 0.72 * saturate(0.60 + 0.36 * fold
                    + 0.30 * sin(dot(p, float3(52.0, 27.0, -31.0)) + seconds * 0.94));
                float seed = exp2(-dot(p * float3(1.0, 1.7, 1.0), p * float3(1.0, 1.7, 1.0)) * 120.0);
                float mist = exp2(-ridge * ridge * 5.1) * 0.095 * vertical * envelope;
                return float2(0.52 * envelope * vertical * filaments * breakup + mist + seed * 0.17,
                    saturate(0.31 * thread + 0.36 * seed + 0.27 * (1.0 - radius * 1.6)));
            }

            float2 SpiralFilament(float3 origin, float3 direction, float2 interval, float seconds)
            {
                if (abs(direction.y) < 0.025) return 0.0;
                float t = -origin.y / direction.y;
                if (t < interval.x || t > interval.y) return 0.0;
                float3 p = origin + direction * t;
                float radius = length(p.xz);
                float2 phase = SpiralPhase(p, radius, seconds);
                float strand = sin(phase.x * 0.5);
                float trail = saturate(0.58 + 0.42 * phase.y);
                float strandFalloff = 1.0 - smoothstep(0.26, 0.54, radius);
                float inner = smoothstep(0.034, 0.09, radius);
                float sheath = sin(phase.x * 0.5 + 0.16 + 0.045 * phase.y);
                float filament = exp2(-strand * strand * (81.0 + radius * 48.0))
                    + 0.21 * exp2(-sheath * sheath * (103.0 + radius * 32.0));
                float spark = exp2(-radius * radius * 875.0) * 1.95 + exp2(-radius * radius * 188.0) * 0.23;
                return float2(filament * inner * strandFalloff * trail, spark);
            }

            FacilityOutput VortexFrag(FacilityVaryings input)
            {
                clip(0.5 - _FacilityShapePreview);
                float3 origin, direction;
                FacilityRay(input.proxy, origin, direction);
                float3 localOrigin = origin - VortexCenter;
                localOrigin.yz = RotateFacility(localOrigin.yz, VortexTilt);
                float3 localDirection = direction;
                localDirection.yz = RotateFacility(localDirection.yz, VortexTilt);
                float2 interval = VortexInterval(localOrigin, localDirection);
                interval.y = VortexOcclusion(GetNormalizedScreenSpaceUV(input.positionCS), origin, direction, interval.y);
                clip(interval.y - interval.x - 0.0001);

                // 투명한 공간에 가는 빛줄기와 옅은 기체가 같은 방향으로 회전한다.
                const int sampleCount = 16;
                float stepSize = (interval.y - interval.x) / sampleCount;
                float jitter = frac(dot(floor(input.positionCS.xy), float2(0.75487767, 0.56984030)));
                float first = interval.x + stepSize * (0.25 + 0.5 * jitter);
                float active = saturate(_FacilityActivity.x);
                float seconds = _FacilitySettings.x * active;
                float opacity = saturate(_FacilitySettings.w);
                float remaining = 1.0;
                float3 emission = 0.0;
                float cycle = .5 + .5 * sin(seconds * .91 + _FacilityCenterRadius.z * .025);
                float3 wakeColor = lerp(_VortexColor.rgb * float3(.76, .81, 1.22),
                    _VortexColor.rgb * float3(.72, 1.25, .86), cycle);

                [loop] for (int index = 0; index < sampleCount; index++)
                {
                    float distance = first + stepSize * index;
                    float3 samplePosition = localOrigin + localDirection * distance;
                    float2 density = VortexDensity(samplePosition, seconds);
                    float contribution = 1.0 - exp2(-density.x * stepSize * lerp(2.3, 12.0, active));
                    float3 color = lerp(wakeColor * 0.32, float3(0.54, 0.98, 1.0), density.y * density.y);
                    float brightness = lerp(0.45, 3.1, density.y * density.y) * lerp(0.33, 1.0, active);
                    emission += color * (remaining * contribution * brightness);
                    remaining *= 1.0 - contribution;
                    if (remaining < 0.026) break;
                }

                float2 filament = SpiralFilament(localOrigin, localDirection, interval, seconds) * lerp(0.10, 1.0, active);
                emission += lerp(wakeColor, float3(0.55, 0.97, 1.0), 0.46) * (filament.x * 1.93 + filament.y);
                float coverage = 1.0 - remaining;
                clip((coverage + max(emission.r, max(emission.g, emission.b))) * opacity - 0.004);
                FacilityOutput output;
                output.depth = FacilityDepth(origin + direction * interval.x);
                float alpha = coverage * opacity * 0.58;
                float3 center = origin + direction * ((interval.x + interval.y) * 0.5);
                float2 travelDust = MapTestDustAtSurface(FacilityLocalToWorld(center));
                float3 radiance = emission * (_VortexIntensity * opacity);
                output.color = float4(MapTestDustPremultiplied(radiance, alpha, travelDust), alpha);
                return output;
            }
            ENDHLSL
        }
    }
}
