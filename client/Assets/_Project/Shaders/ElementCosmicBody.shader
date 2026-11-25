Shader "ElementalLegion/ElementCosmicBody"
{
    Properties
    {
        [Enum(Light,7,Decay,9,DarkMatter,10,Gravity,11,Magnetism,12)] _CosmicStyle ("원소 형태", Float) = 7
        _CosmicGlow ("발광 강도", Range(0,4)) = 1
        _CosmicMotion ("움직임 속도", Range(0,3)) = 1
        _CosmicScale ("본체 크기", Range(0.7,1.25)) = 1
        [HideInInspector] _CosmicTime ("Frame Time", Float) = -1
        [PerRendererData] _UnitBodyAction ("Attack, Hit, Move, Conversion", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "CosmicBody"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "MapTestTravelDust.hlsl"
            #include "ElementCosmicRiftField.hlsl"
            #include "ElementCosmicLightDark.hlsl"
            #include "ElementCosmicGravity.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _CosmicStyle;
                float _CosmicGlow;
                float _CosmicMotion;
                float _CosmicScale;
                float _CosmicTime;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(CosmicProperties)
                UNITY_DEFINE_INSTANCED_PROP(float4, _UnitBodyAction)
            UNITY_INSTANCING_BUFFER_END(CosmicProperties)

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                nointerpolation float4 action : TEXCOORD1;
                nointerpolation float seed : TEXCOORD2;
                nointerpolation float dustOpacity : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                float3 centerVS = TransformWorldToView(centerWS);
                float diameter = length(GetObjectToWorldMatrix()._m00_m10_m20);
                float4 action = UNITY_ACCESS_INSTANCED_PROP(CosmicProperties, _UnitBodyAction);
                float2 extent = float2(1.0 + 0.08 * action.z - 0.07 * action.y,
                    1.0 + 0.10 * action.x - 0.05 * action.z);
                // 카메라의 X·Y축으로 펼쳐 비스듬한 전장 카메라에서도 원형과 원반의 기울기를 유지한다.
                centerVS.xy += input.positionOS.xy * diameter * clamp(_CosmicScale, 0.7, 1.25) * extent;
                output.positionCS = mul(GetViewToHClipMatrix(), float4(centerVS, 1.0));
                output.local = input.positionOS.xy * 2.0;
                output.action = action;
                // 프레임마다 보간되는 위치의 영향을 받지 않고 개체별로 다른 위상을 쓴다.
                output.seed = action.w;
                output.action.w = 0.0;
                output.dustOpacity = MapTestDustAtSurface(centerWS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.local;
                float t = (_CosmicTime >= 0.0 ? _CosmicTime : _Time.y) * _CosmicMotion;
                float seed = input.seed;
                float4 action = saturate(input.action);
                float4 body;
                [branch] if (_CosmicStyle < 8.0)
                    body = CosmicLight(p, t, seed, action);
                else if (_CosmicStyle < 9.5)
                    body = CosmicDecay(p, t, seed, action);
                else if (_CosmicStyle < 10.5)
                    body = CosmicDarkMatter(p, t, seed, action);
                else if (_CosmicStyle < 11.5)
                    body = CosmicGravity(p, t, seed, action);
                else
                    body = CosmicMagnetism(p, t, seed, action);

                float edge = 1.0 - smoothstep(0.91, 1.0, max(abs(p.x), abs(p.y)));
                // 1 이하의 재질 색(예: 굴절된 바닥)은 유지하고 강한 HDR 광량만 추가로 조절한다.
                body.rgb = min(body.rgb, body.a) + max(body.rgb - body.a, 0.0) * _CosmicGlow;
                float alpha = saturate(body.a);
                return float4(MapTestDustPremultiplied(body.rgb, alpha, input.dustOpacity), alpha) * edge;
            }
            ENDHLSL
        }
    }
}
