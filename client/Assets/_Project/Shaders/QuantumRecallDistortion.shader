Shader "Hidden/ElementalLegion/QuantumRecallDistortion"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Quantum Recall Refraction"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // QuantumRecallDistortionRendererFeature.MaxLenses와 같아야 한다.
            #define MAX_LENSES 8
            float4 _RecallSourceScale;
            float4 _RecallLenses[MAX_LENSES];
            float4 _RecallMotions[MAX_LENSES];
            float _RecallLensCount;

            float2 Refract(float2 uv, float4 lens, float4 motion)
            {
                float2 local = (uv - lens.xy) / lens.zw;
                float radiusSquared = dot(local, local);
                if (radiusSquared >= 1.0) return uv;

                float radius = sqrt(radiusSquared);
                float strength = motion.x;
                float wave = motion.y;
                float contraction = motion.z;
                float edge = 1.0 - radius;
                float falloff = (1.0 - radiusSquared) * (1.0 - radiusSquared);

                // 시전 초반에는 볼록한 굴절이 일렁인다. 수축할수록 더 바깥의 색을 읽어 화면의 형상이 중앙으로 당겨진다.
                float ripple = (-0.42 + 0.13 * sin(9.0 * radius - wave)) * falloff;
                float pull = 1.54 * edge * edge;
                float sampleScale = 1.0 + strength * lerp(ripple, pull, contraction);
                float twist = lerp(0.085 * sin(5.0 * radius - 0.73 * wave), 0.34, contraction);
                float s, c;
                sincos(strength * falloff * twist, s, c);
                float2 rotated = float2(c * local.x - s * local.y, s * local.x + c * local.y);
                // 두 변형의 변위와 그 기울기가 경계에서 0이므로 움직이는 영역이 지면에 끊김 없이 이어진다.
                return lens.xy + rotated * sampleScale * lens.zw;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord / _RecallSourceScale.xy;
                float2 warped = uv;
                // 렌즈 밖에서는 좌표가 그대로이므로 겹치지 않은 여러 연출을 차례로 적용해도 서로 영향이 없다.
                [loop] for (int index = 0; index < MAX_LENSES; index++)
                {
                    if (index >= (int)_RecallLensCount) break;
                    warped = Refract(warped, _RecallLenses[index], _RecallMotions[index]);
                }
                float2 uvPadding = _BlitTexture_TexelSize.xy * 0.5;
                float2 sampleUv = clamp(warped * _RecallSourceScale.xy, uvPadding, _RecallSourceScale.xy - uvPadding);
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, sampleUv, 0);
            }
            ENDHLSL
        }
    }
}
