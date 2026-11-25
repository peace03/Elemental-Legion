Shader "Elemental Legion/UI/Tactical HUD Backdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _BlurRadius ("흐림 샘플 간격 (화면 픽셀)", Range(0.5, 3)) = 1.5
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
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
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            Texture2D _MapTestHudBackdrop;
            SamplerState sampler_LinearClamp;
            float _BlurRadius;
            float4 _ClipRect;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float layer : TEXCOORD0;
                float4 mask : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    output.color.rgb = UIGammaToLinear(output.color.rgb);
                output.layer = input.uv.x;
                float2 pixelSize = output.position.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = float4(input.position.xy * 2 - rect.xy - rect.zw,
                    0.25 / (0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 result = input.color;
                UNITY_BRANCH
                if (input.layer < 0.5)
                {
                    uint width, height;
                    _MapTestHudBackdrop.GetDimensions(width, height);
                    // 캡처가 없으면 Render Graph의 작은 기본 텍스처가 바인딩된다.
                    UNITY_BRANCH
                    if (width < 8 || height < 8) return 0;

                    float2 uv = input.position.xy / _ScreenParams.xy;
                    float2 stepUV = _BlurRadius / _ScreenParams.xy;
                    float2 horizontal = float2(stepUV.x, 0);
                    float2 vertical = float2(0, stepUV.y);
                    result.rgb = _MapTestHudBackdrop.SampleLevel(sampler_LinearClamp, uv, 0).rgb * 0.4;
                    result.rgb += (_MapTestHudBackdrop.SampleLevel(sampler_LinearClamp, uv - horizontal, 0).rgb
                        + _MapTestHudBackdrop.SampleLevel(sampler_LinearClamp, uv + horizontal, 0).rgb
                        + _MapTestHudBackdrop.SampleLevel(sampler_LinearClamp, uv - vertical, 0).rgb
                        + _MapTestHudBackdrop.SampleLevel(sampler_LinearClamp, uv + vertical, 0).rgb) * 0.15;
                }

                #ifdef UNITY_UI_CLIP_RECT
                float2 clipMask = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                result.a *= clipMask.x * clipMask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(result.a - 0.001);
                #endif
                result.rgb *= result.a;
                return result;
            }
            ENDHLSL
        }
    }
}
