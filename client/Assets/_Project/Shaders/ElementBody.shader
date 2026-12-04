Shader "ElementalLegion/ElementBody"
{
    Properties
    {
        _BaseColor("주 물질 색",Color)=(0,0.5,1,1)
        [HDR] _SecondColor("반사·발광 색",Color)=(1,1,1,1)
        _Element("광학 유형",Float)=0
        _BodyRealism("본체 재질 표현 강도",Range(0,1))=0
        [PerRendererData][HideInInspector] _UnitBodyAction("공격·피격·이동 강도, 유닛 위상",Vector)=(0,0,0,0)
        _NoiseTex("기존 흐름 자료",2D)="white"{}
        _SurfaceTex("실제 표면 색",2D)="white"{}
        [Normal] _NormalMap("실제 표면 노멀",2D)="bump"{}
        _RoughnessTex("실제 표면 거칠기",2D)="white"{}
        _EarthSideTex("대지 옆면 흙 단면 색",2D)="grey"{}
        [Normal] _EarthSideNormal("대지 옆면 흙 단면 노멀",2D)="bump"{}
        _SurfaceScale("표면 반복 배율",Range(.2,12))=2
        _SurfaceExposure("암석·이끼 지도 밝기 배율",Range(.5,3))=1
        _SurfaceSaturation("표면 지도의 채도",Range(0,1))=1
        _NormalStrength("표면 노멀 강도",Range(0,2))=.65
        _Roughness("거칠기 배율",Range(.02,1))=.65
        _Metallic("금속성",Range(0,1))=0
        _Absorption("투과 중 색 흡수",Range(0,6))=1.2
        _Transmission("투과율",Range(0,1))=0
        _EmissionStrength("국소 발광 강도",Range(0,4))=.8
        _CoreOpacity("메시 본체 밀도",Range(0,1))=1
        _AmbientFill("표면을 읽을 약한 환경 보조광",Range(0,.8))=.25
        _SurfaceReflection("투명 물질 가장자리 반사",Range(0,1))=.25
        _ReadabilityFill("어두운 몸체의 측면과 윤곽 보조광",Range(0,.4))=.31
        _ReflectionCube("원소 전용 HDR 반사",Cube)=""{}
        _ReflectionStrength("원소 전용 HDR 반사 강도",Range(0,.8))=0
        [HideInInspector] _ReflectionMipCount("반사 mip 수",Float)=8
        [HideInInspector] _OwnershipTint("소유자 색상 우선",Float)=0
        _Flow("흐름 속도",Float)=1
        _DeformationStrength("물질 표면 변형 배율",Range(0,1.5))=1
        [HideInInspector] _GroundContactBand("지면에 닿는 하단과 높이의 역수",Vector)=(0,0,0,0)
        _FoamStrength("물마루 포말 양",Range(0,1))=.45
        _KeyLightGain("공용 원소 키라이트 반응 배율(0이면 키라이트 없음)",Range(0,3))=0
        _Opacity("전체 불투명도",Range(0,1))=.85
        [Enum(Off,0,On,1)] _DepthWrite("고체 표면 깊이 기록",Float)=0
        _Distortion("굴절 왜곡",Range(0,.08))=.018
        _IceBrightness("사실풍 얼음 몸체 밝기(부피 산란)",Range(0,6))=1
        _IceWhiteness("사실풍 얼음 색의 흰 정도",Range(0,1))=0
        _IceLightGain("사실풍 얼음의 주광 반응 배율",Range(0,12))=1
        _IceBurstGlint("사실풍 얼음의 빅뱅 역광 패싯 반짝임 배율",Range(0,4))=1
        _WaterLensDepth("물방울 렌즈 뒤 배경 거리(반지름 배수)",Range(.5,12))=3
        _BacklightAlbedoMix("역광에 원소 색을 섞는 비율",Range(0,1))=0
        _CrystalSigma("결정 파장별 흡수 계수 (RGB, 0이면 주 색에서 계산)",Vector)=(0,0,0,0)
        _LensStrength("중력 렌즈 배경 왜곡 세기(0이면 끔)",Range(0,1.5))=1
        _TriplanarScale("대지 트라이플래너 반복(x 매크로 균열·지층 결, y 근접 마이크로 입자, 1m당)",Vector)=(1.4,5.5,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_DepthWrite]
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
            #include "MapTestTravelDust.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "LavaBounce.hlsl"
            #include "LegionBurstBacklight.hlsl"
            #include "CoreSpill.hlsl"
            // 원소 LOD 디테일(0=전투 거리, 1=근접). ElementalVisuals가 매 프레임 설정한다.
            float _LegionElementDetail;
            // 원소 공용 키라이트(ElementalVisuals가 설정). 방향은 표면에서 광원 쪽 단위 벡터, 색은 세기를 곱한 선형 색이다.
            float4 _LegionElementKeyDir;
            float4 _LegionElementKeyColor;
            // 전역값이 아직 없으면(길이 0) 예전 고정 측광과 같은 왼쪽 위 앞 방향, ElementalVisuals 기본값(약 5200K × 1.1)으로 대신한다.
            float3 ElementKeyDir()
            {
                float lengthSq=dot(_LegionElementKeyDir.xyz,_LegionElementKeyDir.xyz);
                return lengthSq>1e-6?_LegionElementKeyDir.xyz*rsqrt(lengthSq):normalize(float3(-.55,.65,-.5));
            }
            float3 ElementKeyColor()
            {
                return dot(_LegionElementKeyColor.rgb,_LegionElementKeyColor.rgb)>1e-6?_LegionElementKeyColor.rgb:float3(1.1,.853,.679);
            }

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_SurfaceTex); SAMPLER(sampler_SurfaceTex);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_RoughnessTex); SAMPLER(sampler_RoughnessTex);
            TEXTURE2D(_EarthSideTex); SAMPLER(sampler_EarthSideTex);
            TEXTURE2D(_EarthSideNormal); SAMPLER(sampler_EarthSideNormal);
            TEXTURECUBE(_ReflectionCube);SAMPLER(sampler_ReflectionCube);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _SecondColor, _NoiseTex_ST, _SurfaceTex_ST;
                float _Element, _Flow, _Opacity, _Distortion;
                float _SurfaceScale, _NormalStrength, _Roughness, _Metallic;
                float _SurfaceExposure,_SurfaceSaturation;
                float _Absorption, _Transmission, _EmissionStrength, _CoreOpacity;
                float _AmbientFill,_SurfaceReflection,_ReadabilityFill;
                float _ReflectionStrength,_ReflectionMipCount;
                float _OwnershipTint, _BodyRealism;
                float _KeyLightGain;
                float _IceBrightness,_IceWhiteness,_IceLightGain,_IceBurstGlint;
                float _WaterLensDepth;
                float _DeformationStrength,_FoamStrength;
                float4 _GroundContactBand;
                float _BacklightAlbedoMix;
                float4 _CrystalSigma;
                float _LensStrength;
                float4 _TriplanarScale;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(UnitBodyActions)
                UNITY_DEFINE_INSTANCED_PROP(float4, _UnitBodyAction)
                UNITY_DEFINE_INSTANCED_PROP(float4, _UnitBodyLag)   // 바람: xyz 세계 공간 상단 지연(m), w 이동 강도
            UNITY_INSTANCING_BUFFER_END(UnitBodyActions)
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;   // 바람: x=높이 비율, y=층 / 결정: x=높이 비율, y=반경 비율 / 생명: x=굽힘 가중치 / 붕괴: 조각 피벗 xy(×0.5+0.5)
                float2 uv3 : TEXCOORD2;   // 결정: c-축 XZ / 생명: 개화 방향 XZ(×0.5+0.5) / 붕괴: x=피벗 z, y=진폭
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 local : TEXCOORD3;
                float4 detail : TEXCOORD4;
                half4 tangent : TEXCOORD5;
                half fog : TEXCOORD6;
                half3 action : TEXCOORD7;
                float4 droplet : TEXCOORD8;   // 물: 해석적 볼 렌즈 구의 세계 중심(xyz)과 반지름(w)
                float3 crystalAxis : TEXCOORD9;   // 결정: 세계 공간 c-축(기저→끝)
                float3 elementData : TEXCOORD10;  // 바람: (높이, 층, 개체 위상), 결정: (높이 비율, 반경 비율, 0), 번개: (개체 방전 위상, 0, 0)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            // 물방울 FBX(Tools/Art/element_water_drop.py) 주 방울의 최소제곱 구. 스크립트가 출력하는 WATER_SPHERE 값이다.
            static const float3 WaterDropletCenterOS=float3(0,-.0479,0);
            static const float WaterDropletRadiusOS=.3868;
            // Phase 2 우주 원소 메시의 중심 구 반지름(물체 공간 m). 각 Blender 스크립트의 상수와 같다.
            static const float LightPhotosphereRadiusOS=.28;
            static const float DarkCoreRadiusOS=.19;
            static const float GravityHorizonRadiusOS=.1739;   // 그림자 반경 2.598rs × 1.004, rs = .0667m
            static const float GravityBakePitch=1.09066;       // 중력 메시를 구운 카메라 고도 atan2(48, 25) = 62.49°(element_gravity_disk.py)
            // 전투 줌에서 가는 리본·관이 1px 아래로 가늘어져 점으로 끊기지 않게 지키는 최소 화면 반폭(px). 표현값이다.
            static const float LightRibbonMinPixels=.9;
            static const float DarkFilamentMinPixels=1.8;
            // 자기장(rev3): 가는 자력선 관(.025m)이 최소·전투 줌에서 1px 아래로 끊기지 않게 지키는 최소 화면 반경(px)과 기본 자기축 기울기(rad, 32°).
            static const float MagnetTubeMinPixels=.85;
            static const float MagnetAxisTilt=.5585;
            // Phase 3 rev7 바람 바깥 공전 배율(오너: 겉이 더 빠르게). 물체 공간 1.196rad/s(rev6) → 띠 3.11·베일 2.63rad/s.
            // 대기 중 몸체 yaw(spinSpeed 24°/s = .419rad/s)가 반대 방향이라 화면 속 순 회전은 띠 .78 → 2.69, 베일 .78 → 2.21rad/s.
            // 베일이 띠보다 느린 것은 실제 소용돌이의 차등 회전(최대풍 반경 바깥은 바깥일수록 각속도가 작다)이다.
            // 띠·베일 6줄(60° 근사 대칭)이 역회전으로 보이려면 프레임당 30° 이상이어야 해 약 5fps 아래에서만 생긴다.
            static const float WindBandSpin=2.6;
            static const float WindVeilSpin=2.2;
            // 무중력 물방울의 표면장력 진동(Rayleigh 1879, Lamb 1932): 구면조화 l=2(타원↔구)·l=3(배 모양) 모드의 반지름 변위.
            // 고유진동수 ω_l ∝ sqrt(l(l-1)(l+2)) → ω3/ω2≈1.94, 점성 감쇠 시간 τ_l ∝ 1/((l-1)(2l+1)) → τ3/τ2≈0.36.
            // CPU가 지수로 잦아들게 하는 피격 강도를 세제곱(≈τ2/τ3 제곱)해 l=3 모드가 l=2보다 빨리 감쇠한다.
            float WaterDropletOscillation(float3 d,float t,float3 action)
            {
                float hit=action.y;
                // Phase 3 rev3: 기본 진폭을 약 1.9배(.032 → .062, 슬로싱 .011 → .024)로 키우고 l=3 모드에도 상시 진폭 .012를 줘
                // 방울 외곽 실루엣이 무중력 액체처럼 출렁인다. 합계 ≤ 약 .15m라 아래 .18m 상한 안이다.
                float amp2=.062+.030*hit+.018*action.x+.012*action.z;
                float amp3=.012+.030*hit*hit*hit;
                float w2=t*10.05;   // 약 1.6Hz
                float w3=w2*1.94;
                float y20=1.5*d.y*d.y-.5, y22=d.x*d.x-d.z*d.z;
                float y30=d.y*(2.5*d.y*d.y-1.5), y31=d.x*(5*d.y*d.y-1)*.5;
                // 공중에서 액체가 느리게 넘실거리는 다축 파동. 진동 모드보다 느려 형태가 흐르듯 바뀐다.
                float slosh=sin(dot(d,float3(2.6,1.7,-1.1))+t*2.3)+sin(dot(d,float3(-1.4,2.2,2.5))-t*1.7);
                return amp2*(y20*cos(w2)+.6*y22*sin(w2*.93+1.3))+amp3*(y30*cos(w3+.7)+.7*y31*sin(w3*1.07))+.024*slosh;
            }
            // 번개 방전: 초당 재방전 횟수(_Flow 배율 전)와 잔광 감쇠율. 새 방전은 뿌리에서 끝으로 번진다.
            static const float LightningStrikeRate=6.0;
            static const float LightningAfterglowDecay=4.5;
            static const float LightningLeaderLag=.35;
            // 코로나가 퍼질 자리를 만들려고 가닥 관을 법선 방향으로 부풀리는 두께(물체 공간 m)
            static const float LightningSheathOS=.018;
            // sin 없는 해시(Hoskins). 방전 번호가 커져도(긴 경기 시간) 정밀도가 무너지지 않는다.
            float LightningHash(float n)
            {
                n=frac(n*.1031);
                n*=n+33.33;
                n*=n+n;
                return frac(n);
            }
            float LightningStrikeClock(float unitTime,float along)
            {
                return unitTime*LightningStrikeRate-saturate(along)*LightningLeaderLag;
            }
            // 단위 축 주위의 Rodrigues 회전.
            float3 RotateAxis(float3 v,float3 axis,float sine,float cosine)
            {
                return v*cosine+cross(axis,v)*sine+axis*dot(axis,v)*(1-cosine);
            }
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 p=input.positionOS.xyz;
                // 살아 있는 본체는 w의 유닛 ID 해시를 위상으로 써 이동해도 흐름 속도가 일정하다. 값이 없는 표시는 위치를 쓴다.
                float4 unitAction=UNITY_ACCESS_INSTANCED_PROP(UnitBodyActions,_UnitBodyAction);
                float unitPhase=_BodyRealism>0 && unitAction.w>0?unitAction.w*6.283
                    :dot(TransformObjectToWorld(float3(0,0,0)),float3(.73,.21,.57));
                float phase=unitPhase+input.color.g*6.283;
                float t=_Time.y*_Flow+phase;
                output.action=saturate(unitAction.xyz)*_BodyRealism;
                float3 displacement=0;
                float3 waterTilt=0;
                if(_Element==0)
                {
                    // 해석적 구 중심에서 바깥 방향으로만 밀어 두 겹 물마루도 함께 움직이고 둥근 방울 형태가 유지된다.
                    float3 radial=p-WaterDropletCenterOS;
                    float radius=max(length(radial),1e-4);
                    float3 d=radial/radius;
                    float f=WaterDropletOscillation(d,t,output.action);
                    displacement=d*f;
                    // 변위의 표면 기울기(유한 차분)로 법선을 기울여 진동이 굴절·반사에서도 보인다.
                    float3 tangentA=normalize(cross(d,abs(d.y)<.99?float3(0,1,0):float3(1,0,0)));
                    float3 tangentB=cross(d,tangentA);
                    float fa=WaterDropletOscillation(normalize(d+tangentA*.05),t,output.action);
                    float fb=WaterDropletOscillation(normalize(d+tangentB*.05),t,output.action);
                    waterTilt=((fa-f)*tangentA+(fb-f)*tangentB)/(.05*max(radius,.2));
                }
                else if(_Element==1)
                    displacement=float3(sin(p.y*7-t*4)*.07,sin(p.y*9-t*5)*.035,cos(p.y*6-t*3)*.04)*saturate(p.y+.75);
                else if(_Element==2 || _Element==3)
                    // 사실풍 바람은 아래의 높이별 요동·회전이 대신한다.
                    displacement=input.normalOS*sin(p.x*8+p.y*7-t*1.7)*.035*(_Element==2?1-_BodyRealism:1);
                else if(_Element==6)
                {
                    float3 tremble=float3(sin(p.y*31+t*23),sin(p.z*27+t*19),cos(p.x*33+t*21))*.016;
                    // 사실풍: 방전마다 새 시드로 3옥타브 프랙탈 변위를 다시 뽑아 경로가 통째로 꺾이고 뛴다.
                    // 공간 연속 함수이고 한 개체의 모든 정점이 같은 방전 번호를 쓰므로 곁가지 뿌리가 주 채널에 붙어 있다.
                    // 중심 전극 근처는 고정된다. 뿌리→끝으로 번지는 밝기 지연은 픽셀 단계만 쓴다.
                    float strand=step(.5,input.color.r);
                    float strike=floor(LightningStrikeClock(_Time.y*_Flow+unitPhase,0));
                    float3 seed=float3(LightningHash(strike),LightningHash(strike+.31),LightningHash(strike+.67))*6.283;
                    float3 path=0;
                    float amplitude=.05,frequency=7;
                    [unroll] for(int octave=0;octave<3;octave++)
                    {
                        path+=amplitude*sin(p.zxy*frequency+seed);
                        seed=seed.yzx*1.618+1.3;
                        amplitude*=.5;frequency*=2.03;
                    }
                    path*=smoothstep(.06,.3,length(p))*strand;
                    displacement=lerp(tremble,path+input.normalOS*LightningSheathOS*strand,_BodyRealism);
                }
                else if(_Element==10 && _BodyRealism>0)
                {
                    float clock=_Time.y*_Flow+unitPhase;
                    if(input.color.r<.4)
                    {
                        // 공허 핵: 1.5% 호흡 + 경계가 연기처럼 일렁이는 법선 방향 잡음(±.012m).
                        float smoke=sin(dot(p,float3(23,17,-19))+clock*1.7)*sin(dot(p,float3(-13,29,11))-clock*1.3);
                        displacement=p*.015*sin(clock*1.1)+input.normalOS*.012*smoke;
                    }
                    else if(input.color.r<.7)
                    {
                        // 필라멘트(Phase 2 3차): 뿌리(핵 표면 반경 .17)는 공허 핵에 고정하고, 바깥 가지는 진행파로 3D 공간에서
                        // 물결치며 휜다(끝 최대 .11m, 진폭 ∝ 바깥 비율^1.35). 위상·진폭을 정점색 G(가닥별 위상) 대신 정지 위치
                        // (핵에서 본 방향·반경)의 연속 함수로 계산한다. 방향마다 위상이 달라 가닥마다 따로 흔들리면서,
                        // 곁가지·이음 가닥이 붙는 지점은 주 가닥과 같은 변위를 받아 떨어져 나가지 않는다.
                        float radius=length(p);
                        float3 d=p/max(radius,1e-4);
                        float outward=saturate((radius-.17)/.43);
                        float wave=outward*5.0-clock*2.1;
                        float3 strand=unitPhase+float3(dot(d,float3(2.9,-1.3,1.7)),dot(d,float3(-1.1,2.6,2.2)),dot(d,float3(1.9,1.5,-2.8)));
                        float3 sway=float3(.060*sin(wave+strand.x)+.028*sin(wave*1.9-clock*.7+strand.y*1.6),
                            .045*sin(wave*1.3+strand.y)+.022*sin(wave*2.6-clock*1.1+strand.z*1.4),
                            .060*sin(wave+strand.z+1.7)+.028*sin(wave*1.7-clock*.9+strand.x*1.8));
                        // 바깥 방향으로 늘었다 줄었다 하는 성분은 줄이고 수직·접선 흔들림을 남긴다.
                        sway-=d*dot(sway,d)*.75;
                        displacement=pow(outward,1.35)*sway*min(1,.11/max(length(sway),1e-4));
                    }
                }
                else if(_Element==12 && _BodyRealism>0 && input.color.r>.5)
                {
                    // 자력선 관(Phase 3 rev2): N→S(τ = UV.x 증가)로 흐르는 알펜 파동 횡진동 + 가닥별 비동기 호흡 팽창.
                    // 장선은 자오면에 있으므로 방위 방향 변위가 장선에 수직인 횡파다. 양 끝(극, 코어 표면)은 sin(πτ)로 고정한다.
                    // 진폭: 횡파 최대 .042 + 호흡 .016 ≈ .055m(아래 .18m 상한 안). 공격 때 바깥(수평 반경)으로 부풀어 오른다.
                    float clock=_Time.y*_Flow+unitPhase;
                    float g=input.color.g;
                    float tau=saturate(input.uv.x);
                    float anchor=sin(3.14159*tau);
                    float2 outward=p.xz/max(length(p.xz),.02);
                    float wave=tau*9.0-clock*5.2+g*6.283;
                    float alfven=(.032+.010*sin(clock*1.3+g*11.0))*sin(wave);
                    float breathe=.016*sin(clock*1.7+g*9.4);
                    displacement=float3(-outward.y,0,outward.x)*alfven*anchor
                        +float3(outward.x,0,outward.y)*(breathe*anchor+.06*output.action.x*length(p.xz))
                        +float3(0,.010*sin(wave*.5+g*4.0)*anchor,0);
                }
                else if(_Element==7 && _BodyRealism>0 && input.color.r>.8 && input.color.r<.9)
                    // 궤도 리본: 공격 때 광구에서 더 바깥으로 풀려 나간다.
                    displacement=p*(.7*output.action.x*saturate(length(p)/LightPhotosphereRadiusOS-1));
                // CPU 표시 반경과 메시 bounds가 예약한 0.18을 넘지 않는다.
                displacement*=_DeformationStrength;
                displacement*=min(1,.18/max(length(displacement),.0001));
                if (_GroundContactBand.y > 0)
                    displacement *= smoothstep(.10, .35, (p.y - _GroundContactBand.x) * _GroundContactBand.y);
                p+=displacement;
                float3 normalOS=input.normalOS;
                if(_Element==0)normalOS=SafeNormalize(normalOS-waterTilt*_DeformationStrength);
                float4 tangentOS=input.tangentOS;
                if(_Element==12)
                {
                    // 자기장(Phase 3 rev3 360° 케이지): 카메라 방향 고정 없이 실제 3D 공간에서 자전·세차한다.
                    // (1) 자기축(물체 y) 둘레 연속 자전 .35rad/s: 자력선 관이 방위 360°에 고르게 있어 돌아도 실루엣이 평면으로 접히지 않는다.
                    // (2) 3D 원추 세차: 수평 회전축 (cos φ, 0, sin φ)이 φ = .7·시계로 돌고 반각 11°(장동 ±4°, 2.3rad/s)만큼 기운다.
                    // (3) 기본 자기축 기울기 32°: N극을 세계 +z(전장 카메라 반대쪽)로 눕혀 62.5° 전장 시점에서 N 극관은 위,
                    //     S 극관은 앞 아래 가장자리에 함께 보인다. 세계 방향 기준이라 유닛 회전·이동 방향과 무관하고,
                    //     카메라를 돌리면(yaw) 케이지의 다른 옆모습이 깊이 가림과 함께 보인다.
                    float sine,cosine;
                    float precessClock=_Time.y*_Flow+unitPhase;
                    sincos(precessClock*.35,sine,cosine);
                    float2x2 spin=float2x2(cosine,-sine,sine,cosine);
                    p.xz=mul(spin,p.xz);normalOS.xz=mul(spin,normalOS.xz);tangentOS.xz=mul(spin,tangentOS.xz);
                    float3 precessAxis=float3(cos(precessClock*.7),0,sin(precessClock*.7));
                    sincos(.19+.07*sin(precessClock*2.3+1.1),sine,cosine);
                    p=RotateAxis(p,precessAxis,sine,cosine);normalOS=RotateAxis(normalOS,precessAxis,sine,cosine);
                    tangentOS.xyz=RotateAxis(tangentOS.xyz,precessAxis,sine,cosine);
                    float3 away=TransformWorldToObjectDir(float3(0,0,1));
                    float3 tiltAxis=SafeNormalize(cross(float3(0,1,0),float3(away.x,0,away.z)));
                    sincos(MagnetAxisTilt,sine,cosine);
                    p=RotateAxis(p,tiltAxis,sine,cosine);normalOS=RotateAxis(normalOS,tiltAxis,sine,cosine);
                    tangentOS.xyz=RotateAxis(tangentOS.xyz,tiltAxis,sine,cosine);
                }
                if(_Element==11)
                {
                    // 중력: 원반 기울기와 렌즈 호는 카메라 쪽(물체 -z)에서 본 모습으로 구웠다.
                    // 물체 y축으로 돌려 -z가 항상 카메라 쪽 수평 방향을 향하게 한다(유닛 회전과 무관).
                    float3 cameraOS=TransformWorldToObject(_WorldSpaceCameraPos);
                    float2 h=cameraOS.xz/max(length(cameraOS.xz),1e-4);
                    if(_Element==11)
                    {
                        // 중력은 고도도 고정한다: 메시는 62.5° 시점으로 구웠으므로 최대 줌(34°)처럼 카메라가 눕으면
                        // 구운 틀(카메라가 -z 쪽)의 x축으로 (실제 고도 - 62.5°)만큼 먼저 돌린 뒤 yaw를 맞춘다.
                        float tiltAngle=atan2(cameraOS.y,max(length(cameraOS.xz),1e-4))-GravityBakePitch;
                        float sine,cosine;sincos(tiltAngle,sine,cosine);
                        float2x2 tilt=float2x2(cosine,-sine,sine,cosine);
                        p.yz=mul(tilt,p.yz);normalOS.yz=mul(tilt,normalOS.yz);tangentOS.yz=mul(tilt,tangentOS.yz);
                    }
                    float2x2 face=float2x2(-h.y,-h.x,h.x,-h.y);   // (x,z) → (-h.y·x - h.x·z, h.x·x - h.y·z)
                    p.xz=mul(face,p.xz);normalOS.xz=mul(face,normalOS.xz);tangentOS.xz=mul(face,tangentOS.xz);
                }
                float3 satellitePivot=0;
                if(_Element==0 && _BodyRealism>0 && input.color.r>.8)
                {
                    // 위성 방울: 피벗(UV2·UV3.x)이 주 방울 주위를 천천히 공전·진동하고, 이동하면 뒤(-z)로 처진다.
                    // 주 방울의 표면장력 진동은 위성에 주지 않는다.
                    p-=displacement;
                    float g=input.color.g;
                    float clock=_Time.y*_Flow+unitPhase;
                    float3 pivot=float3(input.uv2,input.uv3.x)*2-1;
                    float sine,cosine;sincos(clock*.35*(1+.4*g)+g*6.283,sine,cosine);
                    float2x2 orbit=float2x2(cosine,-sine,sine,cosine);
                    float3 moved=pivot;moved.xz=mul(orbit,pivot.xz);
                    // rev3: 주 방울의 l=2 진동(10.05rad/s)에 맞춰 공전 반경이 탄력 있게 숨 쉬고 위아래로 더 크게 떠오른다.
                    moved.xz*=1+.07*cos(clock*10.05+g*2.1);
                    moved.y+=.040*sin(clock*1.7+g*9.1);
                    moved.z-=.07*output.action.z;
                    float3 offset=p-pivot;offset.xz=mul(orbit,offset.xz);
                    // 방울 자체도 표면장력으로 출렁인다(같은 진동수의 탄성 찌그러짐 ±11%).
                    offset*=1+.11*sin(clock*10.05+g*12.7)*float3(1,-1,1);
                    p=moved+offset;normalOS.xz=mul(orbit,normalOS.xz);tangentOS.xz=mul(orbit,tangentOS.xz);
                    satellitePivot=moved;
                }
                if(_Element==2 && _BodyRealism>0)
                {
                    // 회오리 상단만 S자로 미세하게 요동하고 비틀린다. 위상은 유닛 ID라 이동해도 튀지 않는다.
                    float h=saturate(input.uv2.x);
                    float clock=_Time.y*_Flow;
                    float amount=_BodyRealism*_DeformationStrength;
                    float sine,cosine;
                    if(input.uv2.y>.25)
                    {
                        // Phase 3: 끊긴 나선 호마다 축 둘레로 강체 공전한다. UV3.y(호 평균 높이)로 속도를 정해 아래 호는 빠르고
                        // 위 호는 느리다. 한 호 안에서는 속도가 같아 시간이 지나도 호가 비틀려 늘어나지 않는다.
                        // rev7: 띠(층 1)·베일(층 .5)을 바깥 공전 배율만큼 빠르게 돌린다. 코어 깔때기(층 0)는 이 분기 밖이라 그대로다.
                        sincos(lerp(1.4,.55,saturate(input.uv3.y))*(input.uv2.y>.75?WindBandSpin:WindVeilSpin)*clock+unitPhase,sine,cosine);
                        float2x2 orbit=float2x2(cosine,-sine,sine,cosine);
                        p.xz=mul(orbit,p.xz);normalOS.xz=mul(orbit,normalOS.xz);tangentOS.xz=mul(orbit,tangentOS.xz);
                    }
                    sincos(.14*h*sin(clock*1.7+unitPhase-h*2)*amount,sine,cosine);
                    float2x2 twist=float2x2(cosine,-sine,sine,cosine);
                    p.xz=mul(twist,p.xz);normalOS.xz=mul(twist,normalOS.xz);tangentOS.xz=mul(twist,tangentOS.xz);
                    p.xz+=.04*h*h*amount*float2(sin(clock*2.3+unitPhase-h*4),cos(clock*1.9+unitPhase-h*4));
                    // 벽면이 강체처럼 굳지 않게 공기가 숨 쉬듯 일렁인다: 반경 방향 호흡 + 나선 파동(합 ≤ 0.024m).
                    // uv.x는 이음새에서 정수 차이라 나선 파동의 u 주파수는 정수다.
                    float2 outward=p.xz/max(length(p.xz),.05);
                    float wave=.012*sin(h*7-clock*1.9+unitPhase)+.012*sin(6.2831853*input.uv.x*2-clock*2.6+h*5+unitPhase);
                    p.xz+=outward*wave*smoothstep(0,.25,h)*amount;
                }
                // 붕괴·생명은 부위별 강체 회전이라 위치·법선·접선에 같은 회전을 적용한다. 축은 FBX 값 그대로 쓴다.
                if(_Element==9)
                {
                    float clock=_Time.y*_Flow;
                    float amplitude=input.uv3.y;
                    if(input.color.r>.75)
                        p*=1+.04*sin(clock*2.4+unitPhase)*_DeformationStrength;   // 중앙 핵의 고동
                    else if(amplitude>.001)
                    {
                        float3 pivot=float3(input.uv2,input.uv3.x)*2-1;
                        float g=input.color.g;
                        float3 axis=normalize(float3(sin(g*17.3+1),cos(g*29.1),sin(g*11.7+4)));
                        // 주 파쇄암(조각 반경 ≈.34m)은 작게, 부유 파편(≈.06m)은 크게 돌아 총 변위가 0.035m 안에 남는다.
                        float angle=(amplitude>.9?.36:.08*amplitude)*sin(clock*(.9+1.3*g)+g*6.283+unitPhase)*_DeformationStrength;
                        float drift=.009*amplitude*sin(clock*(1.3+g)+g*12.9+unitPhase)*_DeformationStrength;
                        float sine,cosine;sincos(angle,sine,cosine);
                        p=pivot+RotateAxis(p-pivot,axis,sine,cosine)+SafeNormalize(pivot)*drift;
                        normalOS=RotateAxis(normalOS,axis,sine,cosine);
                        tangentOS.xyz=RotateAxis(tangentOS.xyz,axis,sine,cosine);
                    }
                }
                else if(_Element==5 && _BodyRealism>0)
                {
                    // 대지: 바깥 흙부스러기 파편(uv3.y>0)만 자기 피벗을 중심으로 천천히 돌고 뜬다. 흙덩이·알갱이는 고정.
                    // 총 변위 ≤ 약 0.03m(파편 반경 ≈.1m × 회전 .22rad + 부유 .008m). 위상은 유닛 ID라 이동해도 튀지 않는다.
                    float amplitude=input.uv3.y;
                    if(amplitude>.01)
                    {
                        float clock=_Time.y*_Flow;
                        float3 pivot=float3(input.uv2.x,input.uv2.y,input.uv3.x)*2-1;
                        float g=input.color.g;
                        float3 axis=normalize(float3(sin(g*17.3+1),cos(g*29.1),sin(g*11.7+4)));
                        float angle=.22*amplitude*sin(clock*(.55+.7*g)+g*6.283+unitPhase)*_DeformationStrength;
                        float drift=.008*amplitude*sin(clock*(.8+.6*g)+g*12.9+unitPhase)*_DeformationStrength;
                        float sine,cosine;sincos(angle,sine,cosine);
                        p=pivot+RotateAxis(p-pivot,axis,sine,cosine)+float3(0,drift,0);
                        normalOS=RotateAxis(normalOS,axis,sine,cosine);
                        tangentOS.xyz=RotateAxis(tangentOS.xyz,axis,sine,cosine);
                    }
                }
                else if(_Element==13)
                {
                    float2 outward=input.uv3*2-1;
                    float reach=length(outward);
                    float bend=input.uv2.x*_DeformationStrength;
                    // 꽃심 돔은 방향이 0 벡터라 정규화하지 않는다.
                    if(reach>.01 && bend>0)
                    {
                        float3 axis=cross(float3(0,1,0),float3(outward.x,0,outward.y)/reach);
                        // 원점 중심 회전이라 반지름은 늘지 않는다. 공격 때는 꽃잎이 바깥으로 활짝 젖혀졌다 닫힌다(Phase 3: 전투 줌에서도
                        // 읽히도록 최대 .5rad). 잎(COLOR.r < .35)은 그 절반만 따라 연다.
                        float open=.5*output.action.x*(input.color.r<.35?.5:1);
                        float angle=((.045+.015*max(output.action.x,output.action.y))*sin(_Time.y*_Flow*1.9+phase)+open)*bend;
                        float sine,cosine;sincos(angle,sine,cosine);
                        p=RotateAxis(p,axis,sine,cosine)+axis*(.006*bend*sin(_Time.y*_Flow*1.3+phase*2));
                        normalOS=RotateAxis(normalOS,axis,sine,cosine);
                        tangentOS.xyz=RotateAxis(tangentOS.xyz,axis,sine,cosine);
                    }
                }
                // 공전하는 암편과 흔들리는 판에서도 본체의 광맥과 잎맥은 표면에 붙어 있다.
                output.local=lerp(p,input.positionOS.xyz,_BodyRealism);
                output.world=TransformObjectToWorld(p);
                // 하단은 유닛을 바로 따르고 위로 갈수록(h²), 바깥 층일수록 늦게 따라온다. 표시 전용이다.
                if(_Element==2 && _BodyRealism>0)
                    output.world+=UNITY_ACCESS_INSTANCED_PROP(UnitBodyActions,_UnitBodyLag).xyz
                        *(saturate(input.uv2.x)*saturate(input.uv2.x)*(.72+.38*input.uv2.y));
                // 물체 배율: 이동·공격 변형은 축마다 배율이 다르다(이동 중 빛은 가로 X가 줄고 깊이 Z가 는다).
                // 빛(7)·암흑물질(10)·중력(11)은 중심 구 반지름과 화면을 향한 판·리본 크기를 세 축 중 가장 큰 배율로 잡아
                // 이동·공격 중에도 코로나 판이 늘어난 광구 안으로 삼켜지지 않고 늘 광구 바깥·앞쪽에 남는다(2차 반려 수정).
                // 빛은 가장 작은 축 / 가장 큰 축 비율도 넘겨 코로나 안쪽 가장자리를 눌린 광구 윤곽에 맞춘다(사이에 어두운 틈이 없다).
                float objectScale=length(TransformObjectToWorldDir(float3(1,0,0),false));
                float scaleRatio=1;
                if(_Element==7 || _Element==10 || _Element==11)
                {
                    float3 axisScale=float3(objectScale,length(TransformObjectToWorldDir(float3(0,1,0),false)),
                        length(TransformObjectToWorldDir(float3(0,0,1),false)));
                    objectScale=max(axisScale.x,max(axisScale.y,axisScale.z));
                    scaleRatio=min(axisScale.x,min(axisScale.y,axisScale.z))/max(objectScale,1e-5);
                }
                float3 originWS=TransformObjectToWorld(float3(0,0,0));
                if(_Element==10 && _BodyRealism>0 && input.color.r>.4 && input.color.r<.7)
                {
                    // 암흑물질 필라멘트: UV3.y의 관 반경이 화면에서 최소 반폭보다 가늘면 법선 방향으로 부풀린다.
                    // 단면 가장자리는 픽셀 단계가 시선 각으로 녹이므로 부풀려도 연기 띠로 보이고 1px 점으로 끊기지 않는다.
                    float4 centerCS=TransformWorldToHClip(originWS);
                    float pixelsPerMeter=_ScreenParams.y*.5*abs(UNITY_MATRIX_P[1][1])/max(centerCS.w,1e-3);
                    // 최소·전투 줌(디테일 0)에서는 최소 반폭을 1.3배로 넓혀 검은 우주 배경에서 띠가 묻히지 않는다(Phase 2 3차).
                    // 1.65배는 가닥 사이 틈이 메워져 꽉 찬 고리로 뭉쳤다. 밝기·알파 보정(1.65배)은 픽셀 단계가 맡는다.
                    float minimumPixels=DarkFilamentMinPixels*lerp(1.3,1.0,saturate(_LegionElementDetail));
                    output.world+=TransformObjectToWorldDir(normalOS)*max(0,minimumPixels/pixelsPerMeter-input.uv3.y*objectScale);
                }
                if(_Element==12 && _BodyRealism>0 && input.color.r>.5)
                {
                    // 자력선 관: UV3.y의 관 반경이 화면에서 최소 반경보다 가늘면 법선 방향으로 부풀린다(암흑물질 필라멘트와 같은 방식).
                    float4 centerCS=TransformWorldToHClip(originWS);
                    float pixelsPerMeter=_ScreenParams.y*.5*abs(UNITY_MATRIX_P[1][1])/max(centerCS.w,1e-3);
                    output.world+=TransformObjectToWorldDir(normalOS)*max(0,MagnetTubeMinPixels/pixelsPerMeter-input.uv3.y*objectScale);
                }
                bool corona=_Element==7 && input.color.r>.9;
                if(corona)
                    // 빛 코로나 판: 물체 xy 평면의 정사각 판을 화면 평면으로 펼친다(물체 회전과 무관, 광구 앞쪽).
                    output.world=originWS+SafeNormalize(_WorldSpaceCameraPos-originWS)*LightPhotosphereRadiusOS*objectScale
                        +(UNITY_MATRIX_V[0].xyz*input.positionOS.x+UNITY_MATRIX_V[1].xyz*input.positionOS.y)*objectScale;
                else if(_Element==7 && _BodyRealism>0 && input.color.r>.8)
                {
                    // 빛 궤도 리본: 정점 = 중심선 + 법선 × 반폭(UV3.x) × (2·UV.y - 1). 중심선을 되찾아 시선에 수직인 띠로 다시 편다.
                    // 어느 줌·각도에서도 폭이 보이고, 화면 반폭이 최소 픽셀보다 가늘면 넓혀 최소 줌에서도 끊긴 점이 되지 않는다.
                    float across=input.uv.y*2-1;
                    float3 centerWS=TransformObjectToWorld(p-normalOS*across*input.uv3.x);
                    float3 alongWS=SafeNormalize(TransformObjectToWorldDir(tangentOS.xyz,false));
                    float3 sideWS=SafeNormalize(cross(alongWS,SafeNormalize(_WorldSpaceCameraPos-centerWS)));
                    float4 centerCS=TransformWorldToHClip(originWS);
                    float pixelsPerMeter=_ScreenParams.y*.5*abs(UNITY_MATRIX_P[1][1])/max(centerCS.w,1e-3);
                    float minimum=LightRibbonMinPixels/pixelsPerMeter*saturate(input.uv3.x/.004);
                    output.world=centerWS+sideWS*across*max(input.uv3.x*objectScale,minimum);
                }
                output.positionCS=TransformWorldToHClip(output.world);
                output.droplet=0;
                bool satellite=_Element==0 && _BodyRealism>0 && input.color.r>.8;
                if(_Element==0)
                    output.droplet=float4(TransformObjectToWorld(satellite?satellitePivot:WaterDropletCenterOS),
                        (satellite?input.uv3.y:WaterDropletRadiusOS)*objectScale);
                else if(_Element==7)
                    output.droplet=float4(originWS,LightPhotosphereRadiusOS*objectScale);
                else if(_Element==10)
                    output.droplet=float4(originWS,DarkCoreRadiusOS*objectScale);
                else if(_Element==11)
                    output.droplet=float4(originWS,GravityHorizonRadiusOS*objectScale);
                output.normal=corona?SafeNormalize(_WorldSpaceCameraPos-output.world):TransformObjectToWorldNormal(normalOS);
                output.tangent=half4(TransformObjectToWorldDir(tangentOS.xyz,false),tangentOS.w*GetOddNegativeScale());
                output.uv=input.uv;output.detail=input.color;
                output.crystalAxis=0;output.elementData=0;
                if(_Element==2)
                    output.elementData=float3(input.uv2,unitAction.w);
                else if(_Element==8)
                {
                    // bakeAxisConversion=1로 가져온 FBX는 Z축이 뒤집힌다. UV3에 구운 축의 Z 부호를 맞춘다.
                    float2 axisXZ=float2(2*input.uv3.x-1,1-2*input.uv3.y);
                    float3 axisOS=float3(axisXZ.x,sqrt(saturate(1-dot(axisXZ,axisXZ))),axisXZ.y);
                    output.crystalAxis=TransformObjectToWorldDir(axisOS);
                    output.elementData=float3(input.uv2,0);
                }
                else if(_Element==6 || _Element==7 || _Element==9 || _Element==10 || _Element==11 || _Element==12 || _Element==13)
                    output.elementData=float3(unitPhase,_Element==7?scaleRatio:0,0);
                output.fog=ComputeFogFactor(output.positionCS.z);
                return output;
            }
            #include "ElementBodyRealism.hlsl"

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float t=_Time.y*_Flow;
                float accent=saturate(input.detail.x),phase=input.detail.y*6.283;
                float2 uv=input.uv*_SurfaceScale;
                // Leaf001은 한 장에 잎이 두 개라 왼쪽 잎 영역에 맞춘다.
                if(_Element==13)uv=float2(lerp(.049,.459,input.uv.x),lerp(.204,.897,input.uv.y));
                bool fluid=_Element==0 || _Element==4 || _Element==8;
                bool mappedSolid=_Element==5 || _Element==8 || _Element==9 || _Element==11 || _Element==12 || _Element==13;
                float2 flow=_Element==0?float2(t*.035,-t*.047):float2(0,0);
                if (_Element==0 && _BodyRealism>0)
                    flow+=float2(.055,-.083)*(input.action.z+.65*input.action.x);
                float3 normalTS=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv+flow),_NormalStrength);
                if(_Element==0)
                {
                    float3 second=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv*1.73-flow*.7),_NormalStrength*.55);
                    normalTS=normalize(float3(normalTS.xy+second.xy,normalTS.z*second.z));
                }
                float3 normal=SafeNormalize(input.normal);
                float tangentLength=dot(input.tangent.xyz,input.tangent.xyz);
                if(tangentLength>1e-8 && abs(input.tangent.w)>.5)
                {
                    float3 tangent=input.tangent.xyz*rsqrt(tangentLength);
                    float3 bitangent=cross(normal,tangent)*input.tangent.w;
                    normal=SafeNormalize(tangent*normalTS.x+bitangent*normalTS.y+normal*normalTS.z);
                }
                normal*=IS_FRONT_VFACE(face,1,-1);
                float3 view=GetWorldSpaceNormalizeViewDir(input.world);
                float fresnel=pow(1-saturate(abs(dot(normal,view))),5);
                float3 sourceSurface=SAMPLE_TEXTURE2D(_SurfaceTex,sampler_SurfaceTex,uv).rgb;
                float surfaceLuminance=dot(sourceSurface,float3(.2126,.7152,.0722));
                float3 surface=mappedSolid?saturate(lerp(surfaceLuminance.xxx,sourceSurface,_SurfaceSaturation)*_SurfaceExposure):sourceSurface;
                float rough=SAMPLE_TEXTURE2D(_RoughnessTex,sampler_RoughnessTex,uv).r*_Roughness;
                float mapRoughness=rough;
                float3 albedo=_BaseColor.rgb*surface;
                float3 emission=0;
                float alpha=_CoreOpacity;
                float frost=0;
                [branch] if (_BodyRealism < 1)
                {
                if(_Element==0)
                {
                    bool crest=accent>.45 && accent<.78;
                    float turbulence=.5+.27*sin(input.local.x*37+t*2.1)+.23*sin(input.local.z*43-t*3.3+phase);
                    float foam=crest?smoothstep(.57,.87,turbulence)*smoothstep(.18,.42,input.local.y):0;
                    foam*=_FoamStrength;
                    albedo=lerp(albedo,_SecondColor.rgb,foam);
                    rough=lerp(rough,.5,foam);
                    emission=_SecondColor.rgb*foam*.12;
                    if(crest)alpha*=.72+.28*pow(fresnel,.52);
                    alpha=lerp(alpha,1,foam);
                }
                if(_Element==4 || _Element==8)
                {
                    // 메시 공간을 따라 이어지는 깨진 판의 층이다. 인접 면이 같은 균열을 공유한다.
                    float3 p=input.local;
                    float layers=dot(p,float3(2.2,4.1,-1.65))+.26*sin(p.x*8-p.z*5);
                    float fissure=1-smoothstep(.018,.055,abs(frac(layers+.5)-.5));
                    float crystalline=_Element==4?1:step(.4,accent);
                    if(_Element==4)
                        frost=smoothstep(.38,.83,.5+.27*sin(p.x*19+p.y*11)+.23*sin(p.z*23-p.y*13))*saturate(accent+.52);
                    float3 crystalTint=lerp(_BaseColor.rgb,_SecondColor.rgb,_Element==4?frost*.44:.12+.16*saturate(sin(phase)));
                    float growth=pow(saturate(.5+.5*sin(p.y*29+p.x*6+phase)),18);
                    emission=_SecondColor.rgb*(_Element==4?fissure*.22:growth*.065+pow(fresnel,2)*.055)*crystalline;
                    albedo=lerp(surface*.36,crystalTint,crystalline);
                    rough=lerp(.86,lerp(max(.035,rough),.58,frost),crystalline);
                    alpha=lerp(1,alpha,crystalline);
                }
                else if(_Element==1)
                {
                    float feather=sin(saturate(input.uv.y)*3.14159);
                    float heat=saturate(.7-input.local.y*.65);
                    emission=lerp(_BaseColor.rgb,_SecondColor.rgb,heat)*_EmissionStrength;
                    alpha*=feather*(1-smoothstep(.45,.92,input.local.y));
                }
                else if(_Element==3)
                {
                    albedo=lerp(_BaseColor.rgb,_SecondColor.rgb,.25)*surface;
                    alpha*=.5*(1-fresnel);
                }
                else if(_Element==2)
                {
                    float edge=1-smoothstep(.08,.5,abs(input.uv.y-.5));
                    float current=.55+.45*sin(input.uv.x*19-t*5+phase);
                    albedo=lerp(float3(.36,.42,.43),_SecondColor.rgb,.5);
                    emission=_SecondColor.rgb*current*.12;
                    alpha*=lerp(1,edge*(.35+.4*current),step(.8,accent));
                    rough=.18;
                }
                else if(_Element==5)
                {
                    float grain=SAMPLE_TEXTURE2D(_SurfaceTex,sampler_SurfaceTex,uv*3.7).r;
                    albedo*=.68+.64*saturate(grain*_SurfaceExposure);
                    rough=max(.72,rough);
                }
                else if(_Element==9)
                {
                    float glow=accent>.75?1.4:.6*input.detail.z*input.detail.z;
                    emission=_SecondColor.rgb*glow*_EmissionStrength;
                }
                else if(_Element==13)
                {
                    LifeSurface(accent,input.detail.z,surface,albedo,emission);
                    rough=.55;
                }
                if(_Element==6 || _Element==7 || _Element==10 || _Element==11 || _Element==12)
                {
                    float strand=_Element==6?1:step(.8,accent);
                    float pulse=_Element==6?.55+.45*sin(input.uv.x*35+floor(t*16+phase)*7):.75+.25*sin(input.uv.x*35-t*4+phase);
                    emission=lerp(emission,_SecondColor.rgb*_EmissionStrength*(.5+pulse*.5),strand);
                    albedo=lerp(albedo,float3(.01,.012,.014),strand);
                    if(_Element==10 || _Element==11)
                        alpha*=lerp(1,.25+pulse*.28,strand);
                    if(strand>.5 && input.detail.z>.4 && input.detail.z<.6)
                    {
                        float along=saturate(input.uv.x);
                        float edge=1-smoothstep(.1,.5,abs(input.uv.y-.5));
                        float ends=smoothstep(0,.09,along)*(1-smoothstep(.65,1,along));
                        float current=.45+.55*saturate(.5+.5*sin(along*17+t*4+phase));
                        float core=_Element==11?lerp(1.9,.38,along):1;
                        emission=_SecondColor.rgb*_EmissionStrength*current*core;
                        alpha=_CoreOpacity*edge*ends*(_Element==10?.48:.72);
                    }
                    if(_Element==10 && accent<.5)
                    {
                        albedo=0;
                        emission=_SecondColor.rgb*pow(fresnel,1.15)*_EmissionStrength*.34;
                    }
                    if(_Element==7 && strand<.5)
                    {
                        albedo=0;
                        float facing=pow(saturate(abs(dot(normal,view))),3);
                        emission=_SecondColor.rgb*_EmissionStrength*(.22+facing)*(1+.12*sin(t*3+phase));
                    }
                    if(_Element==6)
                    {
                        float facing=pow(saturate(abs(dot(normal,view))),4);
                        emission=lerp(_BaseColor.rgb,_SecondColor.rgb,facing)*_EmissionStrength*(.35+.65*pulse);
                        if(accent<.5)emission*=1.2;
                    }
                    if(_Element==12 && strand<.5)
                        emission+=_SecondColor.rgb*pow(fresnel,.85)*.12;
                    if(_Element==12 && strand>.5)
                        emission*=lerp(float3(1.55,.34,.64),float3(.3,.85,1.65),smoothstep(-.12,.12,input.local.x));
                    if(_Element==11 && accent>.4 && accent<.8)
                    {
                        albedo=float3(.008,.006,.014);
                        emission=_SecondColor.rgb*pow(fresnel,2)*_EmissionStrength*.22;
                        rough=.09;
                    }
                }
                }
                float thicknessScale=1;
                float transmissionFilter=1;
                float reflectedEdgeWeight=1;
                float3 transmittedScatter=0;
                float iceInclusion=0;
                float unlit=0;
                float3 unlitColor=0;
                [branch] if (_BodyRealism > 0)
                {
                    BodySurface body=EvaluateElementBody(input,normal,view,surface,mapRoughness,t);
                    albedo=lerp(albedo,body.albedo,_BodyRealism);
                    emission=lerp(emission,body.emission,_BodyRealism);
                    rough=lerp(rough,body.roughness,_BodyRealism);
                    alpha=lerp(alpha,body.alpha,_BodyRealism);
                    frost=lerp(frost,body.frost,_BodyRealism);
                    thicknessScale=lerp(1,body.thicknessScale,_BodyRealism);
                    transmissionFilter=lerp(1,body.transmissionFilter,_BodyRealism);
                    reflectedEdgeWeight=lerp(1,body.reflectedEdgeWeight,_BodyRealism);
                    transmittedScatter=body.scatter*_BodyRealism;
                    iceInclusion=body.inclusion;
                    normal=SafeNormalize(normal+body.normalDelta*_BodyRealism);
                    unlit=body.unlit*_BodyRealism*(1-saturate(_OwnershipTint));
                    unlitColor=body.emission;
                }
                albedo=lerp(albedo,_BaseColor.rgb*sourceSurface,saturate(_OwnershipTint));
                InputData lighting=(InputData)0;
                lighting.positionWS=input.world;
                lighting.normalWS=normal;
                lighting.viewDirectionWS=view;
                lighting.shadowCoord=TransformWorldToShadowCoord(input.world);
                half3 fill=lerp(half3(.55,.64,.74),half3(1,1,.88),saturate(normal.y*.5+.5));
                if(mappedSolid && _OwnershipTint<.5)
                    fill*=lerp(.67,1.35,saturate(dot(normal,float3(-.43,.83,.35))));
                // 투과하는 원소(물·얼음 등)는 주황빛이 섞이면 탁해지므로 절반만 받는다.
                half3 lavaBounce=LavaBounce(input.world,normal)*(1-.5*saturate(_Transmission));
                lighting.bakedGI=SampleSH(normal)+_AmbientFill*fill+lavaBounce;
                lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask=half4(1,1,1,1);
                SurfaceData material=(SurfaceData)0;
                material.albedo=albedo;material.metallic=_Metallic;
                material.specular=half3(.04,.04,.04);material.smoothness=1-clamp(rough,.035,.97);
                material.normalTS=half3(0,0,1);material.occlusion=1;
                material.emission=emission;material.alpha=1;
                half3 color=UniversalFragmentPBR(lighting,material).rgb;
                // 공용 키라이트: 전장 주광이 약해(0.15) 고체 원소의 명암을 같은 방향·색의 직접광으로 세운다.
                // 하늘 쪽 약한 보조광을 더해 그늘이 칠흑이 되지 않게 한다. _KeyLightGain 0인 재질은 영향이 없다.
                [branch] if(_KeyLightGain>0)
                {
                    half keyAlpha=1;
                    BRDFData keyBrdf;
                    InitializeBRDFData(material.albedo,material.metallic,material.specular,material.smoothness,keyAlpha,keyBrdf);
                    float3 keyDir=ElementKeyDir();
                    float keyNdotL=saturate(dot(normal,keyDir));
                    color+=((keyBrdf.diffuse+keyBrdf.specular*DirectBRDFSpecular(keyBrdf,normal,keyDir,view))*keyNdotL*ElementKeyColor()
                        +keyBrdf.diffuse*float3(.10,.12,.16)*saturate(normal.y*.5+.5))*_KeyLightGain;
                }
                // 표면색과 무관한 주황 윤곽으로 용암 위에 선 느낌을 준다.
                half lavaRim=1-saturate(dot(normal,view));
                color+=lavaBounce*(.12+lavaRim*lavaRim*.8);
                float3 localReflection=0;
                if(_ReflectionStrength>0)
                {
                    float level=saturate(rough)*(1.7-.7*saturate(rough))*_ReflectionMipCount;
                    float3 reflected=SAMPLE_TEXTURECUBE_LOD(_ReflectionCube,sampler_ReflectionCube,reflect(-view,normal),level).rgb;
                    float3 reflectance=lerp(float3(.04,.04,.04),albedo,_Metallic);
                    localReflection=reflected*lerp(reflectance,float3(1,1,1),fresnel)*_ReflectionStrength;
                }
                // 사실풍 물방울은 아래 WaterOptics가 굴절을 대신하므로 기존 화면 비틀기 샘플을 건너뛴다.
                float waterOptics=_Element==0?_BodyRealism*(1-saturate(_OwnershipTint)):0;
                // 사실풍 결정: 프리즘 부위만 아래 CrystalOptics가 굴절·내부 반사를 직접 계산한다. 모암은 일반 PBR이다.
                float crystalOptics=_Element==8?_BodyRealism*(1-saturate(_OwnershipTint))*step(.45,accent):0;
                if(fluid && _Transmission>0 && waterOptics<1 && crystalOptics<1)
                {
                    float transmission=_Element==8?step(.4,accent)*_Transmission:_Transmission;
                    float2 screen=GetNormalizedScreenSpaceUV(input.positionCS);
                    float2 viewNormal=TransformWorldToViewDir(normal).xy;
                    float3 refracted=SampleSceneColor(saturate(screen+viewNormal*_Distortion*(1-fresnel)));
                    float thickness=lerp(.16,.86,saturate(abs(dot(normal,view))));
                    if(_Element==0 && accent>.45 && accent<.78)thickness*=.46;
                    float3 absorption=exp(-(1-saturate(_BaseColor.rgb))*_Absorption*thickness*thicknessScale);
                    color=lerp(color,refracted*absorption+transmittedScatter*(1-absorption),transmission*transmissionFilter*(1-fresnel)*(1-frost*.53))+_SecondColor.rgb*pow(fresnel,.6)*_SurfaceReflection*reflectedEdgeWeight;
                    alpha=max(alpha,fresnel*.85);
                }
                // 사실풍 얼음: 굴절·흡수·반사·전반사를 직접 계산해 배경까지 포함한 색으로 바꾼다.
                float iceOptics=_Element==4?_BodyRealism*(1-saturate(_OwnershipTint)):0;
                [branch] if (iceOptics>0)
                {
                    float pulse=max(input.action.y,input.action.x*.72);
                    float3 ice=IceOptics(input.world,input.positionCS,normal,SafeNormalize(input.normal)*IS_FRONT_VFACE(face,1,-1),
                        view,iceInclusion,frost,pulse,lighting.bakedGI);
                    color=lerp(color,ice,iceOptics);
                    localReflection*=1-iceOptics;
                    alpha=lerp(alpha,1,iceOptics);
                }
                // 사실풍 물방울: 해석적 볼 렌즈 굴절·Fresnel·우주 반사·집광·Beer 흡수로 배경까지 포함한 색을 만든다.
                [branch] if (waterOptics>0)
                {
                    float3 water=WaterOptics(input.world,input.droplet,normal,SafeNormalize(input.normal)*IS_FRONT_VFACE(face,1,-1),
                        view,input.action.y,lighting.bakedGI);
                    color=lerp(color,water,waterOptics);
                    localReflection*=1-waterOptics;
                    alpha=lerp(alpha,1,waterOptics);
                }
                [branch] if (_Element==8 && _BodyRealism*(1-saturate(_OwnershipTint))>0)
                {
                    float3 crystal=CrystalOptics(input.world,input.positionCS,SafeNormalize(input.normal)*IS_FRONT_VFACE(face,1,-1),
                        view,input.uv,input.crystalAxis,input.elementData.xy,input.detail.y,input.action.y,lighting.bakedGI);
                    color=lerp(color,crystal,crystalOptics);
                    localReflection*=1-crystalOptics;
                    alpha=lerp(alpha,1,crystalOptics);
                }
                // 지면을 굴절한 어두운 몸체도 큰 면과 실루엣이 읽히도록 약한 측광을 보탠다.
                float3 finalColor=color+localReflection;
                float darkBody=1-smoothstep(.07,.32,dot(finalColor,float3(.2126,.7152,.0722)));
                float3 shapeNormal=SafeNormalize(input.normal);
                float shapeRim=pow(1-saturate(abs(dot(shapeNormal,view))),2);
                float sideLight=smoothstep(-.25,.8,dot(shapeNormal,ElementKeyDir()));
                // 결정·붕괴는 고정 청회색 대신 주 색으로 보조광을 칠해 자수정·녹슨 암석 색을 지킨다.
                float3 ownTint=saturate(_BaseColor.rgb)*.65+.2;
                float3 readableTint=_Element==8 || _Element==9?ownTint:lerp(float3(.48,.61,.7),ownTint,.42);
                finalColor+=readableTint*_ReadabilityFill*darkBody*(.24+.45*sideLight+.5*shapeRim)*(1-saturate(_OwnershipTint))*(1-iceOptics)*(1-waterOptics)*(1-.6*crystalOptics)*(_Element==8?lerp(1,lerp(.2,1,step(.45,accent)),_BodyRealism):1);
                // 스스로 빛나거나 칠흑인 우주 원소(빛·암흑물질·중력)는 조명·가독성 보정 없이 계산한 빛을 그대로 쓴다.
                finalColor=lerp(finalColor,unlitColor,unlit);
                // 소유 링·시설 결정처럼 소유 색을 칠한 재질은 역광을 받지 않는다.
                finalColor+=LegionBacklightTint(LegionBurstBacklight(input.world,shapeNormal,view),_BaseColor.rgb,_BacklightAlbedoMix)
                    *(1-saturate(_OwnershipTint))*(1-unlit);
                finalColor+=LegionCoreSpill(input.world,shapeNormal)*(1-saturate(_OwnershipTint))*(1-unlit);
                float3 foggedColor = MapTestDustPremultiplied(MixFog(finalColor, input.fog), 1.0,
                    MapTestDustAtSurface(input.world));
                return half4(foggedColor, saturate(alpha * _Opacity * input.detail.w));
            }
            ENDHLSL
        }
    }
}
