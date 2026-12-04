Shader "ElementalLegion/ElementMatterParticles"
{
    Properties
    {
        _BaseMap("원본 플립북",2D)="white"{}
        _BaseMap2("연기 뒤 시차 층 플립북(Cloud02)",2D)="white"{}
        _BaseMap3("연기 앞 가닥 층 플립북(WispySmoke03b)",2D)="white"{}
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
            #include "LegionBurstBacklight.hlsl"
            float _LegionElementDetail;
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BaseMap2);TEXTURE2D(_BaseMap3);
            TEXTURE2D(_NormalMap);SAMPLER(sampler_NormalMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor,_SecondColor,_BodySheet,_BaseMap_TexelSize;
                float _Element,_EmissionStrength,_Density,_SoftDepth,_BodyRealism,_DstBlend,_SrcBlend;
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

            // 채널 비율을 지킨 HDR 상한(ElementBodyRealism.hlsl과 같은 식). 불 심지는 광원 계층 6.0을 넘지 않는다.
            float3 ClampHuePreserving(float3 c,float limit)
            {
                float peak=max(c.r,max(c.g,c.b));
                return peak>limit?c*(limit/peak):c;
            }

            // 연기 시차 층(Phase 3): 정점색 R .5 뒤 Cloud02 뭉게 / 1 가운데 WispySmoke03 / 0 앞 WispySmoke03b 가닥.
            // 선형 색 공간에서는 입자 정점색이 sRGB → 선형으로 바뀌어 .5가 약 .21로 들어온다. 경계를 .1/.75로 둬 두 경우 모두 같은 층을 고른다.
            // 한 입자 안에서는 층이 같아 분기가 갈라지지 않는다. 미분은 분기 밖에서 구해 넘긴다.
            float4 SampleSmokeSheet(float2 uv,float layer)
            {
                float2 dx=ddx(uv),dy=ddy(uv);
                [branch] if(layer<.1)return SAMPLE_TEXTURE2D_GRAD(_BaseMap3,sampler_BaseMap,uv,dx,dy);
                [branch] if(layer<.75)return SAMPLE_TEXTURE2D_GRAD(_BaseMap2,sampler_BaseMap,uv,dx,dy);
                return SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,uv,dx,dy);
            }

            float2 FlowingFrameUV(float2 uv,float2 cellUV,float2 flow)
            {
                float2 inset=_BaseMap_TexelSize.xy*_BodySheet.xy*.5;
                return (floor(uv*_BodySheet.xy)+clamp(cellUV+flow,inset,1-inset))/_BodySheet.xy;
            }

            float4 FlameBody(float density, float coverage, float2 cellUV, half4 particle, bool ember, bool soot)
            {
                if (soot)
                {
                    // 심지 아래 연료 그을음 #2A0E05(선형 .023, .0044, .0015): 플립북 밀도 모양으로 빛을 가리는 어두운 층.
                    // 가장자리만 저온 불빛이 약하게 스민다. 미리 곱한 알파 블렌딩이라 알파가 배경을 가린다.
                    float sheet = sqrt(saturate(density));
                    float a = coverage * (1 - exp2(-sheet * _Density * 1.6)) * .85;
                    return float4(float3(.023, .0044, .0015) + _BaseColor.rgb * .06 * sheet * (1 - sheet), a);
                }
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
                // 미리 곱한 알파(가산)에서는 sqrt로 부푼 옅은 바탕이 여러 판에 쌓여 사각 윤곽이 드러난다. 아주 옅은 밀도는 잘라 낸다.
                float alpha = coverage * (1 - exp2(-sheet * _Density * 1.35)) * smoothstep(.02, .10, density);
                return float4(flame * _EmissionStrength * particle.b * (.60 + .58 * heat), alpha);
            }

            struct GasInput
            {
                float3 world;
                float3 viewWS;
                float3x3 tbn;
                float3 sunTS; // 태양 방향을 시트 접선·종접선·법선 기준으로 바꾼 값
                float4 d;     // x 중심, y +u 이웃, z +v 이웃, w 빛 방향 이웃의 밀도(알파)
                float lum;    // 플립북 휘도
            };

            float4 GasBody(GasInput g, float coverage, float2 cellUV, float lit, float back, float shadow, half4 particle)
            {
                // 낱 연기 덩어리: 중성 회색. 짙은 중심은 어두운 회색, 얇은 바깥은 은회색이다.
                float dC = g.d.x;
                float soot = sqrt(saturate(dC));
                float transmission = exp2(-soot * _Density * 3.55);
                float outerLayer = smoothstep(.075, .58, transmission);
                float3 nTS = float3(0, 0, 1);
                float lightDepth = soot * _Density * .55; // 전투 거리: 이웃 샘플 없이 자기 밀도로 근사
                [branch] if (_LegionElementDetail > .01)
                {
                    nTS = normalize(float3(-(g.d.yz - dC) * 6, 1));
                    lightDepth = (g.d.w * .8 + max(0, g.d.w - dC) * 3) * _Density;
                }
                float direct = saturate(dot(nTS, g.sunTS) * .5 + .5);
                // Beer–Powder(Schneider, SIGGRAPH 2015): 빛 쪽 감쇠 × 얇은 곳의 내부 산란 부족.
                float beerPowder = saturate(2 * exp(-lightDepth) * (1 - exp(-2 * (soot * _Density + .15))));
                // Henyey–Greenstein 전방 산란(g=.55). back=1(완전 역광)에서 1이 되도록 정규화한다.
                float cosine = back * 2 - 1;
                float forward = pow(.2025 / max(1.3025 - 1.1 * cosine, .05), 1.5);
                float scatter = smoothstep(.25, .9, direct) * beerPowder * lerp(.6, 1, shadow) * .7 + outerLayer * .55;
                float3 smoke = lerp(_BaseColor.rgb, _SecondColor.rgb, saturate(scatter));
                smoke += _SecondColor.rgb * forward * outerLayer * .6 * lerp(.5, 1, shadow);
                // 은빛 테두리: 덮임이 옅어지는 외곽 띠를 밝혀 전투 거리에서도 뭉게구름 윤곽이 뜬다.
                float rim = smoothstep(.02, .2, coverage) * (1 - smoothstep(.22, .65, coverage));
                smoke += _SecondColor.rgb * rim * (.45 + .55 * forward);
                float2 q = (cellUV - .5) * 2;
                float3 radialWS = normalize(g.tbn[2] * .6 + g.tbn[0] * q.x + g.tbn[1] * q.y);
                // 역광 은테는 저채도 회백으로만 은은하게(Phase 3): 시안 역광의 채도를 75% 빼고 세기를 낮춘다. 발광은 0이다.
                float3 backlight = LegionBurstBacklight(g.world, radialWS, g.viewWS);
                backlight = lerp(dot(backlight, float3(.2126, .7152, .0722)).xxx, backlight, .25);
                smoke += backlight * max(outerLayer, rim) * .6;
                smoke *= lerp(.75, 1, particle.b) * lerp(.85, 1.12, g.lum);
                return float4(smoke, coverage * (1 - transmission));
            }

            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                bool body=_BodySheet.z>.5;
                bool realisticBody = body && _BodyRealism > 0;
                bool ember=body&&_Element==1&&input.color.r>.75;
                bool soot=body&&_Element==1&&input.color.r>.1&&input.color.r<=.75;
                // 불 본체만 미리 곱한 알파(One, OneMinusSrcAlpha)를 쓴다: 불꽃은 가산, 그을음은 배경을 가린다.
                bool premultiplied=_SrcBlend==1.0;
                float occlusion=0;
                float smokeLayer=body&&_Element==3&&_BodyRealism>0?input.color.r:1;
                float2 uv=input.uv.xy;
                float2 nextUV=input.uv.zw;
                float2 cellUV=body?frac(uv*_BodySheet.xy):uv;
                float4 frame=0;
                float2 flow=0;
                float cur=0;
                if (!ember&&_Element!=7)
                {
                    if (body)
                    {
                        // 프레임 경계 안에서 소용돌이를 흐트러뜨려 옆 칸의 픽셀이 새지 않게 한다.
                        float time=_Time.y*2.1+input.color.b*17;
                        flow=.026*float2(sin(cellUV.y*12+time),cos(cellUV.x*10-time));
                        uv=FlowingFrameUV(uv,cellUV,flow);
                        frame=SampleSmokeSheet(uv,smokeLayer);
                        cur=frame.a;
                        if (_BodySheet.w>.5)
                        {
                            nextUV=FlowingFrameUV(input.uv.zw,frac(input.uv.zw*_BodySheet.xy),flow);
                            frame=lerp(frame,SampleSmokeSheet(nextUV,smokeLayer),input.fogAndBlend.y);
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
                        float4 flame = FlameBody(density, frame.a, cellUV, input.color, ember, soot);
                        color = lerp(color, flame.rgb, _BodyRealism);
                        alpha = lerp(alpha, flame.a, _BodyRealism);
                        // 불꽃 판은 아주 얇게만 가리고(밀도감), 불씨는 순수 가산이다.
                        occlusion = soot ? 1 : ember ? 0 : .30;
                        color = ClampHuePreserving(color, 6.0);
                    }
                    color=MixFogColor(color,half3(0,0,0),input.fogAndBlend.x);
                }
                else
                {
                    bool gasSheet=realisticBody&&_Element==3; // 8x8 플립북은 5x5 노멀 맵과 맞지 않아 밀도 기울기를 쓴다
                    float3 normalTS=gasSheet?float3(0,0,1):UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv));
                    if (realisticBody && !gasSheet && _BodySheet.w > .5)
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
                        if (realisticBody && _Element == 3)
                        {
                            GasInput gi;
                            gi.world = input.world;
                            gi.viewWS = GetWorldSpaceNormalizeViewDir(input.world);
                            gi.tbn = float3x3(normalize(input.tangent), normalize(input.bitangent), normalize(input.normal));
                            gi.sunTS = float3(dot(sun.direction, gi.tbn[0]), dot(sun.direction, gi.tbn[1]), dot(sun.direction, gi.tbn[2]));
                            gi.lum = frame.r;
                            gi.d = cur;
                            [branch] if (_LegionElementDetail > .01)
                            {
                                gi.d.y = SampleSmokeSheet(FlowingFrameUV(input.uv.xy, cellUV, flow + float2(.04, 0)), smokeLayer).a;
                                gi.d.z = SampleSmokeSheet(FlowingFrameUV(input.uv.xy, cellUV, flow + float2(0, .04)), smokeLayer).a;
                                gi.d.w = SampleSmokeSheet(FlowingFrameUV(input.uv.xy, cellUV, flow + gi.sunTS.xy * .1), smokeLayer).a;
                            }
                            float4 gas = GasBody(gi, frame.a, cellUV, lit, back, sun.shadowAttenuation, input.color);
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
                color += _DstBlend == 1.0 || premultiplied ? 0.0 : MapTestDustScatter(input.travelDust);
                float coverage = saturate(alpha * input.color.a * soft);
                if (premultiplied) return half4(color * coverage, coverage * occlusion);
                return half4(color, coverage);
            }
            ENDHLSL
        }
    }
}
