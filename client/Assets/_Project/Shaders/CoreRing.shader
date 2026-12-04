// 원소핵 고리에서 빛 구체가 지나간 자리만 보이는 꼬리선입니다. 메시의 +X가 구체 위치이며 가산 혼합입니다.
Shader "ElementalLegion/CoreRing"
{
    Properties
    {
        [HDR] _Color("꼬리선 색", Color) = (.78,.8,.86,1)
        _Trail("꼬리 길이(바퀴, 실행 중 ElementalVisuals가 지정)", Range(0,1)) = .3
        _TubeRadius("메시의 관 반지름(지름 1 기준)", Float) = .016
        _LineRadius("선의 반지름(m). 고리 크기와 무관합니다.", Range(.001,.03)) = .0045
        _GlowRadius("선 둘레 번짐의 반지름(m)", Range(.001,.08)) = .02
        _Glow("번짐의 세기", Range(0,1)) = .28
        _MinPixels("선의 최소 두께(px)", Range(0,4)) = 1.5
        _FarBrightness("선이 화면에서 아주 가늘 때의 밝기 비율", Range(.1,1)) = .45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One One
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _TubeRadius, _LineRadius, _GlowRadius, _Glow, _MinPixels, _FarBrightness, _Trail;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; half fade : TEXCOORD2; float2 ring : TEXCOORD3; half core : TEXCOORD4; };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float pixel = 2 * abs(TransformWorldToHClip(positionWS).w) / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                // 크기가 다른 고리도 선 굵기는 같게 맞춘다. 관은 번짐까지 담고, 가운데 core 비율이 선이다.
                float lineRadius = max(_LineRadius, _MinPixels * .5 * pixel);
                float outer = max(_GlowRadius, lineRadius * 2);
                output.core = lineRadius / outer;
                output.ring = input.positionOS.xy;
                positionWS += output.normalWS * (outer - _TubeRadius * scale);
                output.positionCS = TransformWorldToHClip(positionWS);
                // 축소해 선이 겹치면 흰 원반으로 뭉치므로 실제 두께(0.2~0.7px)에 따라 어둡게 한다.
                output.fade = lerp(_FarBrightness, 1, saturate((_LineRadius * 2 / pixel - .2) / .5));
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half facing = abs(dot(normalize(input.normalWS), normalize(input.viewWS)));
                                // 구체(+X) 뒤로 _Trail 바퀴까지만 남고 나머지는 보이지 않는다.
                half behind = frac(-atan2(input.ring.y, input.ring.x) * (1 / TWO_PI));
                half tail = saturate(1 - behind / max(_Trail, 1e-4));
                // 관 중심선에서의 거리(0~1). 선은 또렷하게, 둘레는 옅게 번진다.
                half d = sqrt(saturate(1 - facing * facing));
                half light = 1 - smoothstep(input.core * .6, input.core * 1.4, d);
                half glow = (1 - d) * (1 - d) * _Glow;
                return half4(_Color.rgb * (light + glow) * tail * input.fade, 1);
            }
            ENDHLSL
        }
    }
}
