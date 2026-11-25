Shader "ElementalLegion/VolcanicLava"
{
    Properties
    {
        _CrustColor("굳은 용암 색", Color) = (.115,.091,.083,1)
        _EdgeColor("용암 가장자리 발광색", Color) = (.78,.215,.064,1)
        _CoreColor("용암 중심부 발광색", Color) = (1,.47,.15,1)
        _EdgeIntensity("가장자리 발광 세기", Range(0,2)) = .8
        _CoreIntensity("중심부 발광 세기", Range(0,2)) = .9
        _FlowSpeed("흐름 속도(m/s)", Range(0,6)) = 1.2
        _LavaColorMap("굳은 용암 색상 텍스처", 2D) = "white" {}
        _LavaEmissionMap("용암 발광 마스크", 2D) = "black" {}
        [Normal] _LavaNormalMap("굳은 용암 노멀", 2D) = "bump" {}
        _LavaTextureStrength("용암 텍스처 농도", Range(0,1)) = 0
        _LavaTextureScale("용암 텍스처 반복(횡단, 미터당)", Vector) = (2,.20,0,0)
        [HideInInspector] _SculptedLayer("굽이 표면 종류", Float) = 0
        [HideInInspector] _SculptedBendLimits("굽이 연결 범위와 전이", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _CrustColor, _EdgeColor, _CoreColor;
            half _EdgeIntensity, _CoreIntensity, _LavaTextureStrength;
            float _FlowSpeed;
            float4 _LavaTextureScale;
            float4 _SculptedBendLimits;
            half _SculptedLayer;
        CBUFFER_END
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
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_LavaColorMap); SAMPLER(sampler_LavaColorMap);
            TEXTURE2D(_LavaEmissionMap); SAMPLER(sampler_LavaEmissionMap);
            TEXTURE2D(_LavaNormalMap); SAMPLER(sampler_LavaNormalMap);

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
                float2 uv : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float Hash(float2 cell)
            {
                float3 p = frac(float3(cell.xyx) * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                float bottom = lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x);
                float top = lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x);
                return lerp(bottom, top, f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float across = input.uv.x;
                float along = input.uv.y;
                float2 world = input.positionWS.xz;

                // 굳은 덩어리의 가장자리를 따라 물길이 갈라지고 그 안에서 밝은 무늬가 움직인다.
                float bend = Noise(float2(along * .14, 8.7)) - .5;
                float width = lerp(.19, .37, Noise(float2(along * .11, 25.1)));
                float x = across - .5 - bend * .45;
                float shelf = Noise(float2(across * 9, along * .34) + float2(4.2, 1.3));
                float grain = Noise(world * 1.85 + 7.3);
                float rope = x * 17 + shelf * 3.4 + bend * 4 + grain * .9;
                float ridge = saturate(1 - abs(frac(rope) * 2 - 1));
                ridge = lerp(ridge * ridge, .32, saturate(fwidth(rope) * 2));
                float split = smoothstep(.34, .73, Noise(float2(along * .096, 13.4)));
                float mainHeat = .46 - abs(x + split * .15) / width * lerp(.94, 1.65, split);
                float branchHeat = lerp(-.18, .41, split) - abs(x - split * .23) / width * 1.74;
                float hot = max(mainHeat, branchHeat) + (shelf - .5) * .60 + (grain - .5) * .13;
                float aa = clamp(fwidth(hot), .012, .08);
                float exposed = smoothstep(-aa, .10 + aa, hot);
                float nearLip = 1 - smoothstep(.008, .11, abs(hot - .025));

                float travel = along - _Time.y * _FlowSpeed;
                float flow = Noise(float2(across * 30 + bend * 8, travel * .52) + float2(11, 2));
                float shear = Noise(float2(across * 62 + shelf * 3, travel * 1.34) + 21);
                // 조형한 굽이는 메시가 노출 면을 정하고 양 끝에서 기존 물길의 무늬로 이어진다.
                half solidCrust = step(1.5h, _SculptedLayer);
                float margin = min(world.y - _SculptedBendLimits.x, _SculptedBendLimits.y - world.y);
                float openFlow = (saturate(_SculptedLayer) - solidCrust) * smoothstep(0, 1, margin * _SculptedBendLimits.z);
                float oldShore = 1 - max(openFlow, solidCrust);
                exposed = lerp(exposed, .24 + .76 * smoothstep(.26, .73, flow * .62 + grain * .38), openFlow) * (1 - solidCrust);
                nearLip *= oldShore;
                float thread = abs(flow + (shear - .5) * .26 - .67);
                float threadWidth = clamp(fwidth(thread), .014, .065);
                float strand = 1 - smoothstep(threadWidth * .5, threadWidth + .043, thread);
                float liquid = exposed * (.26 + .58 * flow);
                float whiteHot = exposed * strand * (.09 + .72 * shear);
                whiteHot += nearLip * smoothstep(.58, .81, shear) * .64;

                half3 normalWS = normalize(input.normalWS);
                half3 crustColor = _CrustColor.rgb * (1.75 + ridge * (1.5 + shelf * .65)) * (.46 + .54 * grain);
                half crustCoverage = (1 - exposed) * _LavaTextureStrength;
                [branch] if (_LavaTextureStrength > 0)
                {
                    float2 crustUV = float2(along * _LavaTextureScale.y, 1 - (across + bend * .19) * _LavaTextureScale.x);
                    float2 liquidUV = float2(across, travel) * _LavaTextureScale.xy;
                    half3 textureColor = SAMPLE_TEXTURE2D(_LavaColorMap, sampler_LavaColorMap, crustUV).rgb;
                    half3 emission = SAMPLE_TEXTURE2D(_LavaEmissionMap, sampler_LavaEmissionMap, liquidUV).rgb;
                    half emissionMask = max(emission.r, max(emission.g, emission.b));
                    half3 bump = UnpackNormal(SAMPLE_TEXTURE2D(_LavaNormalMap, sampler_LavaNormalMap, crustUV));
                    float3 dpdx = ddx(input.positionWS), dpdy = ddy(input.positionWS);
                    float2 duvdx = ddx(crustUV), duvdy = ddy(crustUV);
                    float orientation = sign(duvdx.x * duvdy.y - duvdy.x * duvdx.y);
                    float3 axisU = SafeNormalize(dpdx * duvdy.y - dpdy * duvdx.y) * orientation;
                    float3 axisV = SafeNormalize(dpdy * duvdx.x - dpdx * duvdy.x) * orientation;
                    // 사진 밝기를 얕은 높이로 읽고 월드 좌표에서 주름의 기울기를 구한다.
                    float height = sqrt(saturate(dot(textureColor, float3(.22, .70, .08)))) * .05;
                    float3 acrossDx = cross(dpdy, normalWS);
                    float3 acrossDy = cross(normalWS, dpdx);
                    float determinant = dot(dpdx, acrossDx);
                    float3 heightSlope = (acrossDx * ddx(height) + acrossDy * ddy(height)) * (sign(determinant) / max(abs(determinant), 1e-7));
                    heightSlope *= min(1, .38 * rsqrt(max(dot(heightSlope, heightSlope), 1e-6)));
                    normalWS = normalize(normalWS + (axisU * bump.x + axisV * bump.y) * _LavaTextureStrength - heightSlope * crustCoverage);
                    // 사진의 RGB와 주름 명암을 유지하고 밝은 조각만 부드럽게 눌러 준다.
                    half3 photoCrust = textureColor * half3(1.04, 1, .94) / (1 + textureColor * 4);
                    photoCrust = photoCrust * (1.18 + ridge * .17) + _CrustColor.rgb * .38;
                    crustColor = lerp(crustColor, photoCrust, _LavaTextureStrength);
                    whiteHot += exposed * smoothstep(.16, .85, emissionMask) * _LavaTextureStrength * (.46 + .32 * openFlow);
                }
                Light main = GetMainLight();
                half lambert = saturate(dot(normalWS, main.direction));
                half occlusion = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS)).indirectAmbientOcclusion;
                half3 crust = crustColor * lerp(.65, 1.30, lambert) * max(occlusion, .60 * _LavaTextureStrength);
                crust *= 1 + solidCrust * .36;
                half3 halfway = SafeNormalize(main.direction + GetWorldSpaceNormalizeViewDir(input.positionWS));
                half specular = pow(saturate(dot(normalWS, halfway)), 14) * lambert * crustCoverage * .024;
                half3 reflectedHeat = _EdgeColor.rgb * nearLip * (.10 + ridge * .18);
                float fringeDistance = abs(hot + .18 + (shelf - .5) * .14);
                float fringe = (1 - smoothstep(.008, .024 + aa * .40, fringeDistance)) * smoothstep(.42, .73, shelf + flow * .17) * oldShore;
                half3 color = crust * (1 - exposed * .82) + reflectedHeat * _EdgeIntensity + saturate(main.color) * specular;
                color += _EdgeColor.rgb * _EdgeIntensity * (liquid + fringe * .41);
                color += _CoreColor.rgb * _CoreIntensity * exposed * (.12 + flow * (.28 + shear * .39));
                color += _CoreColor.rgb * half3(1.48, 2.7, 6.8) * _CoreIntensity * whiteHot;
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
