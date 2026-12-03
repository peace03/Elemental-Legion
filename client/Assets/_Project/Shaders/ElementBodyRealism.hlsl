#ifndef ELEMENTAL_LEGION_BODY_REALISM_INCLUDED
#define ELEMENTAL_LEGION_BODY_REALISM_INCLUDED

struct BodySurface
{
    float3 albedo;
    float3 emission;
    float3 scatter;
    float roughness;
    float alpha;
    float frost;
    float thicknessScale;
    float transmissionFilter;
    float reflectedEdgeWeight;
    float inclusion;   // 얼음 속 균열·기포가 빛을 흩뜨리는 정도(0~1)
    float3 normalDelta; // 세계 공간 법선에 더할 추가 요철(0이면 변화 없음). 생명의 이끼 법선이 쓴다.
    float unlit;        // 1이면 조명·가독성 보정 없이 emission을 최종 색으로 쓴다(스스로 빛나거나 칠흑인 우주 원소).
};

// 픽셀보다 가는 광맥의 폭은 화면 미분으로 정하고, 넓어진 만큼 밝기를 낮춘다.
float BodyLine(float distanceToLine, float width, float footprint)
{
    float filterWidth = max(footprint * .5, .001);
    return (1 - smoothstep(max(0, width - filterWidth), width + filterWidth, distanceToLine))
        * saturate(width / filterWidth);
}

float BodyBands(float phase, float width)
{
    return BodyLine(abs(frac(phase + .5) - .5), width, fwidth(phase));
}

// 채널 비율을 지킨 HDR 상한. 가장 밝은 채널만 limit로 누르고 나머지는 같은 배율로 줄여
// ACES에서 보라·우라늄 황록 발광이 흰색으로 수렴하지 않게 한다.
float3 ClampHuePreserving(float3 c, float limit)
{
    float peak = max(c.r, max(c.g, c.b));
    return peak > limit ? c * (limit / peak) : c;
}

// 붕괴·생명용 3D 값 잡음(해시 격자 보간)과 3옥타브 fBm.
float DecayHash(float3 c)
{
    c = frac(c * float3(.1031, .11369, .13787));
    c += dot(c, c.yzx + 19.19);
    return frac((c.x + c.y) * c.z);
}

float DecayNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    float a = lerp(lerp(DecayHash(i), DecayHash(i + float3(1,0,0)), f.x),
        lerp(DecayHash(i + float3(0,1,0)), DecayHash(i + float3(1,1,0)), f.x), f.y);
    float b = lerp(lerp(DecayHash(i + float3(0,0,1)), DecayHash(i + float3(1,0,1)), f.x),
        lerp(DecayHash(i + float3(0,1,1)), DecayHash(i + 1), f.x), f.y);
    return lerp(a, b, f.z);
}

float DecayFbm(float3 x)
{
    return .55 * DecayNoise(x) + .29 * DecayNoise(x * 2.07 + 5.1) + .16 * DecayNoise(x * 4.3 + 9.7);
}

// 빅뱅 역광의 도착 에너지(0이면 꺼짐)와 광원 방향. 대지·생명의 역광 표현이 함께 쓴다.
float BurstBacklightEnergy(float3 positionWS, out float3 toSourceDir)
{
    toSourceDir = float3(0, 1, 0);
    float gain = _LegionBacklightSource.w;
    [branch] if (gain <= 0.0) return 0.0;
    float3 toSource = _LegionBacklightSource.xyz - positionWS;
    float distanceMeters = max(.001, length(toSource));
    toSourceDir = toSource / distanceMeters;
    float wave = LegionBurstWave(_LegionBacklightWave.w, distanceMeters, _LegionBacklightWave.x, _LegionBacklightWave.y);
    return gain * (saturate(_LegionBacklightWave.z) + wave) / (1.0 + .00065 * distanceMeters);
}

// 아래에 정의한 우주 반사 환경. 번개 전극 유리가 먼저 쓴다.
float3 ElementSpaceRadiance(float3 direction, float3 positionWS, float sharpness, float3 backlightColor);

// 번개 방전 경로의 2단 중점 변위: 굵은 마디 7개 + 절반 크기의 잔 마디 15개를 직선으로 잇는다(-1~1).
float LightningZigzag(float along, float seed)
{
    float coarse = along * 7.0, fine = along * 15.0;
    float ic = floor(coarse), ifine = floor(fine);
    float a = lerp(LightningHash(ic + seed * 13.1), LightningHash(ic + 1.0 + seed * 13.1), frac(coarse));
    float b = lerp(LightningHash(ifine + seed * 7.7 + 50.0), LightningHash(ifine + 1.0 + seed * 7.7 + 50.0), frac(fine));
    return (a * .7 + b * .3) * 2.0 - 1.0;
}

// 꽃의 부위별 기본색과 자체 발광. part=COLOR.r(잎 .15 / 꽃잎 .55 / 꽃심 .95), core=COLOR.b(꽃심 근접도).
void LifeSurface(float part, float core, float3 surface, out float3 albedo, out float3 emission)
{
    float grain = saturate(dot(surface, float3(.2126, .7152, .0722)));
    if (part < .35)
    {
        albedo = surface * float3(.55, 1.25, .85);
        emission = float3(.004, .035, .018);
    }
    else if (part < .75)
    {
        // 코랄-로즈에서 중심의 황금-복숭아빛으로. 잎 질감의 밝기가 가는 잎맥 음영이 된다.
        albedo = lerp(float3(.78, .13, .19), float3(1.0, .58, .24), smoothstep(.15, .9, core)) * (.75 + .9 * grain);
        emission = float3(.16, .035, .04) + float3(.85, .36, .12) * core * core;
    }
    else
    {
        albedo = float3(.42, .25, .035);
        emission = _SecondColor.rgb * 2.4;
    }
}

#include "ElementBodyCosmic.hlsl"

// 꼭짓점의 색은 원본 메시를 만들 때 나눈 물질과 부품을 식별한다.
BodySurface EvaluateElementBody(Varyings input, float3 normal, float3 view, float3 surface,
    float mapRoughness, float time)
{
    BodySurface b = (BodySurface)0;
    b.albedo = _BaseColor.rgb * surface;
    b.roughness = mapRoughness;
    b.alpha = _CoreOpacity;
    b.thicknessScale = 1;
    b.transmissionFilter = 1;
    b.reflectedEdgeWeight = 1;
    float3 p = input.local;
    float2 uv = input.uv;
    float part = input.detail.x;
    float phase = input.detail.y * 6.283;
    float facing = saturate(abs(dot(normal,view)));
    float grain = saturate(dot(surface,float3(.2126,.7152,.0722)));
    float3 primary = _BaseColor.rgb;
    float3 secondary = _SecondColor.rgb;
    float attack = input.action.x;
    float hit = input.action.y;
    float travel = input.action.z;
    float pulse = max(hit,attack*.72);

    if (_Element == 0)
    {
        float sheet = step(.45,part) * (1-step(.78,part));
        float ripple = sin(p.z*12+p.x*7-time*1.3-travel*1.7-attack*1.1) * cos(p.y*10-p.x*4+time*.7);
        float lip = sheet*smoothstep(.17,.40,p.y)*smoothstep(.1,.85,ripple)*_FoamStrength;
        b.thicknessScale = lerp(1.28+.29*ripple,.57+.20*ripple,sheet);
        b.transmissionFilter = 1-lip*.68;
        float ridge = smoothstep(.16,.83,ripple);
        // 무중력 물방울은 얇은 두께에서 거의 무색이다. 상수 청록 자체발광은 두지 않고 피격 순간에만 약한 산란이 남는다.
        b.scatter = float3(.06,.55,.59)*(.35+.65*ridge)*hit*.4;
        b.reflectedEdgeWeight = .24+.68*saturate(normal.y*.6-normal.x*.4+.4);
        b.albedo = lerp(lerp(primary,float3(.024,.35,.43),.67)*(.75+.24*ripple),float3(.48,.82,.82),lip);
        b.roughness = lerp(clamp(mapRoughness,.035,.22),.35,lip);
        b.alpha *= lerp(.98,.72+.23*(1-facing),sheet);
    }
    else if (_Element == 1)
    {
        // 관의 둘레를 따라 서로 다른 높이로 갈라지며, 아래쪽 안에 밝은 불꽃이 겹친다.
        float height = saturate((p.y+.42)/1.26);
        float curl = sin(p.x*19+p.z*15-height*8+time*3.4);
        float fold = .5+.5*sin(uv.y*12.566+height*7+curl*1.8-time*2.7);
        float tongue = smoothstep(height-.16,height+.12,.23+.70*fold);
        float heat = saturate((1-height)*(.5+.58*fold)+.15*curl);
        b.albedo = primary*.025;
        b.emission = lerp(primary,secondary,smoothstep(.19,.75,heat))
            * (.41+heat*.72+heat*fold*pulse*.49)*_EmissionStrength;
        b.alpha *= tongue * (.43+.53*heat);
        b.roughness = .94;
    }
    else if (_Element == 2)
    {
        // 3D 회오리 깔때기(Tools/Art/element_wind_vortex.py)를 고속 대기 소용돌이(응축 수증기·난류 기류)로 그린다.
        // 층: elementData.y = 0 깔때기, .5 나선 리본, 1 외곽 아크. 깔때기 이음새는 uv.x가 정확히 1 차이나므로
        // u 방향 계수는 모두 정수다(v 쪽으로 섞는 u 항도 정수 배라 텍스처 주기와 맞는다).
        // WindFlowNoise: R 위스피 밀도, G 침식, BA 소용돌이 flowmap.
        float h = input.elementData.x;
        float layer = input.elementData.y;
        float funnel = 1 - step(.25, layer);
        float outer = step(.75, layer);
        float2 baseUV = float2(uv.x + input.elementData.z + input.detail.y, uv.y);
        float detailLod = saturate(_LegionElementDetail);

        // (1) 교차 스크롤 + flowmap 난류 침식. 두 기류는 서로 반대로 비틀린다.
        float2 swirl = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex,
            float2(baseUV.x * 2 - time * .55, baseUV.y * 1.3 + baseUV.x - time * .08)).ba * 2 - 1;
        float2 uvFast = float2(baseUV.x * 2 - time * 2.0 + baseUV.y * .3, baseUV.y * 1.7 + baseUV.x - time * .30) + swirl * .075;
        float2 uvSlow = float2(baseUV.x * 1 - time * .42 - baseUV.y * .15, baseUV.y * .9 - baseUV.x - time * .05) - swirl * .060;
        float2 uvErode = float2(baseUV.x * 3 - time * 3.1, baseUV.y * 4.2 + baseUV.x * 2 - time * .45) + swirl * .045;
        float denseFast = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvFast).r;
        float denseSlow = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvSlow).r;
        float erode = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvErode).g;
        float vapor = denseFast * .58 + denseSlow * .42;

        // 리본 폭 b = 1 - |2v - 1|. 가장자리 0은 유지하면서 보이는 폭을 넓힌다.
        float width = saturate(input.detail.z);
        float body = pow(saturate(width * 1.6), 1.15);
        float core = smoothstep(.45, 1, width);
        // 가장자리와 상단 립으로 갈수록 침식이 세다: 증기가 뜯겨 나가며 휘몰아친다.
        float tear = lerp(.62, .22, core) * (funnel > .5 ? .8 : 1);
        float gust = smoothstep(.30, .66, vapor - (1 - erode) * tear + .12);
        float thin = saturate(gust * (1 - gust) * 4);   // 막 뜯어진 얇은 가장자리

        float fine = 0;
        [branch] if (detailLod > .01)
            fine = smoothstep(.55, .85, SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex,
                float2(baseUV.x * 5 - time * 4.4, baseUV.y * 6 - time * .5) + swirl * .03).g) * detailLod;
        float edge = BodyLine(abs(width - .38), .09, fwidth(width)) * (.3 + .7 * gust);

        float alpha;
        if (funnel > .5)
        {
            // 내부 공기 기둥. 상단 립은 옅게 해 둥근 뚜껑처럼 보이지 않게 한다.
            alpha = lerp(.08, .30, gust) * (1 - .85 * smoothstep(.62, .90, uv.y));
            edge = 0;
        }
        else
        {
            alpha = lerp(.90, .62, outer) * body * (.55 + .45 * gust);
            alpha = max(alpha, edge * .6);
        }

        // (2) 방향성 체적 조명. 주광이 약한 전장이라 고정 측광을 섞어 빛받는 면과 그늘을 분명히 가른다.
        float3 nf = dot(normal, view) < 0 ? -normal : normal;
        Light sun = GetMainLight(TransformWorldToShadowCoord(input.world));
        float3 lightDir = SafeNormalize(sun.direction * .5 + ElementKeyDir());
        float lit = saturate(dot(nf, lightDir) * .5 + .5);
        lit *= lit;
        // 자기 그림자: 빛 쪽 기류가 더 짙으면 이 점은 그늘이다(빛 방향을 면 접선 기저로 옮겨 한 번 더 읽는다).
        float3 bitangent = cross(nf, input.tangent.xyz) * input.tangent.w;
        float2 toLight = float2(dot(lightDir, input.tangent.xyz), dot(lightDir, bitangent));
        float lightSide = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvFast + toLight * .06).r * .58 + denseSlow * .42;
        float shadow = 1 - .6 * saturate((lightSide - vapor) * 4);
        // Beer-Powder(Schneider 2015): 얇은 곳은 powder 항으로 어둡고, 두꺼운 곳은 Beer로 감쇠한다.
        float optical = gust * 1.1 + .1;
        float beerPowder = 2 * exp(-optical) * (1 - exp(-2 * optical)) * 1.5;
        // Henyey-Greenstein 전방 산란(g=.6): 광원을 마주 볼 때 얇게 뜯긴 가장자리가 실버 라이닝으로 빛난다.
        float cosine = dot(view, -lightDir);
        float hg = (1 - .36) / pow(max(1 + .36 - 1.2 * cosine, .05), 1.5) * .0796;
        float3 backDir;
        float backEnergy = BurstBacklightEnergy(input.world, backDir);
        float backAligned = saturate(dot(-view, backDir));
        float silverLining = thin * (hg * .9 + backEnergy * backAligned * .06) + edge * .25;

        float3 shade = float3(.17, .30, .46);   // 차가운 회청 슬레이트 그늘
        float3 sunlit = lerp(primary, secondary, .75);   // 맑은 은백색
        float3 vaporColor = lerp(shade, sunlit, lit * shadow);
        float rim = pow(1 - facing, 2);
        float3 radiance = vaporColor * (.30 + .75 * beerPowder) * (.6 + .6 * gust)
            + secondary * (silverLining * .9 + rim * .14 + fine * .30);
        radiance *= _EmissionStrength * (1 + .45 * pulse);
        radiance *= lerp(.7, 1.0, core * (1 - funnel) + funnel * .5);

        // (3) 공기 압력 굴절: 근접에서만 우주 배경을 와류 방향으로 살짝 비튼다(두껍지 않은 아지랑이 수준).
        float finalAlpha = alpha * saturate(input.detail.x);
        // (4) 시야각 소프트 페더링: 실루엣(시선과 나란한 면)과 가장자리 끝단·폭 페이드가 공기로 녹는다.
        float feather = lerp(.55, 1.0, pow(facing, .6));
        finalAlpha *= feather;
        [branch] if (detailLod > .01)
        {
            float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
            float2 bend = (swirl + (fine - .5) * .3) * _Distortion * 3.5 * (.35 + .65 * gust) * detailLod;
            float3 refracted = SampleSceneColor(saturate(screen + bend)) - SampleSceneColor(screen);
            float coverage = saturate(finalAlpha * _Opacity * input.detail.w);
            // 블렌딩이 배경에 (1-알파)를 곱하므로, 굴절한 배경과의 차이를 알파로 나눠 발광에 더한다.
            radiance += refracted * (1 - coverage) / max(coverage, .15) * 1.4;
        }

        b.albedo = 0;
        b.emission = radiance;
        b.alpha *= saturate(finalAlpha);
        b.roughness = .9;
    }
    else if (_Element == 3)
    {
        float density = saturate(.44+.27*sin(p.x*12+p.y*9-time*.8+phase)
            +.29*cos(p.z*14-p.y*7+sin(p.x*8-time*.6)));
        float relief = saturate(normal.y*.46-normal.x*.29+.38);
        b.albedo = lerp(primary*.33,secondary*.76,density*(.22+.78*relief))
            * (1+.34*relief*density*pulse);
        b.alpha *= smoothstep(.04,.70,density+.21*facing)*(.26+.53*facing);
        b.roughness = .96;
    }
    else if (_Element == 4)
    {
        float bedding = dot(p,float3(-1.8,3.8,2.5))+.16*sin(p.z*12+p.x*4);
        float crossPlane = dot(p,float3(3.3,1.5,-1.9))+.14*sin(p.x*8-p.y*3);
        float fracture = max(BodyBands(bedding,.047+hit*.040),BodyBands(crossPlane,.026+attack*.016)*.67) * (.38+.62*max(hit,attack));
        float frostSkin = BodyBands(bedding+.072,.065)*saturate(.48+normal.y*.42);
        float pocket = smoothstep(.38,.85,sin(p.x*13+p.z*8)*cos(p.y*11-p.z*5));
        float cloudy = pocket*(.45+.55*BodyBands(bedding+.16,.19));
        b.frost = saturate(fracture*.88+cloudy*.89+frostSkin*.61);
        b.albedo = lerp(primary*(.63+.24*frac(bedding)),float3(.67,.85,.91),b.frost);
        b.roughness = lerp(clamp(mapRoughness,.045,.25),.60,cloudy);
        b.emission = secondary*(fracture*(.30+pulse*.48)+cloudy*.054+frostSkin*.17)*_EmissionStrength;
        b.transmissionFilter = 1-b.frost*.49;
        b.thicknessScale = .78+.55*frac(crossPlane)+.34*cloudy;
        b.inclusion = saturate(fracture*pulse*.8+cloudy*.06);
        // 근접(LOD0)에서만: 시선 방향으로 표면 안쪽 세 깊이를 들여다보며(Interior mapping 응용, van Dongen 2008)
        // 드문 큰 균열면과 작은 기포를 찾는다. 카메라가 움직이면 표면과 다른 속도로 움직여 두께가 읽힌다.
        [branch] if (_LegionElementDetail > .01)
        {
            float3 inward = normalize(mul((float3x3)GetWorldToObjectMatrix(), -view));
            float inner = 0;
            [unroll] for (int layer = 1; layer <= 3; layer++)
            {
                float3 q = p + inward * (.06 * layer);
                // 균열면: 간격이 넓은 두 방향의 평면, 면마다 일부만 남겨 끊긴 판으로 보이게 한다.
                float sheetPhase = dot(q, float3(1.05, -.45, 1.2)) + .08 * sin(q.y * 6 + q.x * 3);
                float sheetId = floor(sheetPhase + .5);
                float keep = step(.55, frac(sin(sheetId * 91.7 + 3.1) * 4375.85));
                float crack = BodyBands(sheetPhase, .010) * keep * smoothstep(.2, .8, sin(dot(q, float3(4.1, 2.3, -3.7)) + sheetId));
                // 기포: 3D 칸마다 드물게 한 점
                float3 cell = floor(q * 26.0);
                float3 jitter = frac(sin(float3(dot(cell, float3(127.1, 311.7, 74.7)), dot(cell, float3(269.5, 183.3, 246.1)),
                    dot(cell, float3(113.5, 271.9, 124.6)))) * 43758.5453);
                float bubble = step(.82, jitter.x) * (1 - smoothstep(.05, .14, length(frac(q * 26.0) - (.25 + .5 * jitter))));
                inner = max(inner, max(crack, bubble * .8) * (1.15 - .25 * layer));
            }
            inner *= _LegionElementDetail;
            b.emission += float3(.46, .70, .86) * inner * (.20 + .25 * pulse) * _EmissionStrength;
            b.albedo = lerp(b.albedo, float3(.80, .92, .97), inner * .45);
            b.transmissionFilter *= 1 - inner * .35;
            b.inclusion = saturate(b.inclusion + inner * .9);
        }
    }
    else if (_Element == 5)
    {
        // 우주에 뜬 층리 대지섬(Tools/Art/element_earth_island.py). 정점색 R .2 윗면·단구 윗면 / .5 층리면·뿌리·단구 절벽 /
        // .85 부유 자갈, B 층리 램프 열쇠(뿌리 끝 0 → 윗면 1). 발광 없이 공용 키라이트(_KeyLightGain)와 보조광이 명암을 만든다.
        // 층리 색 램프(sRGB → 선형): 사암 #D9B77E → 황토 #B07A3E → 적갈 이암 #6B3A22 → 뿌리 현무암 #2A211B.
        // 윗면은 마른 흙(Poly Haven brown_mud_dry, CC0)의 갈라진 틈을 현무암 그늘로, 흙 판을 사암·황토로 칠한다.
        // 높은 단구일수록 밝은 사암이라 62.5° 위에서도 단차가 명도 계단으로 읽힌다(Phase 2 폴리시).
        float h = saturate(input.detail.z) + .022 * sin(p.x * 9.0 + p.z * 7.0) + .03 * (DecayNoise(p * 14.0) - .5);
        float3 sandstone = float3(.693, .473, .202);
        float3 ochre = float3(.434, .195, .047);
        float3 mudstone = float3(.147, .042, .016);
        float3 basalt = float3(.023, .015, .011);
        float3 strata = lerp(basalt, mudstone, smoothstep(.46, .52, h));
        strata = lerp(strata, ochre, smoothstep(.645, .675, h));
        strata = lerp(strata, sandstone, smoothstep(.80, .83, h));
        // 한 층 안의 가는 퇴적 줄무늬와 표면 지도의 밝기 결
        float bedding = .86 + .14 * sin(h * 150.0 + sin(p.x * 11.0 + p.z * 5.0) * 2.0);
        float3 side = strata * bedding * (.72 + .56 * grain);
        // 윗면: brown_mud_dry 선형 휘도는 틈 ≈ .02, 흙 판 중앙값 ≈ .11이다. 틈은 현무암 그늘, 판은 사암·황토 반점으로 대비를 키운다.
        float plate = smoothstep(.035, .13, grain);
        // 단구 높이별 명도 계단: 바닥 윗면 황토 → 첫 단 사암 → 꼭대기 밝은 사암.
        float tier = smoothstep(.16, .25, p.y) * .55 + smoothstep(.26, .34, p.y) * .45;
        float3 soil = lerp(ochre * 1.1, sandstone * 1.2, saturate(.1 + .85 * tier + .4 * (DecayNoise(p * 9.0) - .5)));
        float rimShade = lerp(1.0, .72, smoothstep(.32, .55, length(p.xz)));
        // 윗면은 키라이트를 정면으로 받으므로 옆면 램프의 .48배 알베도로 둬 사암 테두리보다 조금 어둡게 유지한다.
        float3 topSoil = lerp(basalt * 1.4, soil * .48, plate) * (.8 + .5 * saturate(grain * 5.0)) * rimShade;
        float3 rock = lerp(basalt * 2.4, ochre, .22) * (.7 + .6 * grain);
        b.albedo = part < .35 ? topSoil : (part > .7 ? rock : side);
        // 피격: 흙이 부서져 마른 흙먼지가 이는 느낌(광택 없음).
        b.albedo = lerp(b.albedo, secondary * .8, hit * .15);
        b.roughness = clamp(.84 + .14 * mapRoughness, .8, .97);
        b.emission = 0;
    }
    else if (_Element == 6)
    {
        // 플라스마 구 방전. 가닥 관은 방전 채널, 중심 덩어리는 어두운 유리에 싸인 전극이다.
        //  - 채널 단면: 순백 HDR 코어 exp(-d²/σc²) + N2 청자색 코로나 exp(-d/σh) (Kim & Lin 2004의 코어·글로우 두 층).
        //  - 경로: floor(시계)를 시드로 한 중점 변위라 방전마다 경로가 바뀐다. 정점 단계의 프랙탈 변위가 큰 꺾임을 맡는다.
        //  - 시간: 6Hz×_Flow 재방전, 방전 뒤 exp(-k·경과) 잔광. 새 방전은 뿌리에서 끝으로 번진다.
        // LOD: 전투(detail 0)는 주 채널만, 코어 폭을 픽셀 1.5개 이상으로 유지한다.
        //      근접(detail 1)은 관 안의 지그재그 경로, 가늘고 어두운 곁가지 2개(Lichtenberg), 전극 유리의 우주 반사.
        float detail = saturate(_LegionElementDetail);
        float strand = step(.5, part);
        float clock = LightningStrikeClock(time + input.elementData.x, uv.x);
        float strike = floor(clock);
        float strength = .55 + .45 * LightningHash(strike * 1.37 + .2);
        float envelope = (.10 + .90 * exp(-LightningAfterglowDecay * frac(clock)) * strength) * (1.0 + .9 * pulse);
        const float3 coronaTint = float3(.48, .35, 1.35);
        const float coreHdr = 5.0;

        // 관 단면의 화면 가로 위치 s(-1~1): 기하 법선을 시선·관 방향에 모두 수직인 축에 투영한다.
        float3 shapeN = SafeNormalize(input.normal);
        float3 across = cross(view, input.tangent.xyz);
        float acrossLength = length(across);
        float s = acrossLength > .05 ? dot(shapeN, across / acrossLength) : sqrt(saturate(1.0 - facing * facing));
        float footprint = min(fwidth(s), 1.0);

        float path = LightningZigzag(uv.x, strike) * .38 * detail;
        float d = abs(s - path);
        float sigmaCore = max(lerp(.16, .09, detail), .9 * footprint);   // 반치폭 ≥ 1.5px
        float edgeFade = 1.0 - smoothstep(.8, 1.0, abs(s));
        float core = exp(-d * d / (sigmaCore * sigmaCore));
        float corona = exp(-d / .32) * edgeFade;

        float branchCore = 0, branchCorona = 0;
        [branch] if (detail > .01)
        {
            [unroll] for (int k = 0; k < 2; k++)
            {
                float seed = strike * 3.1 + k * 17.3;
                float start = .15 + .6 * LightningHash(seed);
                float run = max(uv.x - start, 0.0);
                float side = LightningHash(seed + 4.1) > .5 ? 1.0 : -1.0;
                float branchPath = path + side * run * 2.2 + .12 * LightningZigzag(uv.x * 2.0, seed) * saturate(run * 6.0);
                float alive = step(start, uv.x) * exp(-run * 5.0) * edgeFade * detail;
                float bd = abs(s - branchPath);
                float sigmaBranch = max(.05, .7 * footprint);
                branchCore += exp(-bd * bd / (sigmaBranch * sigmaBranch)) * alive;
                branchCorona += exp(-bd / .16) * alive;
            }
        }

        // 필라멘트가 유리 벽(가닥 끝)과 주 채널 마디(뿌리)에 닿는 접촉점이 밝다.
        float contact = smoothstep(.86, 1.0, uv.x) + .5 * smoothstep(.10, 0.0, uv.x);
        float3 strandLight = (coreHdr * (core + .35 * branchCore) + coronaTint * (1.25 * corona + .4 * branchCorona))
            * (1.0 + 1.6 * contact) * envelope * _EmissionStrength;
        float strandAlpha = saturate(core + .35 * branchCore + .85 * corona + .4 * branchCorona) * (.35 + .65 * saturate(envelope));

        // 전극: 어두운 유리 Fresnel 테두리(근접만 우주 반사) 속에서 채널 뿌리가 모인 중심이 달아오른다.
        float glassFresnel = .04 + .96 * pow(1.0 - facing, 5.0);
        float3 glass = float3(.010, .012, .020);
        [branch] if (detail > .01)
            glass = lerp(glass, ElementSpaceRadiance(reflect(-view, normal), input.world, 900.0, float3(.80, .75, 1.0)), detail);
        float3 electrode = (coreHdr * .6 * pow(facing, 10.0) + coronaTint * 1.1 * pow(facing, 2.5)) * envelope * _EmissionStrength;
        float3 electrodeLight = glass * glassFresnel + electrode;
        float electrodeAlpha = saturate(.12 + .5 * glassFresnel + .6 * pow(facing, 2.5) * saturate(envelope));

        // 블렌딩이 알파를 곱하므로 빛의 양을 알파로 나눠 둔다(가산 발광과 같은 결과, 배경은 덜 가린다).
        float lightAlpha = lerp(electrodeAlpha, strandAlpha, strand);
        b.albedo = 0;
        b.emission = lerp(electrodeLight, strandLight, strand) / max(lightAlpha, .05);
        b.alpha *= lightAlpha;
        b.roughness = .90;
    }
    else if (_Element == 7)
    {
        LightStarBody(input, view, time, b);
    }
    else if (_Element == 8)
    {
        float prism = step(.4,part);
        float growth = p.y*4.8 + p.x*1.65 - p.z*1.3+.075*sin(p.z*12);
        float zone = smoothstep(.22,.77,frac(growth));
        float ghost = BodyBands(growth+.13,.038);
        float inclusion = ghost*smoothstep(.02,.70,sin(p.x*18+p.y*10)*cos(p.z*9));
        float3 amethyst = lerp(primary*.49,lerp(primary,secondary,.34),zone);
        // 모암은 어두운 흑요석으로 눌러 자수정 기둥이 돋보이게 한다.
        b.albedo = lerp(surface*float3(.075,.060,.105),amethyst+inclusion*float3(.15,.10,.19),prism);
        // 상시 시머는 CrystalOptics가 맡고, 여기서는 피격 순간의 성장 띠만 번쩍인다.
        b.emission = prism*secondary*ghost*hit*.3*_EmissionStrength;
        b.roughness = lerp(.34,clamp(mapRoughness*.69,.035,.22),prism);
        b.alpha = lerp(1,b.alpha,prism);
        b.thicknessScale = 1.45-.42*zone;
        b.transmissionFilter = .73-.26*zone;
        b.reflectedEdgeWeight = prism*.60;
    }
    else if (_Element == 9)
    {
        // 붕괴: 두껍고 각진 탄화 현무암 파쇄암이 깊은 균열 속 우라늄 핵을 감싼다(시안 "DECAY — Deep Fracture Glow").
        // part=COLOR.r(핵 .95 / 파쇄암 .2 / 파편 .4).
        // COLOR.b=균열 근접도: 안쪽 균열벽·핵을 마주보는 면 .6~1, 바깥 껍질은 균열 가장자리 .25 → 멀어질수록 0.
        // 빛은 깊은 틈에만 있다: 핵 중심 순백-백녹 → 안쪽 벽 네온 라임 → 짙은 에메랄드(#0A8A24) 반사광 → 어두운 암석.
        // 바깥 껍질에는 무늬 선을 그리지 않고 균열 모서리에만 아주 약한 에메랄드 반사광을 둔다(Phase 2 반려 수정).
        float unitPhase = input.elementData.x;
        // 정점 단계의 핵 고동과 같은 주파수로 숨 쉬고, 핵분열의 잔떨림을 얹는다.
        float fission = .9 + .12 * sin(time * 2.4 + unitPhase) + .05 * sin(time * 11.3 + unitPhase * 3) * sin(time * 4.7);
        const float3 whiteGreen = float3(1.9, 2.8, 1.7);
        const float3 emerald = float3(.0030, .254, .0168);   // #0A8A24 (선형)
        float3 lime = secondary * 1.6;
        if (part > .75)
        {
            b.albedo = 0;
            // 가장자리는 네온 라임, 시선을 마주보는 중심은 눈부신 백녹. 비율 보존 상한 3.0으로 녹색 기운을 지킨다.
            b.emission = ClampHuePreserving(lerp(lime * 1.3, whiteGreen, pow(facing, 1.4))
                * fission * _EmissionStrength * (1 + .4 * pulse), 3.0);
            b.roughness = .9;
        }
        else
        {
            float corrosion = smoothstep(.42, .64, DecayFbm(p * 4.2 + input.detail.y * 7));
            // 암회색 탄화 현무암 톤을 지킨다. 녹 무늬는 조금만 섞고, 알베도 하한으로 칠흑 구멍이 되지 않게 한다.
            // 공용 키라이트를 받으므로 알베도를 낮춰 어두운 탄화 현무암(선형 약 .04~.10)으로 둔다.
            // 2차 반려 수정: 시안보다 약간 밝게 뜨던 암회색을 소폭 눌렀다(알베도 ×.8, 하한 .025 → .016).
            b.albedo = max(lerp(grain * float3(.24, .23, .228), surface * float3(.88, .36, .22), corrosion * .55) * primary, .016);
            b.roughness = clamp(lerp(.66, .95, corrosion) + .25 * (mapRoughness - .8), .5, .98);
            float shell = saturate(input.detail.z);
            float mottle = .75 + .5 * DecayNoise(p * 19 + 2.7);
            // 핵 고동이 안에서 밖으로 최대 0.3초 늦게 번진다.
            float lagged = time - .3 * _Flow * saturate(length(p) / .6);
            float echo = .9 + .12 * sin(lagged * 2.4 + unitPhase) + .05 * sin(lagged * 11.3 + unitPhase * 3) * sin(lagged * 4.7);
            float3 glow;
            if (shell >= .5)
            {
                // 안쪽 균열벽: depth 0(바깥 모서리) → 1(핵 쪽 깊은 곳). 핵에서 멀어질수록 급격히 어두워진다.
                float depth = saturate((shell - .6) / .4);
                float3 wall = lerp(emerald * .55, lime, smoothstep(.20, .70, depth));
                wall = lerp(wall, whiteGreen, smoothstep(.85, 1.0, depth));
                glow = wall * (.30 + .70 * pow(depth, 1.5)) * mottle * echo;
            }
            else
                // 바깥 껍질: 균열 바로 옆(B .18~.25)에만 짙은 에메랄드 반사광. 나머지는 발광 0.
                glow = emerald * .25 * smoothstep(.18, .25, shell) * echo;
            b.emission = ClampHuePreserving(glow * _EmissionStrength * (1 + .5 * pulse), 3.0);
        }
    }
    else if (_Element == 10)
    {
        DarkMatterBody(input, view, time, b);
    }
    else if (_Element == 11)
    {
        GravityBody(input, view, time, b);
    }
    else if (_Element == 12)
    {
        MagnetismBody(input, normal, view, time, b);
    }
    else
    {
        // 생명(꽃): Leaf001 CC0 잎맥 위에 에메랄드 잎, 반투과 코랄 꽃잎, 황금 꽃술을 얹는다.
        LifeSurface(part, input.detail.z, surface, b.albedo, b.emission);
        float edge = pow(1 - facing, 2);
        if (part < .35)
        {
            b.emission += float3(.03, .26, .14) * edge;
            b.roughness = clamp(mapRoughness * .7 + .12, .3, .65);
        }
        else if (part < .75)
        {
            b.emission += float3(.9, .36, .34) * edge * .6;
            b.roughness = .58;
        }
        else
        {
            // 꽃가루 알갱이의 명암과 느린 호흡 맥동.
            b.emission *= (.8 + .35 * DecayNoise(p * 55)) * (.95 + .1 * sin(time * 1.9 + input.elementData.x));
            b.roughness = .75;
        }
        b.emission *= _EmissionStrength * (1 + .4 * pulse);
    }
    return b;
}

// 우주 전장의 반사 환경: 거의 검은 하늘, 약한 성운빛, 빅뱅 방향의 매우 밝은 점광원.
// 스튜디오 HDR 큐브맵은 우주에서 넓은 회색 막이 되므로 얼음에는 쓰지 않는다.
// 얼음·물·수정이 같은 환경 모델을 공유한다. backlightColor는 빅뱅 점광원의 반사 색조다.
float3 ElementSpaceRadiance(float3 direction, float3 positionWS, float sharpness, float3 backlightColor)
{
    float3 sky = float3(.010, .016, .026) * (1.0 + .6 * saturate(direction.y));
    float gain = _LegionBacklightSource.w;
    [branch] if (gain <= 0.0) return sky;
    float3 toSource = _LegionBacklightSource.xyz - positionWS;
    float distanceMeters = max(.001, length(toSource));
    float wave = LegionBurstWave(_LegionBacklightWave.w, distanceMeters, _LegionBacklightWave.x, _LegionBacklightWave.y);
    float energy = (saturate(_LegionBacklightWave.z) + wave) / (1.0 + .00065 * distanceMeters);
    float aligned = saturate(dot(direction, toSource / distanceMeters));
    // 날카로운 점(태양처럼 작은 원반)과 넓은 산란 꼬리
    float lobe = pow(aligned, sharpness) * 30.0 + pow(aligned, 24.0) * .04;
    return sky + backlightColor * lobe * energy * gain;
}

float3 IceSpaceRadiance(float3 direction, float3 positionWS, float sharpness)
{
    return ElementSpaceRadiance(direction, positionWS, sharpness, float3(.55, .86, 1.0));
}

// ---------------------------------------------------------------------------
// 사실풍 얼음 광학. 한 패스 근사(Nivfors 2007 "Rendering Realistic Ice Objects",
// Barré-Brisebois & Bouchard GDC 2011의 두께 기반 투과를 참고).
//  - 굴절: 굴절률 1.31로 꺾인 시선을 화면 공간 장면 색에서 읽는다. 근접에서만 색 분산.
//  - 흡수: Beer–Lambert. 얇은 칼날을 비스듬히 볼수록 경로가 길어져 푸르게 짙어진다.
//  - 반사: Schlick Fresnel(F0≈0.018)로 환경 HDR 반사와 주광 GGX 하이라이트를 더한다.
//  - 내부 전반사: 윤곽 쪽에서 빛이 갇혀 가장자리가 밝게 빛난다.
//  - 균열·기포·서리는 흰 산란체로 투과를 가리고 주변광을 흩뜨린다.
// 반환 색은 배경을 포함하므로 알파 1로 그린다.
float3 IceOptics(float3 positionWS, float4 positionCS, float3 normal, float3 shapeNormal, float3 view,
    float inclusion, float frost, float pulse, float3 ambient)
{
    const float eta = 1.0 / 1.31;
    float cosine = saturate(abs(dot(normal, view)));
    float shapeCosine = saturate(abs(dot(shapeNormal, view)));
    float fresnel = .018 + .982 * pow(1.0 - cosine, 5.0);
    float roughness = lerp(.035, .30, frost * .4);

    // 굴절: 꺾인 방향과 원래 시선의 차이를 화면에 투영해 뒤 배경을 비튼다.
    float3 refracted = refract(-view, normal, eta);
    float2 bend = TransformWorldToViewDir(refracted - (-view)).xy;
    float2 screen = GetNormalizedScreenSpaceUV(positionCS);
    float2 offset = bend * _Distortion * 3.2;
    float3 behind;
    [branch] if (_LegionElementDetail > .01)
    {
        // 파장별 굴절률 차이로 가장자리에 무지개 번짐이 생긴다.
        float spread = .09 * _LegionElementDetail;
        behind.r = SampleSceneColor(saturate(screen + offset * (1.0 - spread))).r;
        behind.g = SampleSceneColor(saturate(screen + offset)).g;
        behind.b = SampleSceneColor(saturate(screen + offset * (1.0 + spread))).b;
    }
    else behind = SampleSceneColor(saturate(screen + offset));

    // 흡수: 칼날 두께(약 0.12m)를 비스듬한 시선의 경로 길이로 늘린다.
    float path = .12 / max(shapeCosine, .22);
    float3 sigma = (1.0 - saturate(_BaseColor.rgb)) * _Absorption * 2.6;
    float3 transmittance = exp(-sigma * path);
    // 맑은 얼음은 확산 반사가 거의 없다. 서리는 아주 약하게만, 균열·기포에서만 빛을 흩뜨린다.
    float scatterMask = saturate(inclusion * .6 + frost * .03);
    float3 transmitted = behind * transmittance * (1.0 - scatterMask * .8);

    // 반사: 환경 HDR과 주광 하이라이트
    float3 reflectDir = reflect(-view, normal);
    float3 environment = IceSpaceRadiance(reflectDir, positionWS, lerp(900.0, 60.0, roughness * 3.0));
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float3 halfDir = SafeNormalize(mainLight.direction + view);
    // 얼음 면은 매끈하지만 미세한 녹은 자국이 있어 주광 하이라이트는 반사보다 조금 넓게 퍼진다.
    float glossRoughness = lerp(.11, .35, frost * .4);
    float a2 = glossRoughness * glossRoughness; a2 *= a2;
    float nh = saturate(dot(normal, halfDir));
    float ggx = a2 / max(PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0), 1e-5);
    float3 highlight = mainLight.color * mainLight.shadowAttenuation * _IceLightGain * min(ggx, 60.0)
        * saturate(dot(normal, mainLight.direction)) * .25;
    float3 reflection = (environment + highlight) * fresnel;

    // 내부 전반사: 윤곽 쪽에서 갇힌 빛이 청백색으로 새어 나온다. 안쪽 반사 방향의 우주광과 주광을 읽는다.
    float3 internalDir = reflect(refracted, -normal);
    float3 trapped = IceSpaceRadiance(internalDir, positionWS, 220.0)
        + mainLight.color * mainLight.shadowAttenuation * _IceLightGain * pow(saturate(dot(internalDir, mainLight.direction)), 24.0) * 2.0;
    float edge = pow(1.0 - shapeCosine, 4.0);
    float3 totalInternal = trapped * edge * float3(.55, .82, 1.0) * .45;

    // 부피 산란(단일 산란 근사): 얼음 속 미세 기포가 주광을 흩뜨려, 두꺼운 곳일수록 푸르게 빛난다.
    // 산란량 = 1-exp(-σs·경로), 위상 함수는 전방 산란(g≈.55)과 등방 산란을 섞는다.
    float scatterDepth = 1.0 - exp(-1.9 * path);
    float forward = dot(-view, mainLight.direction);
    float phase = .22 + .78 * pow(saturate(.5 + .5 * forward), 3.0);
    // 우주 전장의 주광은 약하다(프리팹 방향광 0.15). 얼음 면 명암이 읽히도록 인스펙터 배율로 반응을 키운다.
    float3 lightIn = mainLight.color * mainLight.shadowAttenuation * _IceLightGain;
    // 산란 색은 인스펙터의 흰 정도로 청색에서 청백색으로, 밝기는 _IceBrightness로 조절한다.
    float3 scatterTint = lerp(float3(.30, .62, .95), float3(.78, .90, 1.0), _IceWhiteness);
    // 면마다 명암이 달라야 입체로 읽힌다: 주광을 향한 면은 표면 가까이에서 산란해 밝고, 등진 면은 어둡다.
    // 위를 향한 면은 하늘빛을 더 받는다. 시선·광원 각도만 쓰면 모든 면이 같은 밝기가 되어 평면처럼 보인다.
    float facetLight = .06 + .94 * pow(saturate(dot(shapeNormal, mainLight.direction) * .6 + .4), 3.0);
    float facetSky = .55 + .45 * saturate(shapeNormal.y * .5 + .5);
    float3 volume = (lightIn * phase * facetLight + ambient * .35 * facetSky) * scatterDepth * scatterTint
        * (.55 + .45 * transmittance) * _IceBrightness;
    // 광원을 향해 볼 때: 굴절된 시선이 광원과 맞으면 투과광이 밝게 비친다.
    float3 shine = lightIn * pow(saturate(dot(refracted, mainLight.direction)), 20.0) * transmittance * .8;

    // 균열·기포·서리: 주광과 주변광을 흩뜨리는 흰 산란체. 피격 순간에는 균열이 더 밝다.
    float diffuse = saturate(dot(normal, mainLight.direction) * .5 + .5);
    float3 scatterLight = ambient + lightIn * diffuse * .6;
    float3 scattered = float3(.78, .9, .97) * scatterLight * scatterMask * (.25 + .9 * pulse);

    // 모서리 반짝임: 평평한 면이 꺾이는 곳(화면 미분으로 법선이 급히 바뀌는 곳)이 가늘게 빛난다.
    float crease = saturate(length(fwidth(shapeNormal)) * 2.5 - .15);
    float3 glint = crease * (lightIn * (.35 + .65 * diffuse) * .5 + float3(.2, .3, .4) * edge) * float3(.8, .92, 1.0);

    // 표면의 미세한 긁힘·녹은 자국이 주광을 약하게 확산 반사해 면의 방향을 드러낸다.
    float3 sheen = lightIn * saturate(dot(shapeNormal, mainLight.direction)) * float3(.55, .7, .8) * .09 * _IceBrightness;

    return (transmitted + volume + shine) * (1.0 - fresnel) + reflection + totalInternal + scattered + glint + sheen;
}

// 빅뱅 역광이 물방울에 비칠 때의 색조(거의 흰 빛).
static const float3 WaterBacklightTint = float3(.92, .96, 1.0);

// 셰이더 그래프 Scene Color 노드와 같은 규약(정점 positionNDC)으로 세계 좌표를 장면 색 UV에 투영한다.
float2 WaterSceneUV(float3 positionWS)
{
    float4 clip = TransformWorldToHClip(positionWS);
    float4 ndc = clip * .5;
    float2 uv = float2(ndc.x, ndc.y * _ProjectionParams.x) + ndc.w;
    return saturate(uv / max(clip.w, 1e-5));
}

// ---------------------------------------------------------------------------
// 사실풍 무중력 물방울 광학. 교과서 공식(Snell, Fresnel–Schlick, Beer–Lambert, 직선–구 교차)만 쓴다.
//  - 볼 렌즈: 굴절률 1.333의 구. 앞면 굴절 → 구 안 현을 해석적으로 따라 출구 → 출구 굴절 →
//    출구 광선이 렌즈 뒤 배경에 닿는 점을 화면에 투영한다. 초점(중심에서 약 2R) 너머 배경은 뒤집혀 작게 보인다.
//  - 반사: 우주 환경(검은 하늘 + 빅뱅 점광원) Fresnel(F0≈0.02) 반사, 주광 GGX(거칠기≈0.02) 점 하이라이트,
//    방울 뒷면 내부 반사의 약한 2차 점.
//  - 집광: 출구 광선이 광원을 향하는 곳(광원 반대편 가장자리)이 초승달·점으로 밝다.
//  - 흡수: 해석적 현 길이로 Beer–Lambert. 상수 자체발광 없음, 피격 순간에만 약한 산란.
// LOD: 전투(detail 0)는 출구 굴절을 "입구 편향 × 2"로 근사한 장면 색 1회 샘플.
//      근접(detail 1)은 정확한 출구 굴절, R/G/B 3회 샘플의 약한 분산, 내부 공기 방울, 모세관 잔물결 법선.
// droplet = (해석적 구 중심 세계 좌표, 세계 반지름). 반환 색은 배경을 포함하므로 알파 1로 그린다.

// 구면 방향 위의 간섭 무늬: 서로 비튼 세 사인파의 합이 0을 지나는 곳이 가는 빛 그물이 된다(자체 구현).
float WaterCausticNet(float3 d, float time)
{
    float3 q = d + .35 * sin(d.yzx * 1.7 + time * float3(.9, -.7, .8));
    float v = sin(q.x + time) + sin(q.y - time * .8) + sin(q.z + time * .6);
    float net = 1.0 - saturate(abs(v) * .8);
    return net * net * net;
}

float3 WaterOptics(float3 positionWS, float4 droplet, float3 mappedNormal, float3 meshNormal, float3 view,
    float hit, float3 ambient)
{
    const float n = 1.333;
    const float eta = 1.0 / 1.333;
    float detail = saturate(_LegionElementDetail);
    float3 center = droplet.xyz;
    float3 ray = -view;

    // 시선과 해석적 구의 앞 교점. 구 밖으로 튀어나온 물마루·위성 방울은 그 점을 지나는 구로 키워 끊김을 없앤다.
    float3 oc = positionWS - center;
    float radius = max(droplet.w, length(oc));
    float b = dot(oc, ray);
    float h = sqrt(max(b * b - (dot(oc, oc) - radius * radius), 0.0));
    float3 entry = positionWS + ray * (-b - h);
    float3 sphereNormal = normalize(entry - center);

    // 정점 진동이 기울인 법선과, 근접에서만 아주 약한 모세관 잔물결(법선 맵)을 구 법선에 섞는다.
    float3 surfaceNormal = SafeNormalize(lerp(meshNormal, mappedNormal, .3 * detail));
    surfaceNormal *= dot(surfaceNormal, sphereNormal) < 0.0 ? -1.0 : 1.0;
    float3 normal = SafeNormalize(lerp(sphereNormal, surfaceNormal, .35));
    normal = SafeNormalize(normal - view * min(0.0, dot(normal, view)));

    float cosine = saturate(dot(normal, view));
    float fresnel = .02 + .98 * pow(1.0 - cosine, 5.0);

    // 앞면 굴절 후 구 안의 현: |entry + inside·s - center| = R 의 큰 근.
    float3 inside = refract(ray, normal, eta);
    float3 ocEntry = entry - center;
    float b1 = dot(inside, ocEntry);
    float chord = max(-b1 + sqrt(max(b1 * b1 - (dot(ocEntry, ocEntry) - radius * radius), 0.0)), 0.0);
    float3 exitPoint = entry + inside * chord;
    float3 exitNormal = normalize(exitPoint - center);

    // 전투: 구의 대칭으로 출구 편향은 입구 편향의 약 두 배다.
    float3 outward = normalize(2.0 * inside - ray);
    [branch] if (detail > .01)
    {
        float3 exact = refract(inside, -exitNormal, n);
        if (dot(exact, exact) < 1e-4) exact = reflect(inside, exitNormal);
        outward = normalize(lerp(outward, exact, detail));
    }

    Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float3 lightIn = mainLight.color * mainLight.shadowAttenuation;
    float3 toLight = mainLight.direction;
    float3 environment = ElementSpaceRadiance(reflect(ray, normal), positionWS, 1400.0, WaterBacklightTint);

    // Beer–Lambert: 경로는 해석적 현 길이(반지름 단위, 0~2). _BaseColor의 보색만큼 흡수해 양식화된 청록이 된다.
    float3 sigma = (1.0 - saturate(_BaseColor.rgb)) * _Absorption;
    float3 transmittance = exp(-sigma * (chord / radius) * .75);

    // 볼 렌즈 상: 출구 광선이 렌즈 뒤 배경(반지름 × _WaterLensDepth)에 닿는 점의 장면 색.
    float2 lensUV = WaterSceneUV(exitPoint + outward * radius * _WaterLensDepth);
    float3 behind;
    float3 bubbleGlint = 0;
    [branch] if (detail > .01)
    {
        // 물의 분산은 얼음보다 작아(아베수 ≈55) 퍼짐을 약하게 둔다. 파랑이 더 꺾인다.
        float2 base = WaterSceneUV(positionWS);
        float2 offset = lensUV - base;
        float spread = .035 * detail;
        behind.r = SampleSceneColor(saturate(base + offset * (1.0 - spread))).r;
        behind.g = SampleSceneColor(lensUV).g;
        behind.b = SampleSceneColor(saturate(base + offset * (1.0 + spread))).b;

        // 내부 공기 방울: 굴절된 시선을 따라 세 깊이를 들여다본다(얼음의 interior mapping과 같은 방식).
        // ponytail: 기포 좌표는 세계 방향 기준이라 몸체 자전을 따라 돌지 않는다. 눈에 띄면 물체 회전을 varying으로 넘긴다.
        float3 q0 = ocEntry / radius;
        float bubbles = 0;
        float cover = 0;
        [unroll] for (int layer = 1; layer <= 3; layer++)
        {
            float3 cellQ = (q0 + inside * (.28 * layer)) * 6.0;
            float3 cell = floor(cellQ);
            float3 jitter = frac(sin(float3(dot(cell, float3(127.1, 311.7, 74.7)), dot(cell, float3(269.5, 183.3, 246.1)),
                dot(cell, float3(113.5, 271.9, 124.6)))) * 43758.5453);
            float r = length(frac(cellQ) - (.25 + .5 * jitter)) / (.07 + .08 * jitter.y);
            float keep = step(.88, jitter.z) * step(dot(cellQ, cellQ), 30.6);   // 단위 구 안(0.85 × 36)
            // 공기–물 경계의 전반사로 기포 테두리가 은빛으로 빛난다.
            bubbles = max(bubbles, keep * smoothstep(.55, .9, r) * (1.0 - smoothstep(.9, 1.0, r)) * (1.2 - .2 * layer));
            cover = max(cover, keep * (1.0 - smoothstep(.9, 1.0, r)));
        }
        bubbleGlint = (environment * 4.0 + lightIn * .9 + ambient * .4 + .06) * bubbles * detail * float3(.9, .95, 1.0);
        transmittance *= 1.0 - cover * .3 * detail;
    }
    else behind = SampleSceneColor(lensUV);

    // 주광의 날카로운 점 반사. 전투 화면의 작은 몸체에서는 깜빡이지 않게 조금 넓힌다.
    float roughness = lerp(.06, .02, detail);
    float a2 = roughness * roughness; a2 *= a2;
    float3 halfDir = SafeNormalize(toLight + view);
    float nh = saturate(dot(normal, halfDir));
    float d = nh * nh * (a2 - 1.0) + 1.0;
    float ggx = a2 / max(PI * d * d, 1e-12);
    float specularFresnel = .02 + .98 * pow(1.0 - saturate(dot(view, halfDir)), 5.0);
    float3 highlight = lightIn * min(ggx * specularFresnel * .25, 48.0) * saturate(dot(normal, toLight));

    // 뒷면 내부 반사: 방울 안 시선이 뒷면에서 되돌아 광원·역광을 비추는 약한 2차 점.
    float3 bounced = reflect(inside, exitNormal);
    float innerFresnel = .02 + .98 * pow(1.0 - saturate(dot(inside, exitNormal)), 5.0);
    float3 secondary = (lightIn * pow(saturate(dot(bounced, toLight)), 260.0) * 12.0
        + ElementSpaceRadiance(bounced, positionWS, 500.0, WaterBacklightTint)) * innerFresnel * transmittance;

    // 역광 집광: 구를 지난 빛은 광원 반대편에서 모인다. 출구 광선이 주광·빅뱅 역광을 향하는 곳이 초승달·점으로 밝다.
    float3 caustic = (lightIn * pow(saturate(dot(outward, toLight)), 28.0) * 2.5
        + ElementSpaceRadiance(outward, positionWS, 60.0, WaterBacklightTint) * .12) * transmittance;

    // 피격 순간에만 방울 속이 흔들려 빛을 약하게 흩뜨린다.
    float3 scattered = float3(.55, .82, .92) * (ambient * .25 + lightIn * .5) * hit * .35;

    float3 transmitted = behind * transmittance;

    // 어두운 우주를 등지면 굴절만으로는 까만 공이 되므로, 약한 청록 투과광·백청 림·공용 키라이트의 날카로운 점 반사로
    // 물구슬을 드러낸다. 코스틱 그물은 근접(LOD0)에서만 은은하게 둔다. 밝기는 재질의 _EmissionStrength로 조절한다.
    float clock = _Time.y * 1.35;
    float net = 0;
    [branch] if (detail > .01)
        net = detail * (WaterCausticNet(exitNormal * 7.0, clock) + .65 * WaterCausticNet(sphereNormal.zxy * 12.5, -clock * 1.3));
    float rim = 1.0 - cosine;
    rim *= rim * sqrt(rim);
    // Blinn 지수 100(전투)~400(근접): 전투 화면 물방울에서 2~3px 크기의 점 반사가 된다.
    float gloss = pow(saturate(dot(normal, SafeNormalize(ElementKeyDir() + view))), lerp(100.0, 400.0, detail));
    float3 glow = (float3(.012, .15, .21) * (.45 + .55 * cosine)
        + float3(.10, .95, 1.15) * net * (.35 + .65 * cosine) * .35
        + float3(.62, .90, 1.10) * rim * .6) * _EmissionStrength
        + ElementKeyColor() * gloss * 2.6;

    return (transmitted + caustic + secondary) * (1.0 - fresnel) + environment * fresnel + highlight + scattered + bubbleGlint + glow;
}

// ---------------------------------------------------------------------------
// 사실풍 결정(자수정) 광학. 석영(n=1.55) 볼록 육각 기둥 안을 해석적으로 추적한다
// (Voelker & Hamann 2012 "Real-Time Rendering of Cut Diamonds"의 볼록 다면체 내부 추적을 육각 기둥으로 줄였다).
//  - 패싯: 화면 미분 cross(ddx, ddy)로 평면 법선을 다시 만들어, 이웃 면이 서로 다른 것을 칼같이 반사한다.
//  - 기둥 틀: c-축(UV3), 높이 비율(UV2.x), 반경 비율(UV2.y), 원주 좌표(UV0.x)와 그 표면 기울기로
//    축까지 거리(apothem)·전체 높이·현재 점의 기둥 안 위치를 복원한다.
//  - 내부: 측면 6 + 육각뿔 6 + 바닥 1 평면과 교차해 출구를 찾고, 출구마다 Fresnel·전반사로 나가는 빛과 되돌아오는 빛을 나눈다.
//  - 흡수: Beer–Lambert. 경로 중점이 끝(첨탑) 쪽일수록 짙고, 가장 가까운 면까지 거리로 면에 평행한 성장 띠를 둔다.
//  - 반사: 우주 환경(검은 하늘 + 빅뱅 점광원)과 주광 GGX. 대부분의 면은 어둡고 광원에 맞는 면만 번쩍인다.
//  - 자수정 시머: 결정별 위상·시간·시야각에 따라 내부 핵과 몇몇 패싯이 HDR로 숨 쉬듯 반짝인다.
// LOD: 전투(detail 0)는 굴절 1샘플 + 내부 반사 1회 + 패싯 Fresnel 반짝임.
//      근접(detail 1)은 내부 반사 2회, R/G/B 3샘플의 약한 석영 분산(0.015), 내포물 베일, 기둥면 가로 줄무늬 법선.
// 반환 색은 배경을 포함하므로 알파 1로 그린다.
static const float CrystalIor = 1.55;
static const float CrystalF0 = .0465;            // ((1.55-1)/(1.55+1))²
static const float CrystalTipRatio = 1.75;       // 육각뿔 높이 / 육각 한 변 (Tools/Art/element_crystal_cluster.py 기준)
static const float CrystalNominalSide = .07;     // 화면 미분을 믿을 수 없을 때(면 경계·전투 줌) 쓰는 육각 한 변(m)
static const float CrystalBackdropDistance = .6; // 결정 뒤 배경까지의 가정 거리(m)
static const float3 CrystalBacklightTint = float3(.80, .55, 1.0);

// 표면 위에서 값의 기울기 벡터(Mikkelsen 2020 surface gradient). 크기는 1/길이 단위다.
float3 CrystalSurfaceGradient(float value, float3 dpx, float3 dpy, float3 n)
{
    float3 r1 = cross(dpy, n), r2 = cross(n, dpx);
    float det = dot(dpx, r1);
    det = abs(det) < 1e-14 ? 1e-14 : det;
    return (ddx(value) * r1 + ddy(value) * r2) / det;
}

// 기둥 국소 좌표(x: 진입 면 바깥, y: 원주 방향, z: c-축, 원점은 현재 높이의 축 위)에서 육각뿔 면 법선의 (xy 배율, z).
float2 CrystalTipNormal(float apothem, float tipHeight)
{
    return float2(tipHeight, apothem) * rsqrt(tipHeight * tipHeight + apothem * apothem);
}

// 안쪽 광선이 빠져나가는 첫 면까지의 거리와 그 면의 바깥 법선.
float CrystalExit(float3 q, float3 d, float apothem, float tipHeight, float zApex, float zBase, out float3 exitNormal)
{
    float2 tipN = CrystalTipNormal(apothem, tipHeight);
    float best = 1e4;
    exitNormal = float3(0, 0, -1);
    if (d.z < -1e-4) best = (zBase + q.z) / -d.z;
    [unroll] for (int k = 0; k < 6; k++)
    {
        float2 c;
        sincos(k * (PI / 3.0), c.y, c.x);
        float den = dot(d.xy, c);
        float t = den > 1e-4 ? (apothem - dot(q.xy, c)) / den : 1e4;
        if (t < best) { best = t; exitNormal = float3(c, 0); }
        float3 m = float3(c * tipN.x, tipN.y);
        den = dot(d, m);
        t = den > 1e-4 ? (zApex * m.z - dot(q, m)) / den : 1e4;
        if (t < best) { best = t; exitNormal = m; }
    }
    return max(best, 0.0);
}

// 가장 가까운 결정 면까지의 거리. 성장 띠가 면에 평행하게 놓인다.
float CrystalFaceDistance(float3 q, float apothem, float tipHeight, float zApex)
{
    float2 tipN = CrystalTipNormal(apothem, tipHeight);
    float nearest = 1e4;
    [unroll] for (int k = 0; k < 6; k++)
    {
        float2 c;
        sincos(k * (PI / 3.0), c.y, c.x);
        nearest = min(nearest, apothem - dot(q.xy, c));
        nearest = min(nearest, (zApex - q.z) * tipN.y - dot(q.xy, c) * tipN.x);
    }
    return max(nearest, 0.0);
}

// 한 구간의 Beer–Lambert 투과율. 끝 쪽이 짙고(색중심이 첨탑 성장 구역에 몰림) 면 평행 띠가 농도를 흔든다.
float3 CrystalSegmentTransmittance(float3 q, float3 d, float t, float3 sigma, float apothem, float tipHeight,
    float zApex, float height, float totalHeight)
{
    float3 mid = q + d * (t * .5);
    float tipward = smoothstep(.15, 1.0, saturate(height + mid.z / totalHeight));
    float zoning = .5 + .5 * cos(CrystalFaceDistance(mid, apothem, tipHeight, zApex) / apothem * 15.708);
    return exp(-sigma * lerp(.3, 1.8, tipward) * (.8 + .4 * zoning) * t);
}

// 안에서 밖으로 나갈 때의 Fresnel(Schlick, 바깥 각 기준). 굴절 방향이 없으면 전반사다.
float CrystalExitFresnel(float3 outDir, float3 exitNormal)
{
    return dot(outDir, outDir) < 1e-4 ? 1.0 : CrystalF0 + (1.0 - CrystalF0) * pow(1.0 - saturate(dot(outDir, exitNormal)), 5.0);
}

float3 CrystalOptics(float3 positionWS, float4 positionCS, float3 meshNormal, float3 view, float2 uv,
    float3 axisWS, float2 shape, float prismSeed, float hit, float3 ambient)
{
    float detail = saturate(_LegionElementDetail);

    // 1) 평면 패싯 법선과 표면 기울기. 미분은 모두 분기 밖에서 구한다.
    float3 dpx = ddx(positionWS), dpy = ddy(positionWS);
    float3 flatN = cross(dpy, dpx);
    float flatLength = length(flatN);
    flatN = flatLength > 1e-12 ? flatN / flatLength : meshNormal;
    flatN *= dot(flatN, meshNormal) < 0.0 ? -1.0 : 1.0;
    float3 gradU = CrystalSurfaceGradient(uv.x, dpx, dpy, flatN);
    float3 gradH = CrystalSurfaceGradient(shape.x, dpx, dpy, flatN);
    bool seam = fwidth(uv.x) > .08;

    // 2) 기둥 틀: 축, 진입 면 방향, 크기, 현재 점의 위치
    float3 axis = SafeNormalize(axisWS);
    float axial = dot(flatN, axis);
    float3 n0 = SafeNormalize(flatN - axis * axial);
    float3 b0 = cross(axis, n0);
    float3x3 toLocal = float3x3(n0, b0, axis);
    float gu = length(gradU);
    float sideLength = (seam || gu < 1e-3) ? CrystalNominalSide : clamp(1.0 / (6.0 * gu), .015, .3);
    float apothem = sideLength * .8660254;
    float tipHeight = CrystalTipRatio * sideLength;
    float gh = length(gradH);
    float totalHeight = gh > 1e-3 ? clamp(sqrt(saturate(1.0 - axial * axial)) / gh, .06, 1.5) : 6.0 * sideLength;
    bool tip = axial > .25;
    float radial = saturate(shape.y);
    float zApex = tip ? radial * tipHeight : max((1.0 - shape.x) * totalHeight, tipHeight);
    float zBase = shape.x * totalHeight;
    float lateralSign = dot(gradU, b0) < 0.0 ? -1.0 : 1.0;
    float3 q0 = float3(apothem * (tip ? radial : 1.0), lateralSign * (frac(uv.x * 6.0) - .5) * sideLength, 0);

    // 3) 근접: 기둥면(m면)의 가는 가로 줄무늬가 법선을 축 방향으로 흔든다. 끝면에는 없다.
    float3 N = flatN;
    [branch] if (detail > .01)
    {
        float ridge = dot(positionWS, axis) * 620.0;
        float fade = saturate(1.5 - fwidth(ridge) * .4) * (tip ? 0.0 : 1.0) * detail;
        N = SafeNormalize(N + axis * (.05 * cos(ridge) * fade));
    }

    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float3 lightIn = sun.color * sun.shadowAttenuation;
    float flashPower = lerp(70.0, 220.0, detail);
    float flashGain = lerp(14.0, 40.0, detail);

    // 4) 바깥 반사: 우주 환경과 주광의 날카로운 점. 전투 줌에서는 깜빡이지 않게 조금 넓힌다.
    float cosine = saturate(dot(N, view));
    float fresnel = CrystalF0 + (1.0 - CrystalF0) * pow(1.0 - cosine, 5.0);
    float3 environment = ElementSpaceRadiance(reflect(-view, N), positionWS, lerp(600.0, 1800.0, detail), CrystalBacklightTint);
    float roughness = lerp(.07, .025, detail);
    float a2 = roughness * roughness; a2 *= a2;
    float3 halfDir = SafeNormalize(sun.direction + view);
    float nh = saturate(dot(N, halfDir));
    float ggxD = nh * nh * (a2 - 1.0) + 1.0;
    float ggx = a2 / max(PI * ggxD * ggxD, 1e-12);
    float specularFresnel = CrystalF0 + (1.0 - CrystalF0) * pow(1.0 - saturate(dot(view, halfDir)), 5.0);
    float3 highlight = lightIn * min(ggx * specularFresnel * .25, 60.0) * saturate(dot(N, sun.direction));

    // 5) 굴절해 들어가 첫 출구까지. 출구에서 나간 빛은 결정 뒤 배경(장면 색)과 주광을 본다.
    // 실제 자수정은 황록(약 540nm)을 강하게 흡수해 적·청이 비슷하게 남는다. 재질에 계수가 있으면 그 값을 쓴다.
    float3 sigma = any(_CrystalSigma.rgb > 0.0) ? _CrystalSigma.rgb : (1.0 - saturate(_BaseColor.rgb)) * _Absorption * 6.0;
    float3 entryDir = mul(toLocal, refract(-view, N, 1.0 / CrystalIor));
    float3 dir = entryDir;
    float3 q = q0;
    float3 exitN;
    float t = CrystalExit(q, dir, apothem, tipHeight, zApex, zBase, exitN);
    float3 firstTransmittance = CrystalSegmentTransmittance(q, dir, t, sigma, apothem, tipHeight, zApex, shape.x, totalHeight);
    float3 throughput = (1.0 - fresnel) * firstTransmittance;
    q += dir * t;
    float3 outLocal = refract(dir, -exitN, CrystalIor);
    float inner = CrystalExitFresnel(outLocal, exitN);
    float3 outWS = mul(outLocal, toLocal);
    float2 baseUV = WaterSceneUV(positionWS);
    float2 lensUV = WaterSceneUV(positionWS + mul(q - q0, toLocal) + outWS * CrystalBackdropDistance);
    float3 behind;
    [branch] if (detail > .01)
    {
        // 석영의 분산(약 0.013)은 얼음보다 훨씬 작아 가장자리에만 옅은 색 번짐이 남는다.
        float2 offset = lensUV - baseUV;
        float spread = .015 * detail;
        behind.r = SampleSceneColor(saturate(baseUV + offset * (1.0 - spread))).r;
        behind.g = SampleSceneColor(lensUV).g;
        behind.b = SampleSceneColor(saturate(baseUV + offset * (1.0 + spread))).b;
    }
    else behind = SampleSceneColor(lensUV);
    float3 transmitted = throughput * (1.0 - inner)
        * (behind + lightIn * pow(saturate(dot(outWS, sun.direction)), flashPower) * flashGain);
    throughput *= inner;
    dir = reflect(dir, exitN);

    // 6) 내부 반사: 전투 1회, 근접 2회. 이후 출구는 우주 환경과 주광만 읽는다.
    int bounces = detail > .01 ? 2 : 1;
    [unroll] for (int i = 0; i < 2; i++)
    {
        [branch] if (i < bounces)
        {
            t = CrystalExit(q, dir, apothem, tipHeight, zApex, zBase, exitN);
            throughput *= CrystalSegmentTransmittance(q, dir, t, sigma, apothem, tipHeight, zApex, shape.x, totalHeight);
            q += dir * t;
            outLocal = refract(dir, -exitN, CrystalIor);
            inner = CrystalExitFresnel(outLocal, exitN);
            outWS = mul(outLocal, toLocal);
            transmitted += throughput * (1.0 - inner) * (ElementSpaceRadiance(outWS, positionWS, 900.0, CrystalBacklightTint)
                + lightIn * pow(saturate(dot(outWS, sun.direction)), flashPower) * flashGain);
            throughput *= inner;
            dir = reflect(dir, exitN);
        }
    }
    // 갇힌 빛은 몸속을 더 돌다 흡수되므로 주변광만 약하게 남긴다.
    float3 trapped = throughput * ambient * .3;

    // 7) 근접: 굴절 시선을 따라 세 깊이에서 아문 균열의 흰 베일을 찾는다(얼음의 interior mapping과 같은 방식).
    // 좌표는 면 번호만큼 돌려 기둥에 고정하므로 면 경계에서 끊기지 않고, 결정마다 위상(정점 G)으로 무늬가 다르다.
    float veil = 0;
    [branch] if (detail > .01)
    {
        float sn, cs;
        sincos(floor(frac(uv.x) * 6.0) * lateralSign * (PI / 3.0), sn, cs);
        float2x2 rotation = float2x2(cs, -sn, sn, cs);
        [unroll] for (int layer = 1; layer <= 3; layer++)
        {
            float3 v = q0 + entryDir * (apothem * .45 * layer);
            v.xy = mul(rotation, v.xy);
            v.z += zBase;
            v += prismSeed * float3(3.1, 1.7, 2.3);
            float sheetPhase = dot(v, float3(.62, .35, .70)) * 18.0 + .15 * sin(v.y * 40.0);
            float wisp = smoothstep(.25, .85, .5 + .5 * sin(v.x * 47.0 + v.z * 29.0) * cos(v.y * 38.0 - v.z * 21.0));
            veil = max(veil, BodyBands(sheetPhase, .05) * wisp * (1.15 - .25 * layer));
        }
        veil *= detail;
    }
    float3 veilLight = (ambient * .45 + lightIn * (.35 + .65 * saturate(dot(N, sun.direction))) + environment * 2.0)
        * veil * .3 * float3(.95, .92, 1.0);
    transmitted *= 1.0 - veil * .35;

    // 몸속의 약한 산란으로 어두운 하늘 앞에서도 자수정 몸체가 읽힌다. 피격 순간에만 조금 밝아진다.
    float3 absorbed = 1.0 - firstTransmittance;
    float3 body = _BaseColor.rgb * (ambient * .2 + lightIn * saturate(dot(N, sun.direction) * .5 + .5) * .35) * absorbed
        + _SecondColor.rgb * hit * .25 * absorbed;

    // 8) 자수정 발광: 면마다 다른 위상으로 반짝이고, 정면 내부는 보라-마젠타 핵, 모서리는 라벤더-흰색이다.
    float facetKey = frac(sin(dot(floor(flatN * 5.0 + .5), float3(127.1, 311.7, 74.7)) + prismSeed * 91.7) * 43758.5453);
    float breathe = .5 + .5 * sin(_Time.y * 1.6 + prismSeed * 6.2831853 + shape.x * 3.0);
    float glint = .5 + .5 * sin(_Time.y * 2.4 + facetKey * 6.2831853 + cosine * 11.0);
    glint *= glint; glint *= glint; glint *= glint;
    float heart = cosine * cosine * (1.0 - .6 * shape.x);
    float rim = 1.0 - cosine;
    rim *= rim;
    // 흰색은 주광 정반사 점(highlight)에만 남기고, 반짝임·림은 자홍-라벤더로 채도를 유지한 채 2.0으로 묶는다.
    float3 shimmer = ClampHuePreserving((lerp(float3(.20, .025, .55), float3(.75, .09, .95), heart) * (.22 + .45 * heart + .35 * breathe * heart)
        + float3(.88, .30, 1.10) * glint * step(.45, facetKey) * 1.5
        + float3(.70, .35, 1.0) * rim * .45) * _EmissionStrength, 2.0);

    return environment * fresnel + highlight + transmitted + trapped + veilLight + body + shimmer;
}

#endif
