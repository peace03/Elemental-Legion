Shader "ElementalLegion/PrimordialBasalt"
{
    Properties
    {
        _BasaltColor("굳은 암반 색", Color) = (.28,.265,.255,1)
        _AshColor("거친 화산재 색", Color) = (.35,.327,.30,1)
        _GrainScale("큰 돌결의 미터당 빈도", Range(.1,2)) = .55
        _ReliefStrength("돌결의 노멀 강도", Range(0,1)) = .62
        _AshSmoothness("화산재 매끈함", Range(0,1)) = .19
        _RidgeSmoothness("암반 마루 매끈함", Range(0,1)) = .57
        _AmbientFill("어두운 면의 보조광", Range(0,.5)) = .09
        [NoScaleOffset] _PlateSurfaceMap("암판의 색과 매끈함", 2D) = "gray" {}
        [NoScaleOffset] _CrustDetailMap("구간 전체의 층리와 돌결", 2D) = "gray" {}
        _CrustDetailStrength("구간 고유 돌결의 반영 비율", Range(0,1)) = 0
        _CrustReflectance("현무암의 반사 밝기", Range(.5,4)) = 1
        _PlateSurfaceStrength("암판 지도의 반영 비율", Range(0,1)) = 0
        _PlateTileMeters("암판 지도의 반복 길이(m)", Range(4,32)) = 13
        [Normal][NoScaleOffset] _RockFaceMap("깨진 단면의 노멀", 2D) = "bump" {}
        _RockFaceStrength("깨진 단면의 요철", Range(0,1)) = .55
        _RockFaceTileMeters("단면 질감의 반복 길이(m)", Range(1,12)) = 4
        _SunlitTint("주광을 향한 단면의 따뜻한 빛", Color) = (1,.69,.46,1)
        [NoScaleOffset] _LavaFlowMap("용암 노출과 흐름 방향", 2D) = "black" {}
        _LavaCoolKelvin("식어가는 용암의 색온도(K)", Range(1000,2200)) = 1175
        _LavaHotKelvin("가장 뜨거운 용암의 색온도(K)", Range(1000,2800)) = 2200
        _LavaIntensity("용암 발광 세기", Range(0,6)) = 1.75
        _LavaFlowSpeed("용암 흐름 속도(m/s)", Range(0,6)) = 1.65
        _LavaPulseSize("열 덩어리 크기(m)", Range(.5,12)) = 2.8
        _LavaDistortion("흐름의 국소 왜곡", Range(0,2)) = .4
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_PlateSurfaceMap);
        SAMPLER(sampler_PlateSurfaceMap);
        TEXTURE2D(_CrustDetailMap);
        SAMPLER(sampler_CrustDetailMap);
        TEXTURE2D(_RockFaceMap);
        SAMPLER(sampler_RockFaceMap);
        TEXTURE2D(_LavaFlowMap);
        SAMPLER(sampler_LavaFlowMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _BasaltColor, _AshColor, _SunlitTint;
            float _GrainScale, _ReliefStrength;
            half _AshSmoothness, _RidgeSmoothness, _AmbientFill;
            half _PlateSurfaceStrength;
            half _CrustDetailStrength, _CrustReflectance;
            float _PlateTileMeters, _RockFaceStrength, _RockFaceTileMeters;
            float _LavaIntensity, _LavaFlowSpeed, _LavaPulseSize, _LavaDistortion;
            float _LavaCoolKelvin, _LavaHotKelvin;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half fog : TEXCOORD2;
            float2 uv : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output;
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            output.uv = input.uv;
            return output;
        }

        float2 Gradient(float2 cell)
        {
            uint2 index = asuint(int2(cell));
            uint bits = index.x * 0xa24baedbu + index.y * 0x9fb21c65u;
            bits ^= bits >> 16;
            bits *= 0x7feb352du;
            bits ^= bits >> 15;
            bits *= 0x846ca68bu;
            bits ^= bits >> 16;
            float2 gradient = float2(bits & 65535u, bits >> 16) * (1.0 / 32767.5) - 1;
            return gradient * rsqrt(max(dot(gradient,gradient),1e-4));
        }

        float3 TriangleContribution(float2 cell, float2 offset)
        {
            float2 gradient = Gradient(cell);
            float weight = max(0,.5-dot(offset,offset));
            float squared = weight*weight;
            float projection = dot(gradient,offset);
            return squared*weight * float3(weight*projection, weight*gradient - 8*projection*offset);
        }

        float3 NoiseWithGradient(float2 p)
        {
            // 삼각 격자의 세 꼭짓점에 원형 가중치를 주어 사각 격자의 가로·세로 패턴을 피한다.
            const float skew = .3660254;
            const float unskew = .2113249;
            float2 cell = floor(p + (p.x+p.y)*skew);
            float2 first = p - cell + (cell.x+cell.y)*unskew;
            float2 middle = first.x > first.y ? float2(1,0) : float2(0,1);
            float3 noise = TriangleContribution(cell,first)
                         + TriangleContribution(cell+middle,first-middle+unskew)
                         + TriangleContribution(cell+1,first-1+2*unskew);
            return float3(.5,0,0)+noise*34;
        }

        float3 Ridge(float2 p, float2 axis, float frequency, float pixelWidth)
        {
            float2 across = float2(-axis.y,axis.x);
            float2 coordinate = float2(dot(p,axis) * .73, dot(p,across) * 1.24);
            float3 noise = NoiseWithGradient(frequency * coordinate);
            float centered = noise.x - .5;
            float roundedDistance = sqrt(centered*centered + .0016);
            float width = pixelWidth * frequency;
            // 멀리서 한 픽셀보다 작은 돌결은 단계적으로 줄여 반사점의 깜박임을 줄인다.
            float visibility = 1 - smoothstep(.25,.65,width);
            float ridge = saturate(1 - 2*roundedDistance);
            float2 gradient = noise.y*.73*axis + noise.z*1.24*across;
            return float3(ridge*visibility, gradient * (-2*centered/roundedDistance) * visibility);
        }

        half3 BasaltNormal(float3 positionWS, half3 normal, out half ridge, out half ash, out half exposed, out half mineral)
        {
            float2 p = positionWS.xz;
            float pixelWidth = max(length(ddx(p)),length(ddy(p)));
            float3 footing = NoiseWithGradient(p*.089 + float2(39,17));
            float3 scatter = NoiseWithGradient(p*.141 + float2(8,53));
            float2 warped = p + (float2(footing.x,scatter.x)-.5)*3.1;
            float3 broad = Ridge(warped, float2(.94,.342), _GrainScale, pixelWidth);
            float3 broken = Ridge(warped + float2(6.4,17.1), float2(.372,-.928), _GrainScale*2.17,pixelWidth);
            float3 grains = Ridge(p + float2(12.8,3.2), float2(-.64,.768), _GrainScale*5.2,pixelWidth);
            ridge = smoothstep(.48,.85,broad.x*.58 + broken.x*.28 + grains.x*.14);
            ash = smoothstep(.31,.71,footing.x*.61 + scatter.x*.39 - broad.x*.08);
            float face = smoothstep(.08,.38,1-normal.y);
            exposed = face * smoothstep(.36,.69,scatter.x) * saturate(.76 + positionWS.y*.12);
            mineral = smoothstep(.34,.69,.62*footing.x+.38*scatter.x);
            float2 slope = (broad.yz*.073 + broken.yz*.046 + grains.yz*.032) * _ReliefStrength
                         * lerp(.17,.72,face) * lerp(1,.48,ash);
            float3 perturbation = float3(slope.x,0,slope.y) * saturate(normal.y);
            float3 detailUV = positionWS / max(1,_RockFaceTileMeters);
            half2 x = UnpackNormal(SAMPLE_TEXTURE2D(_RockFaceMap,sampler_RockFaceMap,detailUV.zy)).xy;
            half2 z = UnpackNormal(SAMPLE_TEXTURE2D(_RockFaceMap,sampler_RockFaceMap,detailUV.xy)).xy;
            half2 weights = abs(normal.xz);
            weights = (weights*weights)/max(dot(weights,weights),.01);
            // 암판 윗면의 넓은 톤을 살리고 스캔 요철은 실제로 경사진 단면에 집중한다.
            float3 rock = float3(weights.y*z.x, weights.x*x.y+weights.y*z.y, weights.x*x.x);
            perturbation -= rock * (_RockFaceStrength*face);
            return normalize(normal - (perturbation - normal * dot(normal,perturbation)));
        }

        float SampleLavaNoise(float2 uv)
        {
            return NoiseWithGradient(uv).x*.70
                 + NoiseWithGradient(uv*2.13+float2(11.9,2.3)).x*.22
                 + NoiseWithGradient(uv*4.27+float2(3.8,17.2)).x*.08;
        }

        float getDistortedTexture(float2 uv, float time, float2 drift, float amount)
        {
            float2 downslopeUV = uv*.1;
            float height = SampleLavaNoise(downslopeUV);
            float2 localSlope = height - float2(
                SampleLavaNoise(downslopeUV-float2(.1,0)),
                SampleLavaNoise(downslopeUV-float2(0,.1)));
            float2 displacement = amount*localSlope - drift;
            float2 phase = frac(time+float2(0,.5));
            float2 layers = float2(
                SampleLavaNoise(uv + displacement*phase.x),
                SampleLavaNoise(uv + displacement*phase.y + float2(.1,.1)));
            // 쉬고 있는 위상을 섞는 동안 재시작하는 표본의 비중은 0이다.
            float firstWeight = 1 - abs(2*phase.x - 1);
            return dot(layers,float2(firstWeight,1-firstWeight)) * (1-length(localSlope));
        }

        float3 blackbody(float temperatureKelvin)
        {
            // Krystek의 CIE 1960 근사식을 kK 단위로 쓰고, u·v에서 XYZ를 직접 구한다.
            float k = temperatureKelvin*.001;
            float2 numerator = float2(.860117757,.317398726)
                             + k*(float2(.154118254,.0422806245)+k*float2(.128641212,.0420481691));
            float2 denominator = 1+k*(float2(.842420235,-.0289741816)+k*float2(.708145163,.161456053));
            float2 uv = numerator/denominator;
            float3 xyz = float3(1.5*uv.x/uv.y, 1, (2-.5*uv.x-5*uv.y)/uv.y);
            float3 rgb = mul(float3x3(
                3.2404542,-1.5371385,-.4985314,
                -.9692660,1.8760108,.0415560,
                .0556434,-.2040259,1.0572252),xyz);
            float relativeFlux = .16*k*k;
            return max(0,rgb*relativeFlux*relativeFlux);
        }

        half3 LavaEmission(float3 positionWS, float2 uv)
        {
            float3 flow = SAMPLE_TEXTURE2D(_LavaFlowMap,sampler_LavaFlowMap,uv).rgb;
            if (flow.r <= 0 || _LavaIntensity <= 0)
                return 0;

            float2 position = positionWS.xz / max(.5,_LavaPulseSize);
            float2 direction = flow.gb * 2 - 1;
            // 방향이 섞인 합류점에서는 벡터의 길이도 살려 서로 반대인 흐름이 뒤집히는 현상을 피한다.
            direction /= max(1,length(direction));
            float travel = _Time.y * _LavaFlowSpeed / max(.5,_LavaPulseSize);
            float heat = getDistortedTexture(position, travel/3+dot(position,float2(.041,.028)), direction*3, _LavaDistortion);
            float temperature = lerp(_LavaCoolKelvin,max(_LavaCoolKelvin,_LavaHotKelvin),smoothstep(.49,.74,heat));
            return blackbody(temperature) * (saturate(flow.r) * _LavaIntensity);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half ridge, ash, exposed, mineral;
                half3 baseNormal = normalize(input.normalWS);
                half3 normal = BasaltNormal(input.positionWS, baseNormal, ridge, ash, exposed, mineral);
                half polished = exposed * (.30 + ridge*.70) * (1-ash*.60);
                float2 plateUV = input.positionWS.xz / max(4,_PlateTileMeters);
                float2 rotatedUV = float2(dot(plateUV,float2(-.32,.947)),dot(plateUV,float2(-.947,-.32)));
                half4 plateA = SAMPLE_TEXTURE2D(_PlateSurfaceMap,sampler_PlateSurfaceMap,plateUV);
                half4 plateB = SAMPLE_TEXTURE2D(_PlateSurfaceMap,sampler_PlateSurfaceMap,rotatedUV*.81+float2(.37,.53));
                half4 plate = lerp(plateA,plateB,smoothstep(.2,.8,ash));
                half3 basalt = lerp(_BasaltColor.rgb,_AshColor.rgb,.2 + ash*.60);
                half3 albedo = lerp(basalt,plate.rgb,_PlateSurfaceStrength) * lerp(.92,1.15,mineral);
                // 알파는 현재 높이 맵에서 주변 열두 방향의 지면이 가리는 정도를 구한 값이다.
                half4 strata = SAMPLE_TEXTURE2D(_CrustDetailMap,sampler_CrustDetailMap,input.uv);
                albedo = _CrustReflectance * lerp(albedo,strata.rgb * lerp(.86,1.18,mineral),_CrustDetailStrength);
                half lightFacing = smoothstep(.12,.69,dot(baseNormal,GetMainLight().direction));
                half litFace = lightFacing * smoothstep(.05,.27,1-baseNormal.y) * lerp(.48,1,mineral);
                albedo += albedo * _SunlitTint.rgb * litFace * 1.85;
                half smoothness = lerp(lerp(_AshSmoothness,plate.a,_PlateSurfaceStrength),_RidgeSmoothness,polished*.84);

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normal;
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    lighting.shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                #else
                    lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                lighting.fogCoord = input.fog;
                lighting.vertexLighting = VertexLighting(input.positionWS,normal);
                lighting.bakedGI = SampleSH(normal) + _AmbientFill;
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = 1;
                half3 emission = LavaEmission(input.positionWS,input.uv);
                half4 color = UniversalFragmentPBR(lighting,albedo,0,half3(.04,.04,.04),
                    smoothness,lerp(.94,1,ridge) * lerp(1,strata.a,_CrustDetailStrength),emission,1);
                return half4(MixFog(color.rgb,lighting.fogCoord),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half4 Depth(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormals
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 DepthNormals(Varyings input) : SV_Target
            {
                // 화면 공간 접촉 음영은 표면의 작은 반사보다 실제 지형 굴곡을 기준으로 계산한다.
                float3 normal = normalize(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(normal);
                    return half4(PackFloat2To888(saturate(oct*.5+.5)),0);
                #else
                    return half4(normal,0);
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS,normalWS,lightDirectionWS)));
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
