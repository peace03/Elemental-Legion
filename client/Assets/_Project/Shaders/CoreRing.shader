// 원소핵의 얇은 은백색 금속 고리입니다. 최대 축소에서도 선이 끊기지 않게 최소 화면 두께를 둡니다.
Shader "ElementalLegion/CoreRing"
{
    Properties
    {
        _Color("금속 색", Color) = (.62,.67,.76,1)
        [HDR] _Highlight("가장자리 하이라이트 색", Color) = (1.9,2.05,2.4,1)
        _TubeRadius("메시의 관 반지름(지름 1 기준)", Float) = .016
        _LineRadius("고리 선의 반지름(m). 고리 크기와 무관합니다.", Range(.002,.05)) = .011
        _MinPixels("선의 최소 두께(px)", Range(0,4)) = 1.4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _Highlight;
            float _TubeRadius, _LineRadius, _MinPixels;
        CBUFFER_END
        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };
        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output;
            float3 positionWS = TransformObjectToWorld(input.positionOS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
            float pixel = 2 * abs(TransformWorldToHClip(positionWS).w) / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
            // 크기가 다른 고리도 선 굵기는 같게 맞춘다.
            positionWS += output.normalWS * (max(_LineRadius, _MinPixels * .5 * pixel) - _TubeRadius * scale);
            output.positionCS = TransformWorldToHClip(positionWS);
            output.viewWS = GetWorldSpaceViewDir(positionWS);
            return output;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(input.viewWS);
                float3 key = normalize(float3(-.55, .7, -.45));
                float3 back = normalize(float3(.7, .25, .65));
                half diffuse = saturate(dot(n, key));
                half glint = pow(saturate(dot(n, normalize(key + v))), 24) + pow(saturate(dot(n, normalize(back + v))), 18) * .7;
                half rim = pow(1 - saturate(dot(n, v)), 3);
                return half4(_Color.rgb * (.22 + diffuse * .55 + rim * .35) + _Highlight.rgb * glint, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half Depth(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
    }
}
