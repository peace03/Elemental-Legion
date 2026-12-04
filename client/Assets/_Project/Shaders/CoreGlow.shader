// 원소핵 시안 전용 가산·불투명 셰이더입니다. 선택 뒤 확정 구현에서 정리합니다.
Shader "ElementalLegion/CoreGlow"
{
    Properties
    {
        [HDR] _Color("색", Color) = (1,.8,.2,1)
        _Mode("0 구체, 1 바닥 후광, 2 빛기둥, 3 단색 고리, 4 면 음영 보석", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _Src("원본 혼합", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst("대상 혼합", Float) = 0
        _ZWrite("깊이 쓰기", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite]
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Mode, _Src, _Dst, _ZWrite;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float3 positionOS : TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceViewDir(world);
                o.positionOS = input.positionOS;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (_Mode > 3.5)
                {
                    // 평면 법선 보석: 면마다 밝기를 크게 갈라 각진 형태가 읽히게 한다.
                    float3 n = normalize(i.normalWS);
                    half key = saturate(dot(n, normalize(float3(-.55, .65, -.2))));
                    half glint = pow(saturate(dot(n, normalize(normalize(i.viewWS) + float3(-.55, .65, -.2)))), 24);
                    return half4(_Color.rgb * (.22 + key * 1.05) + glint * .6, 1);
                }
                if (_Mode > 2.5) return half4(_Color.rgb, 1);
                if (_Mode > 1.5)
                {
                    // 원기둥(높이 -1~1): 위로 갈수록, 가장자리일수록 옅어진다.
                    half up = saturate(.5 - i.positionOS.y * .5);
                    half facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                    return half4(_Color.rgb * up * up * facing * facing, 1);
                }
                if (_Mode > .5)
                {
                    // 사각형(-.5~.5): 가운데가 밝은 원형 후광과 얇은 바깥 테.
                    float r = length(i.positionOS.xy) * 2;
                    half glow = saturate(1 - r);
                    half rim = saturate(1 - abs(r - .82) * 14);
                    return half4(_Color.rgb * (glow * glow + rim * .55), 1);
                }
                half rimLight = pow(1 - saturate(dot(normalize(i.normalWS), normalize(i.viewWS))), 2);
                return half4(_Color.rgb * (.45 + rimLight * 1.6), 1);
            }
            ENDHLSL
        }
    }
}
