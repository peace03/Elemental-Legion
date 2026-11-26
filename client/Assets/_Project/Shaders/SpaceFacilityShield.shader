Shader "ElementalLegion/SpaceFacilityShield"
{
    Properties
    {
        [HideInInspector] _FacilityRotation("시설의 월드 회전", Vector) = (0,0,0,1)
        [HideInInspector] _FacilityCenterRadius("시설 중심과 반경", Vector) = (0,0,0,1)
        [HideInInspector] _FacilitySettings("시간·부유폭·주기·불투명도", Vector) = (0,0.2,7,1)
        [HideInInspector] _FacilityPreviewColor("배치 가능 여부 색", Color) = (0,0,0,0)
        [HideInInspector] _FacilityActivity("가동 상태와 포집 섬광", Vector) = (1,0,0,0)
        [HideInInspector] _FacilityShapePreview("자기권 단색 검토", Float) = 0
        _ShieldColor("자기권의 이온 색", Color) = (0.21,0.78,0.91,1)
        _ShieldStrength("자기권의 표시 밀도", Range(0,1)) = 0.66
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "SpaceFacilityShield"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FacilityVert
            #pragma fragment FacilityFrag
            #include "SpaceFacilityCommon.hlsl"
            #include "MapTestTravelDust.hlsl"

            float3 FluxArc(float3 p, float3 axis, float phase, float opening)
            {
                float3 side = normalize(cross(axis, float3(0.0, 0.0, 1.0)));
                float angle = atan2(dot(p, cross(axis, side)), dot(p, side));
                float bend = 0.0045 * sin(angle * 3.0 - phase * 0.21 + opening);
                float offset = dot(p, axis) + bend;
                float distance = abs(offset);
                float edge = clamp(fwidth(offset), 0.001, 0.012);
                float gap = smoothstep(-0.47, -0.26, cos(angle + opening));
                float ripple = lerp(0.22, 1.0, pow(0.5 + 0.5 * cos(angle * 3.0 - phase * 0.64), 1.6));
                float thread = 1.0 - smoothstep(0.0020, 0.0040 + edge, distance);
                float sheath = exp2(-distance * distance * 1700.0);
                float split = abs(offset - (0.010 + 0.006 * sin(angle * 10.0 + opening)));
                float secondary = (1.0 - smoothstep(0.001, 0.002 + edge, split))
                    * pow(0.5 + 0.5 * cos(angle * 5.0 + phase), 4.0);
                float pulseAngle = phase * .64 - opening;
                float moving = smoothstep(0.988, 0.9996, cos(angle - pulseAngle));
                float anchor = smoothstep(0.985, 0.999, cos(angle + opening + 0.91)) * 0.84;
                float travelingLight = max(moving, anchor);
                float bead = travelingLight * (1.0 - smoothstep(0.006, 0.015 + edge, distance));
                return gap * float3((thread + 0.26 * secondary) * ripple, sheath * ripple, bead);
            }

            FacilityOutput FacilityFrag(FacilityVaryings input)
            {
                float3 origin, direction;
                FacilityRay(input.proxy, origin, direction);
                float mid = -dot(origin, direction);
                float3 closest = origin + direction * mid;
                float discriminant = 1.0 - dot(closest, closest);
                clip(discriminant);
                float delta = sqrt(max(0.0, discriminant));
                float front = mid - delta;
                bool back = _FacilityActivity.w > 0.5;
                if (back) clip(front - 0.00001);
                float distance = !back && front > 0.0 ? front : mid + delta;
                clip(distance);
                float3 normal = normalize(origin + direction * distance);
                float grazing = 1.0 - saturate(abs(dot(normal, direction)));
                float rim = pow(grazing, 7.0);
                if (_FacilityShapePreview > 0.5)
                {
                    if (back) discard;
                    float alpha = (0.025 + 0.39 * rim) * saturate(_FacilitySettings.w);
                    float gray = lerp(0.64, 0.94, saturate(dot(normal, float3(-0.45, 0.72, -0.5283))));
                    FacilityOutput preview;
                    preview.color = float4(gray.xxx * alpha, alpha);
                    preview.depth = FacilityDepth(origin + direction * distance);
                    return preview;
                }
                float phase = _FacilitySettings.x * 0.66 * saturate(_FacilityActivity.x);
                float3 arcA = FluxArc(normal, normalize(float3(0.17, 0.978, -0.12)), phase, 0.4);
                float3 arcB = FluxArc(normal, normalize(float3(-0.65, 0.32, -0.69)), phase + 2.1, -1.3);
                float3 arcC = FluxArc(normal, normalize(float3(0.18, 0.12, -0.976)), phase + 4.3, 2.6);
                float3 arcs = max(arcA, max(arcB, arcC));
                float strength = saturate(_ShieldStrength) * saturate(_FacilitySettings.w);
                float wave = .5 + .5 * sin(phase * .76 + dot(normal, float3(1.8, -3.8, 2.4)));
                float3 tint = lerp(_ShieldColor.rgb * float3(.88, .91, 1.10),
                    _ShieldColor.rgb * float3(.69, 1.15, .96), wave);
                tint = lerp(tint, _FacilityPreviewColor.rgb, 0.11 * saturate(_FacilityPreviewColor.a));
                float3 surface = origin + direction * distance;
                float2 travelDust = MapTestDustAtSurface(FacilityLocalToWorld(surface));
                FacilityOutput output;
                if (back)
                {
                    clip(arcs.y - 0.001);
                    float rearAlpha = (0.23 * arcs.x + 0.07 * arcs.y + 0.14 * arcs.z) * strength;
                    float3 rearLight = tint * (rearAlpha * 1.25 + arcs.z * 0.43 * strength);
                    output.depth = FacilityDepth(surface);
                    output.color = float4(MapTestDustPremultiplied(rearLight, rearAlpha, travelDust), rearAlpha);
                    return output;
                }

                // 넓은 이온층과 얇은 자력선은 밀도와 밝기를 따로 쓴다.
                float bend = sin(dot(normal, float3(7.0, 13.0, -17.0)) - phase * 0.17);
                float drift = sin(dot(normal, float3(19.0, -12.0, 7.0)) + 2.8 * bend);
                float grain = sin(dot(normal, float3(49.0, 29.0, -36.0)) + 1.8 * drift - phase * 0.09);
                float clouds = smoothstep(0.18, 0.91, drift * 0.68 + grain * 0.32);
                float west = saturate(0.45 + dot(normal, float3(-0.59, 0.63, -0.24)));
                float fresnel = pow(grazing, 2.7);
                float veil = 0.002 + (0.018 + 0.14 * clouds * west) * fresnel;
                float alpha = (veil + rim * (0.05 + 0.16 * west) + 0.15 * arcs.x + 0.095 * arcs.y) * strength;
                float3 light = tint * (0.50 + 0.88 * rim + 0.65 * clouds * fresnel);
                float crossing = max(min(arcA.x, arcB.x), max(min(arcA.x, arcC.x), min(arcB.x, arcC.x)));
                float3 strandLight = tint * (arcs.x * 0.94 + 0.44 * arcs.y + fresnel * clouds * west * 0.25);
                float3 ionGlint = lerp(tint, float3(0.72, 0.94, 1.0), 0.78) * (4.35 * arcs.z + 1.10 * crossing);

                output.depth = FacilityDepth(surface);
                float3 radiance = light * alpha + (strandLight + ionGlint) * strength;
                output.color = float4(MapTestDustPremultiplied(radiance, alpha, travelDust), alpha);
                return output;
            }
            ENDHLSL
        }
    }
}
