Shader "ElementalLegion/Battlefield"
{
    Properties
    {
        _BaseColor("현무암 바탕색", Color) = (.105,.125,.15,1)
        _BaseMap("기존 암석 색상", 2D) = "white" {}
        [Normal] _NormalMap("기존 암석 노멀", 2D) = "bump" {}
        _RoughnessMap("기존 암석 거칠기", 2D) = "white" {}
        _TextureScale("미터당 표면 반복", Range(.02,2)) = .025
        _NormalStrength("표면 요철", Range(0,2)) = 1.4
        _DrySmoothness("마른 암석 매끈함", Range(0,1)) = .3
        _WetSmoothness("젖은 암석 매끈함", Range(0,1)) = .68
        _WetCoverage("물기 영역 비율", Range(0,1)) = .12
        _VeinColor("광맥의 약한 반사색", Color) = (.12,.15,.17,1)
        _VeinStrength("광맥 농도", Range(0,1)) = .08
        _VolcanicCracks("굳은 용암 균열", Range(0,1)) = 0
        [ToggleUI] _VolcanicSurface("화산재와 식은 현무암 표면", Float) = 0
        _SurfaceTextureScale("화산 지면의 미터당 질감 반복", Range(.08,1.5)) = .42
        _AshCoverage("화산재가 덮인 면의 비중", Range(0,1)) = .66
        _AshColor("화산재 색", Color) = (.25,.224,.205,1)
        [NoScaleOffset] _VolcanicEmissionMap("현무암 잔열 마스크", 2D) = "black" {}
        [NoScaleOffset] _CooledMap("굳은 용암 주름 색상", 2D) = "gray" {}
        _CooledColor("굳은 용암층 색", Color) = (.215,.192,.175,1)
        _CooledGloss("굳은 용암층의 매끈함", Range(0,1)) = .34
        _EmberIntensity("짧은 균열에 남은 잔열", Range(0,8)) = .48
        _BasaltPlateScale("미터당 응고판의 수", Range(.08,.5)) = .19
        _BasaltPlateColor("큰 응고판의 차콜색", Color) = (.22,.235,.25,1)
        _BasaltDetailStrength("원본 표면의 미세한 결", Range(0,1)) = .18
        _BasaltHeatWidth("적열 틈의 최대 폭(m)", Range(.03,.4)) = .19
        _BasaltFissureSpacing("독립 균열을 배치할 간격(m)", Range(12,64)) = 24
        _VolcanicShoreHeat("물가에 비치는 용암빛", Range(0,2)) = 0
        _Triplanar("가파른 암반의 세 방향 텍스처", Range(0,1)) = 0
        _ReflectionCube("기존 HDR 반사 환경", Cube) = "" {}
        _ReflectionStrength("물기에 비친 환경 반사", Range(0,1)) = .7
        _AmbientFill("어두운 면을 읽는 보조광", Range(0,.5)) = .045
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);
        TEXTURE2D(_VolcanicEmissionMap); SAMPLER(sampler_VolcanicEmissionMap);
        TEXTURE2D(_CooledMap); SAMPLER(sampler_CooledMap);
        TEXTURECUBE(_ReflectionCube); SAMPLER(sampler_ReflectionCube);
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _VeinColor, _AshColor, _CooledColor, _BasaltPlateColor;
            float4 _BaseMap_ST, _BaseMap_TexelSize;
            float _TextureScale, _NormalStrength, _DrySmoothness, _WetSmoothness;
            float _WetCoverage, _VeinStrength, _ReflectionStrength, _AmbientFill;
            float _VolcanicCracks, _VolcanicShoreHeat, _Triplanar;
            float _VolcanicSurface, _SurfaceTextureScale, _AshCoverage, _CooledGloss, _EmberIntensity;
            float _BasaltPlateScale, _BasaltDetailStrength, _BasaltHeatWidth;
            float _BasaltFissureSpacing;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 shore : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 world : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half4 tangent : TEXCOORD2;
            half fog : TEXCOORD3;
            float2 shore : TEXCOORD4;
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output;
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.world = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.world);
            output.normal = TransformObjectToWorldNormal(input.normalOS);
            output.tangent = half4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
            output.fog = ComputeFogFactor(output.positionCS.z);
            output.shore = input.shore;
            return output;
        }
        float2 Hash(float2 p)
        {
            return frac(sin(float2(dot(p,float2(127.1,311.7)),dot(p,float2(269.5,183.3)))) * 43758.5453);
        }
        float Noise(float2 p)
        {
            float2 cell=floor(p), f=frac(p);
            f=f*f*(3-2*f);
            return lerp(lerp(Hash(cell).x,Hash(cell+float2(1,0)).x,f.x),
                        lerp(Hash(cell+float2(0,1)).x,Hash(cell+1).x,f.x),f.y);
        }
        float3 ProjectionWeights(float3 normal)
        {
            float3 weights=abs(normal);
            weights*=weights;
            weights*=weights;
            return weights/(weights.x+weights.y+weights.z);
        }
        half3 TriplanarNormal(float3 p, half3 normal, float3 weights)
        {
            half2 x=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.zy),_NormalStrength).xy;
            half2 y=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.xz),_NormalStrength).xy;
            half2 z=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.xy),_NormalStrength).xy;
            // 세 투영에서 얻은 요철 방향을 월드 축으로 돌려 실제 메시 노멀에 더한다.
            half3 bump=weights.x*half3(0,x.y,x.x)+weights.y*half3(y.x,0,y.y)+weights.z*half3(z.x,z.y,0);
            return normalize(normal+bump-normal*dot(normal,bump));
        }
        half3 ReadBasaltTile(float2 uv, float2 cell)
        {
            float2 seed=Hash(cell+float2(29,73));
            float angle=seed.x*6.283185307;
            float2 axis=float2(cos(angle),sin(angle));
            float2 side=float2(-axis.y,axis.x);
            float2 center=float2(cell.x+cell.y*.5,cell.y*.866025404);
            float2 local=uv-center;
            // 각 격자점의 주변만 원본 중앙에서 읽어 이미지 가장자리의 반복을 피한다.
            float2 coordinate=float2(dot(local,axis),dot(local,side))*.18+.5+(seed-.5)*.40;
            float2 deltaX=ddx(uv)*.18, deltaY=ddy(uv)*.18;
            float2 gradientX=float2(dot(deltaX,axis),dot(deltaX,side));
            float2 gradientY=float2(dot(deltaY,axis),dot(deltaY,side));
            return SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,coordinate,gradientX,gradientY).rgb;
        }
        void ReadBasaltPlate(float2 position, out float edge, out float tone)
        {
            float2 axis=float2(.891,.454), side=float2(-.454,.891);
            float2 plate=float2(dot(position,axis)*.83,dot(position,side)*1.14)*_BasaltPlateScale;
            plate+=(float2(Noise(position*.11+17),Noise(position*.11+83))-.5)*.055;
            float2 cell=floor(plate), local=frac(plate);
            float nearestSq=9, secondSq=9;
            float2 nearest=0, second=0;
            tone=.5;
            [unroll] for (int z=-1;z<=1;z++)
            {
                [unroll] for (int x=-1;x<=1;x++)
                {
                    float2 offset=float2(x,z);
                    float2 seed=Hash(cell+offset);
                    float2 delta=offset+.16+seed*.68-local;
                    float distanceSq=dot(delta,delta);
                    if (distanceSq<nearestSq)
                    {
                        second=nearest;
                        secondSq=nearestSq;
                        nearest=delta;
                        nearestSq=distanceSq;
                        tone=seed.x;
                    }
                    else if (distanceSq<secondSq)
                    {
                        second=delta;
                        secondSq=distanceSq;
                    }
                }
            }
            edge=max(0,(secondSq-nearestSq)*.5*rsqrt(max(dot(second-nearest,second-nearest),1e-6))/_BasaltPlateScale);
        }
        float BasaltExposure(float2 position)
        {
            float2 patch=float2(dot(position,float2(.92,.39))*.047,dot(position,float2(-.39,.92))*.019);
            return smoothstep(.36,.65,Noise(patch+float2(91,27)));
        }
        float BasaltSegmentDistance(float2 position, float2 a, float2 b, out float along)
        {
            float2 axis=b-a;
            along=saturate(dot(position-a,axis)/max(dot(axis,axis),1e-5));
            return length(position-a-axis*along);
        }
        void ReadBasaltFissure(float2 position, out float distance, out float variation)
        {
            float spacing=max(12,_BasaltFissureSpacing);
            float2 cell=floor(position/spacing);
            distance=spacing*3;
            variation=0;
            // 각 구역에 서로 다른 방향과 길이의 곡선을 두고, 가까운 곡선과 국소 갈래까지 거리를 구한다.
            [unroll] for (int z=-1;z<=1;z++)
            {
                [unroll] for (int x=-1;x<=1;x++)
                {
                    float2 key=cell+float2(x,z);
                    float2 seed=Hash(key+float2(41,113));
                    if (seed.x>.88) continue;
                    float2 other=Hash(key+float2(79,23));
                    float2 center=(key+.25+other*.5)*spacing;
                    // 본선·갈래와 발광 여유 폭까지 포함한 범위 밖에서는 선분 거리를 계산하지 않는다.
                    if (any(abs(position-center)>spacing*.72)) continue;
                    float angle=seed.y*6.283185307;
                    float2 axis=float2(cos(angle),sin(angle)), side=float2(-axis.y,axis.x);
                    float halfLength=spacing*lerp(.27,.44,seed.x);
                    float2 start=center-axis*halfLength;
                    float2 control=center+side*((other.x-.5)*spacing*.60);
                    float2 end=center+axis*halfLength+side*((other.y-.5)*spacing*.16);
                    float2 previous=start;
                    [unroll] for (int part=1;part<=6;part++)
                    {
                        float t=part/6.0;
                        float2 current=(1-t)*(1-t)*start+2*(1-t)*t*control+t*t*end;
                        float segmentAlong;
                        float segmentDistance=BasaltSegmentDistance(position,previous,current,segmentAlong);
                        if (segmentDistance<distance)
                        {
                            distance=segmentDistance;
                            variation=(part-1+segmentAlong)/6.0+other.x*19;
                        }
                        previous=current;
                    }
                    if (other.y>.37)
                    {
                        float branchT=.37+other.x*.26;
                        float2 fork=(1-branchT)*(1-branchT)*start+2*(1-branchT)*branchT*control+branchT*branchT*end;
                        float2 tip=fork+axis*(spacing*.12)+side*((other.y>.67 ? 1 : -1)*spacing*.17);
                        float branchAlong;
                        float branchDistance=BasaltSegmentDistance(position,fork,tip,branchAlong);
                        if (branchDistance<distance)
                        {
                            distance=branchDistance;
                            variation=branchAlong*.43+other.x*19;
                        }
                    }
                }
            }
        }
        half3 BasaltPlateNormal(float2 position, float edge, half3 baseNormal, half3 sourceNormal)
        {
            float exposure=BasaltExposure(position);
            float relief=smoothstep(.015,.24,edge)*.026*exposure;
            float2 dx=ddx(position), dy=ddy(position);
            float determinant=dx.x*dy.y-dx.y*dy.x;
            float2 slope=0;
            if (abs(determinant)>1e-8)
                slope=float2(ddx(relief)*dy.y-ddy(relief)*dx.y,ddy(relief)*dx.x-ddx(relief)*dy.x)/determinant;
            return normalize(lerp(baseNormal,sourceNormal,min(.65,_BasaltDetailStrength*2.5))+
                half3(-slope.x,0,-slope.y)*_NormalStrength*.65);
        }
        void ReadBasaltSurface(float2 position, half3 baseNormal, out half3 color, out half3 normal)
        {
            // 삼각 격자마다 원본의 위치와 방향을 바꾸고 같은 가중치로 색과 노멀을 혼합한다.
            float2 uv=position*_SurfaceTextureScale*4.5;
            float2 grid=float2(uv.x-uv.y*.577350269,uv.y*1.154700538);
            float2 cell=floor(grid), local=frac(grid);
            float2 a, b, c;
            float3 weight;
            if (local.x+local.y < 1)
            {
                a=cell; b=cell+float2(1,0); c=cell+float2(0,1);
                weight=float3(1-local.x-local.y,local.x,local.y);
            }
            else
            {
                a=cell+1; b=cell+float2(0,1); c=cell+float2(1,0);
                weight=float3(local.x+local.y-1,1-local.x,1-local.y);
            }
            weight*=weight;
            weight/=max(dot(weight,float3(1,1,1)),.0001);
            half3 colorA=ReadBasaltTile(uv,a);
            half3 colorB=ReadBasaltTile(uv,b);
            half3 colorC=ReadBasaltTile(uv,c);
            // 암석의 밝은 면을 조금 먼저 드러내어 혼합 경계에서 파쇄된 결을 보존한다.
            float3 height=float3(dot(colorA,half3(.05,.45,.5)),dot(colorB,half3(.05,.45,.5)),dot(colorC,half3(.05,.45,.5)));
            weight*=.7+height*2;
            weight/=max(dot(weight,float3(1,1,1)),.0001);
            color=colorA*weight.x+colorB*weight.y+colorC*weight.z;
            // 최종 혼합 표면의 미분을 월드 XZ로 변환하여 색상과 요철이 다른 위치에 생기지 않게 한다.
            float2 dx=ddx(position), dy=ddy(position);
            float determinant=dx.x*dy.y-dx.y*dy.x;
            float relief=dot(color,half3(.05,.45,.5));
            float2 slope=0;
            if (abs(determinant)>1e-8)
                slope=float2(ddx(relief)*dy.y-ddy(relief)*dx.y,ddy(relief)*dx.x-ddx(relief)*dy.x)/determinant;
            slope=clamp(slope*_NormalStrength*.45,-1.2,1.2);
            normal=normalize(baseNormal+half3(-slope.x,0,-slope.y));
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p=input.world.xz;
                float broad=Noise(p*.075+float2(17,39));
                float2 warp=float2(Noise(p*.19),Noise(p*.19+53))-.5;
                float wetNoise=Noise(p*.37+warp*1.5+float2(51,27));
                float wet=smoothstep(1-_WetCoverage-.14,1-_WetCoverage+.14,wetNoise);
                // 젖은 영역은 반사와 거칠기만 바꾸며 평면 위에 별도 투명 메시를 겹치지 않는다.
                // 표면을 확대해도 무늬가 심하게 휘지 않도록 월드 좌표 기준으로 왜곡을 제한한다.
                float textureScale=_VolcanicSurface > 0 ? _SurfaceTextureScale : _TextureScale;
                float2 uv=p*textureScale+warp*min(.17,textureScale*.81);
                half3 n=normalize(input.normal);
                half3 detail;
                half rough;
                [branch] if (_Triplanar > 0)
                {
                    float3 rock=input.world*_TextureScale;
                    float3 weights=ProjectionWeights(n);
                    half3 x=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,rock.zy).rgb;
                    half3 y=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,rock.xz).rgb;
                    half3 z=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,rock.xy).rgb;
                    detail=weights.x*x+weights.y*y+weights.z*z;
                    half3 roughness=half3(SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,rock.zy).r,
                                          SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,rock.xz).r,
                                          SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,rock.xy).r);
                    rough=dot(weights,roughness);
                    n=TriplanarNormal(rock,n,weights);
                }
                else if (_VolcanicSurface > 0)
                {
                    // 한 원본의 동일한 무늬에서 색·표면 기울기·거칠기·잔열을 함께 구한다.
                    uv=p*_SurfaceTextureScale;
                    half3 surfaceNormal;
                    ReadBasaltSurface(p,n,detail,surfaceNormal);
                    n=surfaceNormal;
                    rough=lerp(.89,.62,saturate(dot(detail,half3(.22,.7,.08))*3.6));
                }
                else if (_VolcanicCracks > 0)
                {
                    float2 axisA=float2(.8,.6), axisB=float2(-.384,.923);
                    float2 sideA=float2(-axisA.y,axisA.x), sideB=float2(-axisB.y,axisB.x);
                    float2 uvA=float2(dot(uv,axisA),dot(uv,sideA))*.79+warp*.24+float2(17.21,4.62);
                    float2 uvB=float2(dot(uv,axisB),dot(uv,sideB))*1.29-warp*.29+float2(8.72,35.64);
                    float blend=smoothstep(.19,.81,Noise(p*.107+warp*.55+float2(34,16)));
                    detail=lerp(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uvA).rgb,SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uvB).rgb,blend);
                    rough=lerp(SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,uvA).r,SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,uvB).r,blend);
                    half normalStrength=_NormalStrength*lerp(.78,.13,wet);
                    half2 bumpA=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uvA),normalStrength).xy;
                    half2 bumpB=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uvB),normalStrength).xy;
                    half2 bump=lerp(axisA*bumpA.x+sideA*bumpA.y,axisB*bumpB.x+sideB*bumpB.y,blend);
                    n=normalize(n+half3(bump.x,0,bump.y));
                }
                else
                {
                    detail=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                    half3 secondDetail=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv.yx*.713+float2(8,3)).rgb;
                    detail=lerp(detail,secondDetail,.16);
                    half3 normalTS=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv),_NormalStrength*lerp(1,.13,wet));
                    half3 tangent=normalize(input.tangent.xyz);
                    half3 bitangent=cross(n,tangent)*input.tangent.w;
                    n=normalize(tangent*normalTS.x+bitangent*normalTS.y+n*normalTS.z);
                    rough=SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,uv).r;
                }
                half grain=dot(detail,half3(.22,.7,.08));
                float fissure=0, crack=0;
                half3 albedo;
                half3 cooledCrackColor=0;
                half smoothness=lerp(_DrySmoothness*(1-rough*.45),_WetSmoothness,wet);
                [branch] if (_VolcanicSurface > 0)
                {
                    float plateEdge, plateTone;
                    ReadBasaltPlate(p,plateEdge,plateTone);
                    float ashPatch=smoothstep(.42,.76,broad)*_AshCoverage;
                    float exposure=BasaltExposure(p);
                    float fracture=smoothstep(.01,.17,plateEdge);
                    half grainTone=saturate(sqrt(max(0,dot(detail,half3(.22,.7,.08))))*3.0);
                    half3 surface=_BasaltPlateColor.rgb*_BaseColor.rgb*lerp(.975,1.025,plateTone);
                    surface*=lerp(.42,1.48,grainTone)*lerp(.84,1.12,broad);
                    surface*=lerp(1,lerp(.74,1,fracture),exposure*.65);
                    float edgeLip=smoothstep(.015,.11,plateEdge)*(1-smoothstep(.11,.27,plateEdge));
                    surface*=1+edgeLip*.035*exposure;
                    half3 dust=dot(surface,half3(.22,.7,.08))*_AshColor.rgb;
                    albedo=lerp(surface,dust,ashPatch);
                    n=BasaltPlateNormal(p,plateEdge,normalize(input.normal),n);
                    n=normalize(lerp(n,input.normal,ashPatch*.2));
                    smoothness=lerp(lerp(.17,.29,plateTone),.07,ashPatch);
                    wet=0;
                    // 응고판 경계와 독립적인 균열을 만들고 검은 껍질이 덮인 구간에서 적열을 끊는다.
                    float pockets=Noise(p*.24+float2(21,57))*.68+Noise(p*.73+17)*.32;
                    float crust=Noise(p*.48+float2(63,91));
                    float fissureDistance, fissureVariation;
                    float2 fractureWarp=float2(Noise(p*.62+37),Noise(p*.71+95))-.5;
                    ReadBasaltFissure(p+fractureWarp*1.65+(crust-.5)*float2(1.2,-.9),fissureDistance,fissureVariation);
                    float widthVariation=Noise(float2(fissureVariation*4,71));
                    float exposed=smoothstep(.22,.57,pockets)*(1-smoothstep(.58,.81,crust))*lerp(.52,1,exposure);
                    float width=lerp(.025,_BasaltHeatWidth*2.2,widthVariation*widthVariation)*lerp(.35,1.6,pockets);
                    float pixel=clamp(fwidth(fissureDistance),.012,.12);
                    float fissureShape=1-smoothstep(max(0,width-pixel*.5),width+pixel*.5,fissureDistance);
                    float flake=Noise(p*2.4+float2(17,39))*.62+crust*.38;
                    float heat=fissureShape*exposed*smoothstep(.27,.54,pockets+grainTone*.12)*smoothstep(.22,.61,flake);
                    float core=(1-smoothstep(0,width*.58+pixel*.3,fissureDistance))*heat;
                    float charred=1-smoothstep(width,width+.45+pockets*.25,fissureDistance);
                    albedo*=1-charred*(.24+.22*grainTone);
                    half3 emission=lerp(half3(.19,.013,.001),half3(.92,.21,.008),core)*heat+
                        SAMPLE_TEXTURE2D(_VolcanicEmissionMap,sampler_VolcanicEmissionMap,uv).rgb;
                    cooledCrackColor=emission*_EmberIntensity;
                }
                else
                {
                    fissure=Noise(p*1.83+warp*3);
                    crack=pow(saturate(1-abs(fissure-.48)*60),2)*smoothstep(.38,.65,broad)*smoothstep(.2,.48,grain);
                    float vein=crack*smoothstep(.4,.7,wetNoise);
                    albedo=_BaseColor.rgb*(.48+grain*2.4)*lerp(.68,1.15,broad);
                    albedo*=lerp(1,.72,crack)*lerp(1,.92,wet);
                    albedo=lerp(albedo,_VeinColor.rgb,vein*_VeinStrength*(1-wet));
                }
                [branch] if (_VolcanicSurface <= 0 && _VolcanicCracks > 0)
                {
                    float2 plate=p*float2(.135,.112)+warp*.43+(fissure-.5)*float2(.054,.067);
                    float2 cell=floor(plate);
                    float2 local=frac(plate);
                    float2 nearest=0, second=0;
                    float nearestSq=9, secondSq=9;
                    float plateTone=.5;
                    [unroll] for (int z=-1;z<=1;z++)
                    {
                        [unroll] for (int x=-1;x<=1;x++)
                        {
                            float2 offset=float2(x,z);
                            float2 seed=Hash(cell+offset);
                            float2 delta=offset+.24+seed*.52-local;
                            float distanceSq=dot(delta,delta);
                            if (distanceSq < nearestSq)
                            {
                                second=nearest;
                                secondSq=nearestSq;
                                nearest=delta;
                                nearestSq=distanceSq;
                                plateTone=frac(seed.x+seed.y*.618);
                            }
                            else if (distanceSq < secondSq)
                            {
                                second=delta;
                                secondSq=distanceSq;
                            }
                        }
                    }
                    // 두 점의 중간선까지 거리로 폭을 재며 일부 구간만 적갈색으로 남긴다.
                    float split=(secondSq-nearestSq)*(.5*rsqrt(dot(second-nearest,second-nearest)));
                    float pixel=clamp(fwidth(split),.003,.016);
                    float breakup=Noise(p*.32+float2(83,29));
                    float scatter=lerp(.64,1.15,Noise(p*.89+float2(52,61)));
                    float patches=smoothstep(.52,.85,breakup*scatter);
                    float lip=(1-smoothstep(.004,.029+breakup*.020,split))*smoothstep(.24,.66,breakup);
                    float fissureLine=(1-smoothstep(pixel*.35,.004+pixel,split))*patches;
                    float slabTone=lerp(.88,1.17,plateTone)*lerp(.94,1.11,broad);
                    albedo*=lerp(1,slabTone*(1-lip*.46),_VolcanicCracks);
                    cooledCrackColor=half3(.128,.027,.004)*fissureLine*_VolcanicCracks;
                }
                InputData lighting=(InputData)0;
                lighting.positionWS=input.world;
                lighting.normalWS=n;
                lighting.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.world);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    lighting.shadowCoord=ComputeScreenPos(TransformWorldToHClip(input.world));
                #else
                    lighting.shadowCoord=TransformWorldToShadowCoord(input.world);
                #endif
                lighting.fogCoord=input.fog;
                lighting.vertexLighting=VertexLighting(input.world,n);
                lighting.bakedGI=SampleSH(n)+_AmbientFill;
                lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask=half4(1,1,1,1);
                half occlusion=lerp(1,.8,crack);
                half4 color=UniversalFragmentPBR(lighting,albedo,.08,half3(.04,.04,.04),smoothness,occlusion,half3(0,0,0),1);
                half3 reflected=reflect(-lighting.viewDirectionWS,n);
                half3 environment=SAMPLE_TEXTURECUBE_LOD(_ReflectionCube,sampler_ReflectionCube,reflected,(1-smoothness)*7).rgb;
                half fresnel=.04+.96*pow(1-saturate(dot(n,lighting.viewDirectionWS)),5);
                color.rgb+=environment*_ReflectionStrength*wet*fresnel*occlusion;
                color.rgb+=cooledCrackColor;
                [branch] if (_VolcanicShoreHeat > 0)
                {
                    // 둑 메시의 UV는 물길까지의 거리와 물길 방향을 담는다.
                    float pocket=Noise(float2(p.y*.24,41.2))*.74+Noise(p*.91+44.2)*.26;
                    float glow=smoothstep(.38,.66,pocket);
                    float reach=lerp(1.15,2.90,glow);
                    float heat=1-smoothstep(.05,reach,input.shore.x);
                    float facing=saturate((n.x*input.shore.y+n.y*.34-.17)*1.35);
                    color.rgb+=half3(.52,.131,.031)*(heat*heat*glow*facing*_VolcanicShoreHeat);
                }
                color.rgb=MixFog(color.rgb,input.fog);
                return half4(color.rgb,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half4 Depth(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthNormals
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 DepthNormals(Varyings input) : SV_Target
            {
                float3 normal=normalize(input.normal);
                [branch] if (_Triplanar > 0)
                    normal=TriplanarNormal(input.world*_TextureScale,normal,ProjectionWeights(normal));
                else if (_VolcanicSurface > 0)
                {
                    half3 surfaceColor, surfaceNormal;
                    ReadBasaltSurface(input.world.xz,normal,surfaceColor,surfaceNormal);
                    float edge, tone;
                    ReadBasaltPlate(input.world.xz,edge,tone);
                    surfaceNormal=BasaltPlateNormal(input.world.xz,edge,normal,surfaceNormal);
                    float ash=smoothstep(.42,.76,Noise(input.world.xz*.075+float2(17,39)))*_AshCoverage;
                    normal=normalize(lerp(surfaceNormal,normal,ash*.2));
                }
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct=PackNormalOctQuadEncode(normal);
                    return half4(PackFloat2To888(saturate(oct*.5+.5)),0);
                #else
                    return half4(normal,0);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world=TransformObjectToWorld(input.positionOS.xyz);
                float3 normal=TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 direction=normalize(_LightPosition-world);
                #else
                    float3 direction=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world,normal,direction)));
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
