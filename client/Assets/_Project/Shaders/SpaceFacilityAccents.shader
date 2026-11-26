Shader "ElementalLegion/SpaceFacilityAccents"
{
    Properties
    {
        [HideInInspector] _FacilityRotation("시설의 월드 회전", Vector) = (0,0,0,1)
        [HideInInspector] _FacilityCenterRadius("시설 중심과 반경", Vector) = (0,0,0,1)
        [HideInInspector] _FacilitySettings("시간·부유폭·주기·불투명도", Vector) = (0,0.2,7,1)
        [HideInInspector] _FacilityKind("시설 종류", Float) = 0
        [HideInInspector] _FacilityElement("배치 원소 색", Vector) = (0.35,0.15,1,1)
        [HideInInspector] _FacilityActivity("가동 상태와 포집 섬광", Vector) = (1,0,0,0)
        _AccentStrength("장식 효과 밝기", Range(0,2)) = 1
        _AccentSpeed("장식 효과 재생 배율", Range(0.25,2)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-3" }

        Pass
        {
            Name "SpaceFacilityAccents"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One One
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FacilityVert
            #pragma fragment AccentFrag
            #include "SpaceFacilityCommon.hlsl"
            #include "MapTestTravelDust.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float _AccentStrength;
            float _AccentSpeed;

            struct AccentRay
            {
                float3 origin;
                float3 direction;
                float opaqueDistance;
                float footprint;
            };

            struct AccentLight
            {
                float3 radiance;
                float distance;
            };

            float OpaqueDistance(float2 uv, float3 origin, float3 direction)
            {
                float rawDepth = SampleSceneDepth(uv);
                // 깊이 텍스처를 복사하지 않는 카메라에서도 최종 깊이 테스트는 유지한다.
                if (rawDepth <= 0.000001 || rawDepth >= 0.999999) return 1e10;
                #if !UNITY_REVERSED_Z
                rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif
                float3 opaquePosition = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float3 local = FacilityWorldToLocal(opaquePosition);
                float distance = dot(local - origin, direction);
                return distance > 0.0 ? distance : 1e10;
            }

            bool HitsEnvelope(AccentRay ray, float3 center, float radius)
            {
                float3 offset = center - ray.origin;
                float distance = max(0.0, dot(offset, ray.direction));
                float3 residual = offset - distance * ray.direction;
                return distance - radius < ray.opaqueDistance && dot(residual, residual) < radius * radius;
            }

            void AddGlow(inout AccentLight light, AccentRay ray, float3 position, float width, float halo,
                float3 tint, float intensity, float compensation)
            {
                float3 offset = position - ray.origin;
                float distance = dot(offset, ray.direction);
                if (distance <= 0.0 || distance >= ray.opaqueDistance) return;
                float3 residual = offset - distance * ray.direction;
                float distanceSquared = dot(residual, residual);
                if (distanceSquared > halo * halo * 2.6) return;
                float filteredWidth = max(width, ray.footprint);
                float kernel = exp2(-distanceSquared * 2.8 / (filteredWidth * filteredWidth));
                float softness = exp2(-distanceSquared * 4.3 / (halo * halo));
                float sampling = width / filteredWidth;
                float core = kernel * lerp(sampling, sampling * sampling, compensation);
                float3 contribution = (lerp(tint, 1.0, 0.51) * core + tint * (softness * .18)) * intensity;
                if (max(contribution.r, max(contribution.g, contribution.b)) < 0.002) return;
                light.radiance += contribution;
                light.distance = min(light.distance, distance);
            }

            void AddFilament(inout AccentLight light, AccentRay ray, float3 start, float3 end,
                float width, float halo, float3 tint, float intensity)
            {
                // 가장 가까운 선분의 위치를 사용해 겹치는 장갑보다 뒤에 있는 줄기를 가린다.
                float3 axis = end - start;
                float3 offset = ray.origin - start;
                float slope = dot(ray.direction, axis);
                float denominator = dot(axis, axis) - slope * slope;
                float closest = saturate((dot(offset, axis) - slope * dot(offset, ray.direction)) / max(denominator, 1e-6));
                AddGlow(light, ray, lerp(start, end, closest), width, halo, tint, intensity, 0.0);
            }

            float Hash01(float value)
            {
                return frac(sin(value * 12.9898) * 43758.5453);
            }

            void DrawCollector(inout AccentLight light, AccentRay ray, float seconds, float phase)
            {
                if (!HitsEnvelope(ray, float3(.37,.66,.03), .98)) return;
                float arrival = saturate(_FacilityActivity.y);
                const float3 amber = float3(1,.36,.055);
                const float3 pale = float3(1,.72,.28);
                AddGlow(light, ray, float3(0,.07,0), .079, .30, amber, .57 + arrival * 1.16, 1.0);

                [loop] for (int index = 0; index < 17; index++)
                {
                    float seed = Hash01(index + 3.7);
                    float flow = 1.0 - frac(seconds * (.36 + .21 * seed) + seed + phase + index * .058);
                    float scatter = Hash01(index + 41.3) - .5;
                    float curl = sin(flow * 5.2 + seed * 6.28 + seconds * .76);
                    float spread = .22 * flow + .04;
                    float3 position = float3(.82 * flow * flow + scatter * spread,
                        .19 + .99 * flow + .035 * curl,
                        .03 + .16 * flow + .60 * scatter * spread + curl * spread * .32);
                    float fade = smoothstep(.006,.10,flow) * (1.0 - smoothstep(.82,1.0,flow));
                    float glint = .69 + .31 * sin(seconds * 6.1 + seed * 17.5);
                    float size = .007 + .010 * seed * seed;
                    AddGlow(light, ray, position, size, size * 3.4, lerp(amber,pale,seed),
                        fade * glint * (1.4 + .75 * seed + .82 * arrival), 1.0);
                }
            }

            float3 RingPoint(float angle, float radius, float centerY, float tilt)
            {
                float2 planar = float2(cos(angle), sin(angle)) * radius;
                return float3(planar.x, centerY + planar.y * tilt, planar.y);
            }

            void DrawRingPulse(inout AccentLight light, AccentRay ray, float angle, float centerY,
                float radius, float tilt, float3 tint)
            {
                float3 previous = RingPoint(angle, radius, centerY, tilt);
                [unroll] for (int index = 1; index <= 4; index++)
                {
                    float3 next = RingPoint(angle - index * .12, radius, centerY, tilt);
                    AddFilament(light, ray, previous, next, .008, .039, tint, .71 - index * .145);
                    previous = next;
                }
                AddGlow(light, ray, RingPoint(angle, radius, centerY, tilt), .014, .063, tint, 1.39, 1.0);
            }

            void DrawIgnition(inout AccentLight light, AccentRay ray, float seconds, float phase)
            {
                if (!HitsEnvelope(ray, float3(0,0,0), 1.30)) return;
                const float3 gold = float3(1,.53,.17);
                const float3 violet = float3(.54,.18,1);
                DrawRingPulse(light, ray, seconds * 1.48 + phase * 6.28, .491, .728, .092, gold);
                DrawRingPulse(light, ray, -seconds * 1.18 + phase * 6.28 + 2.6, -.082, .789, .006, gold);
                float pulse = .39 + .55 * pow(.5 + .5 * sin(seconds * 2.23 + phase * 6.28), 2.0);
                AddGlow(light, ray, float3(0,1.171,0), .020, .095, gold, pulse, 1.0);
                AddGlow(light, ray, float3(0,-1.170,0), .017, .084, lerp(gold, violet, .48), pulse * .8, 1.0);
            }

            void DrawGuardian(inout AccentLight light, AccentRay ray, float seconds, float phase)
            {
                if (!HitsEnvelope(ray, float3(0,1.07,0), .53)) return;
                float timing = seconds * (1.04 + .31 * _FacilityActivity.z) + phase;
                float life = frac(timing);
                float flash = smoothstep(.05,.16,life) * (1.0 - smoothstep(.36,.62,life));
                float3 element = max(0.0, _FacilityElement.rgb);
                element /= max(.16,max(element.r,max(element.g,element.b)));
                float3 tint = lerp(float3(.52,.17,1),element,.72);
                AddGlow(light,ray,float3(0,.945,0),.019,.110,tint,.50 + .64 * flash,1.0);
                // 갈라지는 방전은 번개를 장착한 위성에서만 그린다.
                if (_FacilityActivity.z <= .5 || flash < .025) return;

                float turn = .25 * sin(floor(timing) * 2.61 + phase * 6.28);
                float2 axis = float2(cos(turn),sin(turn));
                float jitter = sin(floor(seconds * 19.0) * 7.41 + phase * 6.28);
                float3 start = float3(0,.934,0);
                float3 first = float3(axis.x * .066,.995,axis.y * .066 + jitter * .013);
                float3 knee = float3(axis.x * .16,1.06 + jitter * .035,axis.y * .16 - jitter * .024);
                float3 bend = float3(axis.x * .226,1.04,axis.y * .226 + jitter * .026);
                float3 ridge = float3(axis.x * .292,1.14 + jitter * .024,axis.y * .292);
                float3 end = float3(axis.x * .405,1.16,axis.y * .405 - jitter * .013);
                float power = flash * (1.56 + .47 * _FacilityActivity.z) * (.88 + .12 * jitter);
                AddFilament(light,ray,start,first,.010,.049,tint,power);
                AddFilament(light,ray,first,knee,.009,.044,tint,power);
                AddFilament(light,ray,knee,bend,.008,.039,tint,power * .86);
                AddFilament(light,ray,bend,ridge,.007,.034,tint,power * .78);
                AddFilament(light,ray,ridge,end,.005,.029,tint,power * .52);
                float3 fork = knee + float3(.026,.087,.065);
                AddFilament(light,ray,knee,fork,.005,.025,tint,power * .41);
                AddFilament(light,ray,fork,fork + float3(.081,.036,-.018),.004,.021,tint,power * .28);
            }

            FacilityOutput AccentFrag(FacilityVaryings input)
            {
                float opacity = saturate(_FacilitySettings.w) * saturate(_FacilityActivity.x) * _AccentStrength;
                clip(opacity - .001);
                AccentRay ray;
                ray.footprint = clamp(max(length(ddx(input.proxy)),length(ddy(input.proxy))) * .63, .0018, .032);
                FacilityRay(input.proxy, ray.origin, ray.direction);
                ray.opaqueDistance = OpaqueDistance(GetNormalizedScreenSpaceUV(input.positionCS), ray.origin, ray.direction);

                float phase = frac(dot(_FacilityCenterRadius.xz,float2(.0273,.0431)));
                float seconds = _FacilitySettings.x * _AccentSpeed;
                AccentLight light;
                light.radiance = 0.0;
                light.distance = 1e10;
                int kind = (int)_FacilityKind;
                [branch] if (kind == 3)
                    DrawCollector(light, ray, seconds, phase);
                else if (kind == 2)
                    DrawIgnition(light, ray, seconds, phase);
                else if (kind == 4 || kind == 5)
                    DrawGuardian(light, ray, seconds, phase);

                float3 emission = min(light.radiance * opacity, 6.5);
                clip(max(emission.r,max(emission.g,emission.b)) - .002);
                FacilityOutput output;
                float3 surface = ray.origin + ray.direction * light.distance;
                float dustOpacity = MapTestDustAtSurface(FacilityLocalToWorld(surface)).x;
                output.depth = FacilityDepth(surface);
                output.color = float4(emission * (1.0 - dustOpacity), 0.0);
                return output;
            }
            ENDHLSL
        }
    }
}
