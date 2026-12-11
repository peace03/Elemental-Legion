Shader "Elemental Legion/Unit Health Ring"
{
    Properties
    {
        _BaseColor ("소유 색", Color) = (0.05, 0.75, 0.95, 1)
        _LostBrightness ("잃은 체력 구간의 밝기 비율", Range(0, 1)) = 0.22
        _GapSoftness ("남은 체력 끝의 경계 폭 (한 바퀴 비율)", Range(0.001, 0.05)) = 0.006
        _TrailColor ("방금 깎인 체력(고스트) 구간의 색", Color) = (1, 0.93, 0.72, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "HealthRing"
            Cull Back ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _TrailColor;
                float _LostBrightness, _GapSoftness;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Ring)
                // 잃은 체력 비율(0~1)입니다. 값을 넘기지 않으면 0이라 가득 찬 링입니다.
                UNITY_DEFINE_INSTANCED_PROP(float, _RingLost)
                // 방금 깎여 아직 고스트로 남은 체력 비율(0~1)입니다. 잃은 구간 중 남은 체력 쪽 끝에 붙어 줄어듭니다.
                UNITY_DEFINE_INSTANCED_PROP(float, _RingTrail)
            UNITY_INSTANCING_BUFFER_END(Ring)

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.local = input.positionOS.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float lost = saturate(UNITY_ACCESS_INSTANCED_PROP(Ring, _RingLost));
                // 화면 아래쪽(-Z)이 시작이자 끝입니다. 잃은 체력은 그 지점에서 좌우로 같은 폭씩 벌어집니다.
                float fromBottom = acos(clamp(-normalize(input.local + float2(0, 1e-5)).y, -1.0, 1.0)) / PI;
                float lit = lost <= 0.0 ? 1.0 : smoothstep(lost - _GapSoftness, lost + _GapSoftness, fromBottom);
                // 고스트 구간은 [lost - trail, lost]입니다. trail이 0이면 기존 표시와 같습니다.
                float trailStart = lost - saturate(UNITY_ACCESS_INSTANCED_PROP(Ring, _RingTrail));
                float trail = trailStart >= lost ? 0.0 : smoothstep(trailStart - _GapSoftness, trailStart + _GapSoftness, fromBottom);
                float3 dark = _BaseColor.rgb * _LostBrightness;
                return half4(lerp(lerp(dark, _TrailColor.rgb, trail), _BaseColor.rgb, lit), 1.0);
            }
            ENDHLSL
        }
    }
}
