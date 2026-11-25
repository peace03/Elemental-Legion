Shader "Elemental Legion/UI/Menu Planet"
{
    Properties
    {
        [PerRendererData] _MainTex ("Planet atlas", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Fragment { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Fragment input) : SV_Target
            {
                half3 planet = tex2D(_MainTex, input.uv).rgb;
                // 한 칸의 바깥으로 갈수록 검정 바탕이 투명해지고, 안쪽의 그림자는 원본을 유지한다.
                float2 local = frac(input.uv * float2(4, 2));
                float distanceToCenter = length((local - float2(.5, .479)) * float2(1, 1.333333));
                half mask = 1 - smoothstep(.417, .493, distanceToCenter);
                return half4(planet * input.color.rgb, mask * input.color.a);
            }
            ENDHLSL
        }
    }
}
