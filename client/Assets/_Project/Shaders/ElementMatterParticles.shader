Shader "ElementalLegion/ElementMatterParticles"
{
    Properties
    {
        _BaseMap("원본 플립북",2D)="white"{}
        [Normal] _NormalMap("연기 플립북 노멀",2D)="bump"{}
        [HDR] _BaseColor("저온·그늘 색",Color)=(1,.17,.015,1)
        [HDR] _SecondColor("고온·산란 색",Color)=(1,.86,.36,1)
        _Element("불 1 / 바람 2 / 연기 3 / 광점 7",Float)=1
        _EmissionStrength("발광 강도",Range(0,4))=1.4
        _Density("입자 밀도",Range(0,3))=1.4
        _BodyRealism("본체의 불꽃·먼지·연기 표현",Range(0,1))=0
        _SoftDepth("불투명 표면과 만나는 완충 거리(m)",Range(.01,1))=.24
        [HideInInspector] _BodySheet("Body sheet",Vector)=(1,1,0,0)
        [HideInInspector] _SrcBlend("Src",Float)=5
        [HideInInspector] _DstBlend("Dst",Float)=10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "MapTestTravelDust.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);SAMPLER(sampler_NormalMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor,_SecondColor,_BodySheet,_BaseMap_TexelSize;
                float _Element,_EmissionStrength,_Density,_SoftDepth,_BodyRealism,_DstBlend;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS:POSITION;
                float3 normalOS:NORMAL;
                float4 tangentOS:TANGENT;
                float4 color:COLOR;
                float4 uv:TEXCOORD0;
                float blend:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                float4 uv:TEXCOORD1;
                half4 color:COLOR;
                half3 normal:TEXCOORD2;
                half3 tangent:TEXCOORD3;
                half3 bitangent:TEXCOORD4;
                half2 fogAndBlend:TEXCOORD5;
                half2 travelDust:TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.world=TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS=TransformWorldToHClip(output.world);
                output.uv=input.uv;output.color=input.color;
                VertexNormalInputs frame=GetVertexNormalInputs(input.normalOS,input.tangentOS);
                output.normal=frame.normalWS;output.tangent=frame.tangentWS;output.bitangent=frame.bitangentWS;
                output.fogAndBlend=half2(ComputeFogFactor(output.positionCS.z),input.blend);
                output.travelDust = MapTestDustAtSurface(output.world);
                return output;
            }

            float2 FlowingFrameUV(float2 uv,float2 cellUV,float2 flow)
            {
                float2 inset=_BaseMap_TexelSize.xy*_BodySheet.xy*.5;
                return (floor(uv*_BodySheet.xy)+clamp(cellUV+flow,inset,1-inset))/_BodySheet.xy;
            }

            float4 FlameBody(float density, float coverage, float2 cellUV, half4 particle, bool ember)
            {
                if (ember)
                {
                    float radius = length((cellUV - .5) * float2(2.4, 1.9));
                    float core = 1 - smoothstep(.06, .55, radius);
                    float alpha = (1 - smoothstep(.1, 1, radius)) * _Density;
                    return float4(lerp(_BaseColor.rgb, _SecondColor.rgb, .45 + .55 * core)
                        * _EmissionStrength * (1 + core) * particle.b, alpha);
                }

                // 녹색 채널은 입자가 상승하면서 감소한다. 프레임의 밝은 결이 뿌리에서만 고온에 닿는다.
                float root = smoothstep(.44, .98, particle.g) * (1 - smoothstep(.25, .84, cellUV.y));
                float sheet = sqrt(saturate(density));
                float heat = smoothstep(.22, .98, sheet * (.78 + root * .47));
                float3 flame = lerp(_BaseColor.rgb, _SecondColor.rgb, heat * heat);
                float alpha = coverage * (1 - exp2(-sheet * _Density * 1.35));
                return float4(flame * _EmissionStrength * particle.b * (.60 + .58 * heat), alpha);
            }

            float4 GasBody(float density, float coverage, float2 cellUV, float3 normalTS,
                float lit, float back, float shadow, float2 lightOnSheet, half4 particle)
            {
                float soot = sqrt(saturate(density));
                float relief = dot(normalTS.xy, float2(.65, -.76));
                if (_Element == 2)
                {
                    // 렌더러가 입자의 가로축을 공전 접선에 맞춘다. 엷은 안개와 먼지 결이 같은 호를 따른다.
                    float x = cellUV.x - .5;
                    float arc = cellUV.y - (.39 + .86 * x * x + .043 * relief);
                    float width = .042 + min(fwidth(arc), .14) * .4;
                    float stream = exp2(-abs(arc) / width);
                    float secondary = exp2(-abs(arc - .19 - .16 * x) / (width * .68));
                    float strands = max(stream, secondary * .74);
                    float dust = smoothstep(.035, .31, soot + soot * relief * .16);
                    float taper = 1 - smoothstep(.23, .49, abs(x));
                    float alpha = coverage * saturate(_Density * (soot * .11 + dust * taper * strands * 3.1));
                    float scatter = saturate(.38 + lit * .37 + back * .11 + strands * .30);
                    return float4(lerp(_BaseColor.rgb, _SecondColor.rgb, scatter) * float3(1.12, 1.01, .86)
                        * (.7 + .3 * shadow) * particle.b, alpha);
                }

                // 낱 연기 덩어리에서 빛을 향한 면만 밝힌다. 짙은 중심과 겹치는 층은 숯빛을 유지한다.
                float thickness = soot * _Density * max(.25, 3.55 + relief * 1.45);
                float transmission = exp2(-thickness);
                float facing = dot((cellUV - .5) * 2, lightOnSheet) + dot(normalTS.xy, lightOnSheet) * .50;
                float litLobe = smoothstep(-.24, .41, facing + (lit - .5) * .36);
                float outerLayer = smoothstep(.075, .58, transmission);
                float scatter = litLobe * (.16 + outerLayer * .68) * lerp(.53, 1, shadow);
                scatter += back * back * outerLayer * .07;
                float3 smoke = lerp(_BaseColor.rgb * .53, _SecondColor.rgb, saturate(scatter));
                return float4(smoke * lerp(.58, 1, particle.b), coverage * (1 - transmission));
            }

            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                bool body=_BodySheet.z>.5;
                bool realisticBody = body && _BodyRealism > 0;
                bool ember=body&&_Element==1&&input.color.r>.5;
                float2 uv=input.uv.xy;
                float2 nextUV=input.uv.zw;
                float2 cellUV=body?frac(uv*_BodySheet.xy):uv;
                float4 frame=0;
                if (!ember&&_Element!=7)
                {
                    if (body)
                    {
                        // 프레임 경계 안에서 소용돌이를 흐트러뜨려 옆 칸의 픽셀이 새지 않게 한다.
                        float time=_Time.y*(_Element==2?4.2:2.1)+input.color.b*17;
                        float2 flow=.026*float2(sin(cellUV.y*12+time),cos(cellUV.x*10-time));
                        uv=FlowingFrameUV(uv,cellUV,flow);
                        frame=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                        if (_BodySheet.w>.5)
                        {
                            nextUV=FlowingFrameUV(input.uv.zw,frac(input.uv.zw*_BodySheet.xy),flow);
                            frame=lerp(frame,SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,nextUV),input.fogAndBlend.y);
                        }
                    }
                    else frame=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                }
                float density=max(frame.r,max(frame.g,frame.b));
                float rawDepth=SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                float sceneEye=unity_OrthoParams.w>.5?LinearDepthToEyeDepth(rawDepth):LinearEyeDepth(rawDepth,_ZBufferParams);
                float particleEye=-TransformWorldToView(input.world).z;
                float soft=saturate((sceneEye-particleEye)/max(.01,_SoftDepth));
                float alpha=frame.a*saturate(density*_Density);
                float3 color;
                if (_Element==1 || _Element==7)
                {
                    float heat=saturate(density*1.5);
                    if (ember || _Element==7)
                    {
                        float radius=length((cellUV-.5)*2);
                        alpha=exp(-radius*radius*5)*(1-smoothstep(.7,1,radius))*_Density;
                        heat=saturate(1-radius);
                    }
                    float3 hot=_SecondColor.rgb;
                    if (body)
                    {
                        heat=saturate(heat*lerp(.7,1.2,input.color.g));
                        hot=lerp(float3(.94,.34,.055),hot,heat*heat*.8);
                    }
                    color=lerp(_BaseColor.rgb,hot,heat*heat)*_EmissionStrength;
                    color*=body?input.color.b*(ember?1.25:.84):input.color.rgb;
                    if (realisticBody && _Element == 1)
                    {
                        float4 flame = FlameBody(density, frame.a, cellUV, input.color, ember);
                        color = lerp(color, flame.rgb, _BodyRealism);
                        alpha = lerp(alpha, flame.a, _BodyRealism);
                    }
                    color=MixFogColor(color,half3(0,0,0),input.fogAndBlend.x);
                }
                else
                {
                    float3 normalTS=UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv));
                    if (realisticBody && _BodySheet.w > .5)
                    {
                        float3 nextNormal = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, nextUV));
                        normalTS = lerp(normalTS, nextNormal, input.fogAndBlend.y * _BodyRealism);
                    }
                    float3 normal=normalize(TransformTangentToWorld(normalTS,float3x3(input.tangent,input.bitangent,input.normal)));
                    Light sun=GetMainLight(TransformWorldToShadowCoord(input.world));
                    float lit=saturate(dot(normal,sun.direction)*.5+.5);
                    float back=saturate(dot(GetWorldSpaceNormalizeViewDir(input.world),-sun.direction));
                    if (body)
                    {
                        bool dust=_Element==2;
                        // 광학 두께가 낮은 가장자리에만 빛을 더해 짙은 연기 중심부를 남긴다.
                        float thickness=density*_Density*(dust?1.5:4.8);
                        float relief=dot(normalTS.xy,float2(.65,-.76));
                        if (!dust) thickness=max(0,thickness+relief*sqrt(saturate(thickness))*.75-.085);
                        alpha=frame.a*(1-exp2(-thickness));
                        float selfShadow=exp2(-thickness*(1-lit)*.72);
                        float lightFactor=dust ? .19+lit*lit*.68 : .10+smoothstep(.32,.88,lit+relief*.26)*selfShadow*.8;
                        lightFactor*=lerp(.52,1,sun.shadowAttenuation);
                        lightFactor+=(dust?.17:.26)*back*back*(1-saturate(thickness));
                        color=lerp(_BaseColor.rgb,_SecondColor.rgb,saturate(lightFactor))*lerp(.39,1,input.color.b);
                        if (realisticBody && (dust || _Element == 3))
                        {
                            float2 lightOnSheet = float2(dot(sun.direction, input.tangent), dot(sun.direction, input.bitangent));
                            float4 gas = GasBody(density, frame.a, cellUV, normalTS, lit, back,
                                sun.shadowAttenuation, lightOnSheet, input.color);
                            color = lerp(color, gas.rgb, _BodyRealism);
                            alpha = lerp(alpha, gas.a, _BodyRealism);
                        }
                    }
                    else
                    {
                        float illumination=.3+.7*lit;
                        color=lerp(_BaseColor.rgb,_SecondColor.rgb,illumination)*input.color.rgb+back*back*back*.16;
                    }
                    color=MixFog(color*(.5+sun.color*.5),input.fogAndBlend.x);
                }
                // 가산 발광에는 산란색 대신 투과량만 적용합니다.
                color *= 1.0 - input.travelDust.x;
                color += _DstBlend == 1.0 ? 0.0 : MapTestDustScatter(input.travelDust);
                return half4(color, saturate(alpha * input.color.a * soft));
            }
            ENDHLSL
        }
    }
}
