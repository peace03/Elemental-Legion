Shader "Elemental Legion/Space Rock"
{
    Properties
    {
        _SunDir ("시설 주광을 향한 방향", Vector) = (0.355, 0.743, -0.567, 0)
        _Exposure ("암석의 밝기", Range(0.1, 2.0)) = 0.85
        _TumbleSpeed ("자전 속도 (도/초)", Range(0, 3)) = 0.9
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Rock"
            Cull Back ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LegionNearDust.hlsl"
            #include "LegionBurstWave.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SunDir, _RockFrame, _RockDustFlow, _NearDustTint;
                float4 _RockBurstSource, _RockBurstWave;
                // x: 맵 밖 밝기 비율(1이면 그대로), y: 경계에서 어두워지는 거리(m)
                float4 _RockOutside;
                float _Exposure, _TumbleSpeed, _NearDustSpacing;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half3 albedo : TEXCOORD2;
                float3 fromCenterWS : TEXCOORD3;
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                // 바위마다 자전축과 속도가 달라 깨진 면이 같은 박자로 밝아지지 않습니다.
                float seed = frac(dot(center.xz, float2(.0513, .0739)));
                float angle = radians(_TumbleSpeed) * _RockFrame.z * lerp(-.84, 1.14, seed);
                float s, c;
                sincos(angle, s, c);
                float2x2 spin = float2x2(c, -s, s, c);
                float3 p = input.positionOS, n = input.normalOS;
                p.xz = mul(spin, p.xz);
                n.xz = mul(spin, n.xz);
                Varyings output;
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(n);
                output.albedo = input.color.rgb;
                output.fromCenterWS = output.positionWS - center;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = input.positionWS - eye;
                float2 ground = eye.xz + ray.xz * (-eye.y / min(ray.y, -.001));
                // 우주 배경과 같은 기준으로 맵 밖에 보이는 암석은 지우지 않고 어둡게 한다.
                float2 beyond2 = max(-ground, ground - _RockFrame.x);
                float beyond = ray.y < 0.0 ? max(beyond2.x, beyond2.y) : 1e6;
                float outsideDim = lerp(1.0, saturate(_RockOutside.x), smoothstep(0.0, max(1.0, _RockOutside.y), beyond));
                // 나타나는 중에는 색과 깊이를 같은 픽셀에만 기록해 뒤쪽 산란광도 함께 줄어들게 합니다.
                if (_RockFrame.y < .9999)
                {
                    float coverage = frac(52.982919 * frac(dot(floor(input.positionCS.xy), float2(.06711056, .00583715))));
                    clip(_RockFrame.y - coverage);
                }
                half3 n = normalize(input.normalWS);
                half3 sun = normalize(_SunDir.xyz);
                half diffuse = saturate(dot(n, sun));
                half bounce = saturate(dot(n, normalize(float3(-.56, .24, .79))));
                half grazing = 1.0h - saturate(dot(n, normalize(-ray)));
                half3 ambient = half3(.15, .23, .32) + half3(.15, .32, .48) * bounce;
                half3 light = ambient + diffuse * half3(1.20, 1.02, .81);
                half3 color = input.albedo * light * _Exposure;
                color += half3(.003, .009, .014) * (grazing * grazing * bounce);
                half bevel = saturate(dot(n, normalize(float3(-.68, .57, -.46))));
                color += half3(.034, .023, .013) * bevel * bevel * saturate(grazing * 1.65);
                [branch] if (_RockBurstSource.w > 0.0)
                {
                    // 면이 거친 암석도 중앙이 통째로 빛나지 않도록 중심에서 표면을 향한 방향으로 외곽을 찾는다.
                    float3 outward = SafeNormalize(input.fromCenterWS);
                    float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                    float edge = 1.0 - smoothstep(.26, .64, abs(dot(outward, view)));
                    [branch] if (edge > 0.0)
                    {
                        float3 rimNormal = SafeNormalize(outward + n);
                        float wave = LegionBurstSurfaceWave(input.positionWS, rimNormal, _RockBurstSource.xyz,
                            _RockFrame.z, _RockBurstWave.x, _RockBurstWave.y, _RockBurstWave.z);
                        color += half3(.065, .93, 1.68) * (_RockBurstSource.w * wave * edge * lerp(.62, 1.0, grazing));
                    }
                }
                color = LegionCompositeNearDust(color, eye, normalize(ray), _RockFrame.x, _RockFrame.w,
                    _NearDustTint.w, _NearDustSpacing, _NearDustTint.rgb, _RockDustFlow,
                    _RockBurstSource.xyz, _RockFrame.z, float4(_RockBurstWave.xyz, _RockBurstWave.w));
                return half4(color * outsideDim, 1);
            }
            ENDHLSL
        }
    }
}
