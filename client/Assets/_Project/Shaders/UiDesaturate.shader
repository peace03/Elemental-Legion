Shader "Elemental Legion/UI/Desaturate"
{
    // 지금 쓸 수 없는 UI 그림(양성 불가 원소 등)을 회색 쪽으로 채도를 낮춰 그린다. 밝기는 Image 색으로 낮춘다.
    // 기본 UI 셰이더처럼 스텐실 마스크·RectMask2D 잘라내기를 지원한다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Saturation ("Saturation (0 회색 ~ 1 원본)", Range(0, 1)) = 0.2
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _ClipRect;
            half _Saturation;

            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Fragment { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float4 world : TEXCOORD1; };

            Fragment vert(Vertex input)
            {
                Fragment output;
                output.world = input.position;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color;
                return output;
            }

            half4 frag(Fragment input) : SV_Target
            {
                half4 color = tex2D(_MainTex, input.uv);
                half gray = dot(color.rgb, half3(0.299, 0.587, 0.114));
                color.rgb = lerp(gray.xxx, color.rgb, _Saturation);
                color *= input.color;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.world.xy, _ClipRect);
                #endif
                return color;
            }
            ENDHLSL
        }
    }
}
