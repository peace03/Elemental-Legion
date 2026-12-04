// 원소핵의 흰 실 같은 고리입니다. 가산 혼합과 가장자리 감쇠로 얇은 선이 끊겨 보이지 않게 합니다.
Shader "ElementalLegion/CoreRing"
{
    Properties
    {
        [HDR] _Color("실 색", Color) = (.78,.8,.86,1)
        _TubeRadius("메시의 관 반지름(지름 1 기준)", Float) = .016
        _LineRadius("실의 반지름(m). 고리 크기와 무관합니다.", Range(.001,.03)) = .0045
        _MinPixels("실의 최소 두께(px)", Range(0,4)) = 1.5
        _FarBrightness("실이 화면에서 아주 가늘 때의 밝기 비율", Range(.1,1)) = .45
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
                float _TubeRadius, _LineRadius, _MinPixels, _FarBrightness;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; half fade : TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float pixel = 2 * abs(TransformWorldToHClip(positionWS).w) / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                // 크기가 다른 고리도 실 굵기는 같게 맞춘다.
                positionWS += output.normalWS * (max(_LineRadius, _MinPixels * .5 * pixel) - _TubeRadius * scale);
                output.positionCS = TransformWorldToHClip(positionWS);
                // 축소해 실이 겹치면 흰 원반으로 뭉치므로 실제 두께(0.2~0.7px)에 따라 어둡게 한다.
                output.fade = lerp(_FarBrightness, 1, saturate((_LineRadius * 2 / pixel - .2) / .5));
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half facing = abs(dot(normalize(input.normalWS), normalize(input.viewWS)));
                return half4(_Color.rgb * saturate(facing * 1.35) * input.fade, 1);
            }
            ENDHLSL
        }
    }
}
