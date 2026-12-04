// 원소핵의 중심광(카메라를 보는 판)과 바닥 후광(누운 판)에 쓰는 가산 셰이더입니다.
Shader "ElementalLegion/CoreGlow"
{
    Properties
    {
        [HDR] _Color("색(실행 중 ElementalVisuals가 지정)", Color) = (.2,.55,1,1)
        _Intensity("밝기 배율", Range(0,6)) = 1
        _Hot("중심 흰빛의 세기", Range(0,4)) = 1
        _MinPixels("최소 화면 지름(px)", Range(0,64)) = 12
        [Toggle] _Billboard("카메라를 바라보기", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Hot, _MinPixels, _Billboard;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 center = TransformObjectToWorld(0);
                float size = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float pixel = 2 * abs(TransformWorldToHClip(center).w) / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float grow = max(1, _MinPixels * pixel / max(size, 1e-4));
                float3 positionWS = _Billboard > .5
                    ? center + (UNITY_MATRIX_V[0].xyz * input.positionOS.x + UNITY_MATRIX_V[1].xyz * input.positionOS.y) * size * grow
                    : center + (TransformObjectToWorld(input.positionOS) - center) * grow;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.positionOS.xy * 2;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half r = length(input.uv);
                half soft = saturate(1 - r);
                half core = saturate(1 - r * 3);
                half3 color = _Color.rgb * (soft * soft + core * 2) + core * core * _Hot * max(_Color.r, max(_Color.g, _Color.b)) * .5;
                return half4(color * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
