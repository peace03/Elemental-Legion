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

// 대지 RNM(Barré-Brisebois & Hill 2012, 풀린 노멀 판): n1을 기준 노멀로, n2의 기울기를 n1 위로 재배향한다.
float3 EarthRnm(float3 n1, float3 n2)
{
    n1.z += 1;
    n2.xy = -n2.xy;
    return n1 * dot(n1, n2) / n1.z - n2;
}

// 대지 rev4 옆면 사진(Poly Haven excavated_soil_wall)은 선형 휘도가 .057~.124(중앙 .088)로 대비가 낮다.
// 윗면 brown_mud_dry(틈 .016 ~ 판 .25, 중앙 .108)와 같은 범위로 늘려 균열·결·캐비티 계산을 한 기준으로 쓴다.
float EarthSideLuma(float luma)
{
    return max(.11 + (luma - .088) * 3.0, .01);
}

// 대지 POM: 윗면은 brown_mud_dry diff 휘도(틈 ≈ .02 → 0 깊음, 흙 판 ≥ .12 → 1 표면), 옆면(rev4)은 흙 단면 사진의
// 늘린 휘도를 높이장으로 쓴다. 반복 경로라 기울기를 넘겨 mip을 고정한다.
static const int EarthPomSteps = 6;
static const float EarthPomDepth = .022;   // 높이장 1이 파고드는 깊이(m)
float EarthHeight(float2 uv, float2 gx, float2 gy, bool side)
{
    float3 lumaW = float3(.2126, .7152, .0722);
    float luma = side ? EarthSideLuma(dot(SAMPLE_TEXTURE2D_GRAD(_EarthSideTex, sampler_EarthSideTex, uv, gx, gy).rgb, lumaW))
        : dot(SAMPLE_TEXTURE2D_GRAD(_SurfaceTex, sampler_SurfaceTex, uv, gx, gy).rgb, lumaW);
    return saturate((luma - .02) / .10);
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
        // Phase 3: 잎은 짙은 에메랄드 #1E8A55(선형 .013, .254, .091)로 고정한다. 잎 지도는 밝기 결만 쓴다.
        // 붕괴의 네온 황록 #7CFF2A와 명도·색상(청록 쪽 150°)으로 확실히 갈린다.
        albedo = float3(.013, .254, .091) * (.55 + 1.6 * grain);
        emission = float3(.002, .022, .014);
    }
    else if (part < .75)
    {
        // 코랄-로즈에서 중심의 황금-복숭아빛으로. 잎 질감의 밝기가 가는 잎맥 음영이 된다.
        albedo = lerp(float3(.78, .13, .19), float3(1.0, .58, .24), smoothstep(.15, .9, core)) * (.75 + .9 * grain);
        emission = float3(.16, .035, .04) + float3(.85, .36, .12) * core * core;
    }
    else
    {
        // 황금 꽃술 #FFC34A(_SecondColor). 맥동 폭을 키운 만큼 기본 세기는 2.4 → 2.0으로 둔다.
        albedo = float3(.42, .25, .035);
        emission = _SecondColor.rgb * 2.0;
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
        // Phase 3 rev3 레이어드 태풍(Tools/Art/element_wind_vortex.py): ① 세로로 솟은 코어 깔때기(상단 중심에 어두운 눈 구멍) +
        // ② 코어와 반경·공전 속도가 분리된 바깥 나선 띠 4줄. ③ 다층 먼지 입자는 BodyParticles.cs가 그린다.
        // 층: elementData.y = 0 코어 깔때기, 1 바깥 나선 띠, .5 바깥 베일 띠(rev6, 아래 eyewall 가중치로 다룬다).
        // WindFlowNoise: R 위스피 밀도, G 침식, BA 소용돌이 flowmap. 추가 텍스처·드로우콜 없음.
        float h = input.elementData.x;
        float layer = input.elementData.y;
        float funnel = 1 - step(.25, layer);
        float outer = step(.75, layer);                 // 나선 비구름 팔
        float eyewall = (1 - funnel) * (1 - outer);
        float detailLod = saturate(_LegionElementDetail);
        float unitSeed = input.elementData.z + input.detail.y;
        // 코어 깔때기의 안쪽 벽(메시 법선이 축 바깥이라 시선과 반대인 뒷면): 위에서 눈 구멍으로 들여다보이는 부분이다.
        float innerWall = funnel * step(dot(SafeNormalize(input.normal), view), 0);

        // (1) 극좌표 소용돌이 이중 위상 플로우맵(Vlachos 2010 flowmap의 두 위상 삼각파 혼합).
        // 띠에 붙은 정지 좌표(local)의 극좌표에서 접선 회전(눈 쪽이 빠름, ω ∝ r^-0.7) + 안쪽 수렴(꼬리는 상승) 벡터장을 따라
        // 구름 결을 흘린다. 위상 T와 T + .5를 삼각파 가중치로 섞어 되감기는 순간이 보이지 않는다.
        float radius = max(length(p.xz), .02);
        float turn = atan2(p.z, p.x) * .15915494;   // -.5~.5
        float turnWrap = frac(turn);
        // Tarini(2012) 이음새 처리: 화면 미분이 작은 각도 좌표를 고른다. ×2(짝수)라 두 좌표가 정수만큼 달라 같은 텍셀이다.
        float angular = (fwidth(turn) <= fwidth(turnWrap) + 1e-6 ? turn : turnWrap) * 2;
        // rev3: 바깥 띠도 코어처럼 감아 오르는 나선이라 (방위, 높이) 좌표를 쓴다.
        // rev5: 띠가 코어 높이 전체를 위로 갈수록 시계로 감으므로 코어와 같은 방향으로 결을 비틀어 한 몸으로 돈다.
        float2 polar = float2(angular + h * .9, h * (funnel > .5 ? 1.6 : 2.2));
        float omega = .45 * pow(.6 / radius, .7) * (funnel > .5 ? 1.35 : 1.0);   // 코어가 더 빨리 돈다(띠와 시차)
        float2 velocity = float2(omega * .3183, funnel > .5 ? .32 : .18);
        const float flowCycle = 1.6;
        float phaseA = frac(time / flowCycle), phaseB = frac(time / flowCycle + .5);
        float mixB = abs(1 - 2 * phaseA);   // A가 되감기는 순간(phaseA 0·1) B만 보인다
        float2 swirl = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, polar * float2(1, .8) + float2(unitSeed, -time * .05)).ba * 2 - 1;
        float2 flowA = polar - velocity * (phaseA * flowCycle) + swirl * .06 + unitSeed;
        float2 flowB = polar - velocity * (phaseB * flowCycle) + swirl * .06 + unitSeed + float2(.5, .37);
        // (2) 매크로 구름 덩어리(저주파 R)와 마이크로 수증기 찢김(고주파 G, u 배율 3 = 정수라 이음새 없음).
        float macroA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flowA * float2(1, 1.1)).r;
        float macro = lerp(macroA, SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flowB * float2(1, 1.1)).r, mixB);
        float micro = lerp(SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flowA * float2(3, 3.4) + .31).g,
            SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flowB * float2(3, 3.4) + .31).g, mixB);
        float vapor = macro;
        float denseFast = macroA;   // 아래 자기 그림자 비교용

        // 띠 폭 b = 1 - |2v - 1|. 가장자리 0은 유지하면서 보이는 폭을 넓힌다.
        float width = saturate(input.detail.z);
        float body = pow(saturate(width * 1.6), 1.15);
        float core = smoothstep(.45, 1, width);
        // 가장자리로 갈수록 고주파 침식이 세다: 수증기가 찢겨 나가며 휘몰아친다. 눈벽은 덜 찢겨 두껍다.
        float tear = lerp(.85, .30, core) * (funnel > .5 ? .8 : 1) * (1 - .35 * eyewall);
        float gust = smoothstep(.28, .66, macro - (1 - micro) * tear + .14 + .10 * eyewall);
        float thin = saturate(gust * (1 - gust) * 4);   // 막 찢어진 얇은 가장자리
        float fine = smoothstep(.55, .85, micro) * detailLod;
        float edge = BodyLine(abs(width - .38), .09, fwidth(width)) * (.3 + .7 * gust);
        // 꼬리의 세로 속도선: 방위(×4.5 → 이음새에서 정수 9 차이) 방향으로 촘촘하고 높이로 길게 늘어난 잡음이 위로 흐른다.
        float streak = funnel * smoothstep(.60, .88, SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex,
            float2(angular * 4.5 + input.detail.y, h * .6 - time * .55)).g);

        float alpha;
        float arms = .5;   // rev4 디테일 0 깔때기 소용돌이 팔(0~1)
        if (funnel > .5)
        {
            // rev3 코어 깔때기: 본체 실루엣을 맡으므로 rev2 꼬리(.07~.22)보다 짙다. 정면은 공기 껍질이라 투명하고 윤곽 쪽이 짙다.
            // 위에서 안쪽으로 말린 눈 가장자리(uv.y > .8)와 눈 구멍 너머로 보이는 안쪽 벽(뒷면)은 옅고 어둡게 해 눈이 검게 뚫려 보인다.
            // rev4: 최소·전투 줌(디테일 0)은 위에서 내려다본 깔때기 윤곽(시선과 나란한 벽)이 짙으면 테두리 고리·눈알로 읽힌다.
            // 디테일 0에서는 정면·윤곽 차(.35 → .8)를 줄이고, 대신 방위·반경으로 감기는 2갈래 소용돌이 팔을 알파·밝기에 실어
            // 위에서 봐도 회오리로 읽히게 한다(최대·근접 줌 깔때기는 rev3 그대로).
            alpha = lerp(.16, .44, gust) * (1 - .55 * smoothstep(.80, .97, uv.y)) * (1 - .55 * innerWall) * lerp(1.0, lerp(.8, .6, detailLod), facing);
            arms = .5 + .5 * sin((turn * 2 + radius * 6.0 + (macro - .5) * .35) * 6.2831853 - time * 2.6);
            alpha *= lerp(lerp(.55, 1.75, arms), 1.0, detailLod);
            alpha = max(alpha, streak * lerp(.30, .20, detailLod) * (1 - smoothstep(.7, .9, uv.y)));
            edge = 0;
        }
        else
        {
            // rev4: 바깥 띠는 단단한 흰 리본이 아니라 코어를 감아 도는 가는 공기 흐름선 다발이다(오너 반려: 띠·먼지가 별로).
            //  - 폭 방향 3가닥: v × 3 줄무늬를 매크로 결로 흔들어 가닥이 갈라지고 합쳐진다(근접만, 전투·최소 줌은 화소보다 가늘어 끈다).
            //  - 길이 방향 끊김: 흐름을 따라 흘러가는 매크로·마이크로 결로 띠가 군데군데 끊겨 바람 자국처럼 남는다.
            //  - 가장자리 실선(rev3 전투 줌 .88)은 없앴다. 그 실선이 최소·전투 줌에서 띠를 단단한 고리·초승달로 읽히게 했다.
            float strands = pow(saturate(.5 + .5 * cos((uv.y * 3 + (macro - .5) * .9) * 6.2831853)), 1.4);
            float breakup = smoothstep(.30, .72, macro * .65 + micro * .35 + .08) * (.35 + .65 * smoothstep(0, .35, gust));
            // rev5: 띠가 코어 높이 전체를 휘감는 얇은 나선이라, 끊김을 줄이고(최저 .45) 알파를 올려 감긴 선이 이어져 보이게 한다.
            // 띠의 끊긴 자국이 띠와 함께 공전해 정지 사진이 아니라 움직임에서 회전이 읽힌다.
            breakup = lerp(.45, 1.0, breakup);
            alpha = body * lerp(.48, .72, detailLod) * lerp(1, .45 + .55 * strands, detailLod) * breakup;
            // rev6 바깥 베일 띠(층 .5): 안쪽 띠 바깥을 같은 속도로 감는 넓고 옅은 수증기 막. 폭 가장자리를 부드럽게 녹이고
            // 매크로 결로 짙고 옅은 덩어리를 남겨, 코어 둘레의 빈 공간을 단단한 선이 아니라 휘감기는 공기로 채운다.
            // 근접(디테일 1)에서는 코어 앞을 지나는 정면부(시선과 마주 보는 면)를 옅게 해 코어 결이 뿌옇게 덮이지 않게 하고,
            // 코어 실루엣 바깥으로 비어져 나오는 옆면(윤곽)이 바깥 공간을 채우게 한다.
            alpha = lerp(alpha, smoothstep(0, .9, width) * lerp(.42, .40, detailLod) * lerp(.4, 1.0, breakup)
                * lerp(1, .25, smoothstep(.3, .8, facing) * detailLod), eyewall);
            edge = 0;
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
        float lightSide = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flowA * float2(1, 1.1) + toLight * .06).r;
        float shadow = 1 - .6 * saturate((lightSide - denseFast) * 4);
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

        // 색(오너 확정): 은백 #D9E6EA(_BaseColor) + 저채도 민트 #A8E6D2(_SecondColor) 하이라이트.
        // 빛(황금)·번개(청백)와 색온도로, 연기(불투명 회색 덩어리)와 투명도·원뿔 실루엣으로 갈린다.
        float3 shade = float3(.55, .61, .64);   // 저채도 회청 그늘(밝은 공기라 칠흑 얼룩이 생기지 않는다)
        float3 sunlit = primary;
        float3 lining = lerp(primary, secondary, .6);   // 실버라이닝·가장자리에 민트를 섞는다
        float3 vaporColor = lerp(shade, sunlit, lit * shadow);
        float rim = pow(1 - facing, 2);
        float3 radiance = vaporColor * (.66 + .75 * beerPowder) * (.6 + .6 * gust)
            + lining * (silverLining * .9 + rim * .30 + fine * .30 + edge * .35)
            + lerp(primary, secondary, .35) * streak * .45
            // 전투·최소 줌(디테일 0)은 장면 색 굴절 대신 가장자리 밝기로 공기 경계를 읽힌다.
            // Phase 3 rev: 은백 실버라이닝·민트 속도선·뜯긴 가장자리를 더 밝혀 어두운 우주 위에서 몇 픽셀짜리 호도 또렷하게 남긴다.
            + (lining * (rim * .32 * (1 - funnel) + edge * 1.2 + thin * .35) + lerp(primary, secondary, .5) * streak * .4) * (1 - detailLod);
        radiance *= _EmissionStrength * (1 + .45 * pulse) * (1 + .30 * eyewall);
        // 눈 가장자리로 말려 들어간 꼬리 안쪽은 한 번 더 어둡게 해 태풍의 눈이 선명한 검은 구멍으로 남는다.
        radiance *= lerp(.7, 1.0, core * (1 - funnel) + funnel * .5) * lerp(1, .62 * (1 - .6 * smoothstep(.8, .97, uv.y)) * (1 - .7 * innerWall), funnel)
            // rev4: 바깥 띠는 은은한 흐름선이라 rev3의 전투 줌 ×2.2 대신 ×1.15만 준다. 대신 코어 깔때기가 최소·전투 줌의
            // 주 실루엣을 맡도록 디테일 0에서 깔때기를 ×1.5 밝힌다(최대·근접 줌의 깔때기는 rev3 그대로).
            * lerp(lerp(1.7, .9, detailLod), lerp(lerp(1.05, 2.0, arms), 1.0, detailLod), funnel);
        // rev6 바람 전용 글로우: 띠·베일의 짙은 결(gust)만 HDR로 밝혀 장면의 기존 블룸(임계 .78)에 은백·민트 번짐을 남긴다.
        // 전역 후처리는 바꾸지 않는다. 코어 깔때기(funnel)는 rev5 그대로다.
        radiance += lerp(primary, secondary, .4) * (1 - funnel) * (gust * gust + .3 * eyewall) * lerp(.75, .40, detailLod) * _EmissionStrength;

        // (3) 공기 압력 굴절: 근접에서만 우주 배경을 와류 방향으로 살짝 비튼다(두껍지 않은 아지랑이 수준).
        float finalAlpha = alpha * saturate(input.detail.x);
        // (4) 시야각 소프트 페더링: 실루엣(시선과 나란한 면)과 가장자리 끝단·폭 페이드가 공기로 녹는다.
        float feather = lerp(lerp(.8, .55, detailLod), 1.0, pow(facing, .6));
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

        // Phase 3 rev3 다중 스케일 트라이플래너 + RNM + POM(9.9절). brown_mud_dry(diff·nor)를 물체 공간 3축으로 투영해 절벽 옆면에서도
        // 결이 늘어나지 않는다. 매크로(_TriplanarScale.x/m)는 큰 균열·지층 결, 마이크로(.y/m, 근접만)는 모래알·자갈 입자다.
        //  - RNM(Barré-Brisebois & Hill 2012 "Blending in Detail"): 매크로 노멀에 마이크로 노멀을, 다시 그 결과를 메시 법선에
        //    재배향 합성한다(Golus 2017 트라이플래너 RNM). whiteout처럼 기울기를 더해 평평하게 눌리는 왜곡이 없다.
        //  - POM(Tatarchuk 2006, LOD0만): 주 투영축 하나에서 diff 휘도(틈 ≈ .02 → 깊음)를 높이장으로 6단계 시차 오클루전 +
        //    선형 보간 교점, 키라이트 쪽 4단계 소프트 자체 음영. 폴리곤 추가 없이 갈라진 틈과 퇴적 단층이 실제로 파여 보인다.
        //  - 곡률 캐비티 AO: 화면 미분으로 잰 부호 있는 표면 곡률로 오목한 골은 어둡게, 볼록한 능선은 살짝 밝힌다.
        // 색 램프·무발광은 그대로이고 결의 평균 밝기가 1이 되도록 정규화해 층리 평균 색·명도를 지킨다.
        float3 meshN = SafeNormalize(input.normal);
        float3 nOS = SafeNormalize(TransformWorldToObjectDir(meshN, false));
        float3 blend = pow(abs(nOS), 4.0);
        blend /= max(blend.x + blend.y + blend.z, 1e-4);
        // 옆면 투영은 세로를 2.2배 압축해 마른 흙 결이 수평으로 눌린 퇴적 엽층처럼 보인다.
        float macroFreq = max(_TriplanarScale.x, .1), microFreq = max(_TriplanarScale.y, .1);
        float2 uvX = p.zy * float2(1, 2.2) * macroFreq, uvY = p.xz * macroFreq + .37, uvZ = p.xy * float2(1, 2.2) * macroFreq + .71;
        float detailLod = saturate(_LegionElementDetail);
        float selfShadow = 1;
        float2 pomShift = 0;
        int pomAxis = blend.x > blend.y ? (blend.x > blend.z ? 0 : 2) : (blend.y > blend.z ? 1 : 2);
        [branch] if (detailLod > .01)
        {
            // 주 투영축의 접평면 좌표(u, v, 바깥 법선)로 시선·키라이트를 옮긴다. 옆면 v는 세로 2.2배 압축을 따른다.
            float3 viewOS = SafeNormalize(TransformWorldToObjectDir(view, false));
            float3 keyOS = SafeNormalize(TransformWorldToObjectDir(ElementKeyDir(), false));
            float3 axisSign = nOS < 0 ? -1 : 1;
            float3 viewTS = pomAxis == 0 ? float3(viewOS.z, viewOS.y * 2.2, viewOS.x * axisSign.x)
                : pomAxis == 1 ? float3(viewOS.x, viewOS.z, viewOS.y * axisSign.y) : float3(viewOS.x, viewOS.y * 2.2, viewOS.z * axisSign.z);
            float3 keyTS = pomAxis == 0 ? float3(keyOS.z, keyOS.y * 2.2, keyOS.x * axisSign.x)
                : pomAxis == 1 ? float3(keyOS.x, keyOS.z, keyOS.y * axisSign.y) : float3(keyOS.x, keyOS.y * 2.2, keyOS.z * axisSign.z);
            float2 baseUV = pomAxis == 0 ? uvX : (pomAxis == 1 ? uvY : uvZ);
            float2 gx = ddx(baseUV), gy = ddy(baseUV);
            bool pomSide = pomAxis != 1;
            // 깊이 1 = EarthPomDepth(m)까지 파고드는 시선 방향 UV 이동. 스치는 시선은 .3에서 끊어 늘어짐을 막는다.
            float2 rayStep = -viewTS.xy / max(viewTS.z, .3) * EarthPomDepth * macroFreq / EarthPomSteps;
            float rayDepth = 0, surfaceDepth = 1 - EarthHeight(baseUV, gx, gy, pomSide);
            float previousRay = 0, previousSurface = surfaceDepth;
            float2 hitUV = baseUV;
            [unroll] for (int i = 1; i <= EarthPomSteps; i++)
            {
                if (rayDepth < surfaceDepth)
                {
                    previousRay = rayDepth; previousSurface = surfaceDepth;
                    rayDepth = i / (float)EarthPomSteps;
                    hitUV = baseUV + rayStep * i;
                    surfaceDepth = 1 - EarthHeight(hitUV, gx, gy, pomSide);
                }
            }
            // 마지막 두 단계 사이를 선형 보간해 계단 무늬 없이 교점을 찾는다.
            float after = surfaceDepth - rayDepth, before = previousSurface - previousRay;
            float w = saturate(after / min(after - before, -1e-4));
            float hitDepth = lerp(rayDepth, previousRay, w);
            hitUV = baseUV + rayStep * EarthPomSteps * hitDepth;
            // 소프트 자체 음영: 교점에서 키라이트 쪽으로 4단계 올라가며 표면이 광선보다 높으면(덜 깊으면) 가린 양을 모은다.
            float2 lightStep = keyTS.xy / max(keyTS.z, .3) * EarthPomDepth * macroFreq;
            float occlusion = 0;
            [unroll] for (int k = 1; k <= 4; k++)
            {
                float rise = hitDepth * k / 4.0;
                float depthOnRay = hitDepth - rise;
                occlusion = max(occlusion, (depthOnRay - (1 - EarthHeight(hitUV + lightStep * rise, gx, gy, pomSide))) * (1.5 - k * .25));
            }
            selfShadow = lerp(1, 1 - .65 * saturate(occlusion * 5), detailLod * saturate(keyTS.z * 4));
            pomShift = (hitUV - baseUV) * detailLod;
            if (pomAxis == 0) uvX += pomShift; else if (pomAxis == 1) uvY += pomShift; else uvZ += pomShift;
        }
        // rev4(오너 반려: 표면 질감 차이가 작고 만화풍): 사진의 휘도만 쓰고 색을 평평한 층리 램프로 다시 칠하던 방식을 버리고,
        // 사진 자체의 색(갈색 알갱이·흙덩이·자갈의 색 얼룩)을 그대로 살린다. 윗면(Y)은 마른 흙 brown_mud_dry, 절벽 옆면(X·Z)은
        // 실제 파낸 흙벽 사진 excavated_soil_wall(Poly Haven, CC0)이다. 층리 램프는 명도 계단(압축)과 색조 45%만 남긴다.
        float3 lumaW = float3(.2126, .7152, .0722);
        float3 cX = SAMPLE_TEXTURE2D(_EarthSideTex, sampler_EarthSideTex, uvX).rgb;
        float3 cY = SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, uvY).rgb;
        float3 cZ = SAMPLE_TEXTURE2D(_EarthSideTex, sampler_EarthSideTex, uvZ).rgb;
        float lX = dot(cX, lumaW), lZ = dot(cZ, lumaW);
        float sX = EarthSideLuma(lX), sZ = EarthSideLuma(lZ);
        float macroLuma = sX * blend.x + dot(cY, lumaW) * blend.y + sZ * blend.z;
        // 옆면 사진 색은 휘도를 늘린 비율만큼 같이 늘려 색조는 그대로 두고 대비만 키운다.
        float3 photo = cX * (sX / max(lX, 1e-3)) * blend.x + cY * blend.y + cZ * (sZ / max(lZ, 1e-3)) * blend.z;
        float3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_EarthSideNormal, sampler_EarthSideNormal, uvX), _NormalStrength * 1.15);
        float3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvY), _NormalStrength);
        float3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_EarthSideNormal, sampler_EarthSideNormal, uvZ), _NormalStrength * 1.15);
        float microLuma = .11;
        [branch] if (detailLod > .01)
        {
            // 마이크로 입자: 다른 위상·배율로 한 번 더 읽어 모래알·자갈 요철을 얹는다(전투 줌에서는 화소보다 작아 건너뛴다).
            // POM 이동도 배율 비만큼 따라가 입자가 틈 안쪽으로 함께 밀린다.
            float ratio = microFreq / macroFreq;
            float2 mX = uvX * ratio + .53, mY = (uvY - .37) * ratio + .19, mZ = (uvZ - .71) * ratio + .83;
            microLuma = lerp(.11, EarthSideLuma(dot(SAMPLE_TEXTURE2D(_EarthSideTex, sampler_EarthSideTex, mX).rgb, lumaW)) * blend.x
                + dot(SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, mY).rgb, lumaW) * blend.y
                + EarthSideLuma(dot(SAMPLE_TEXTURE2D(_EarthSideTex, sampler_EarthSideTex, mZ).rgb, lumaW)) * blend.z, detailLod);
            float microStrength = _NormalStrength * 1.2 * detailLod;
            tnX = EarthRnm(tnX, UnpackNormalScale(SAMPLE_TEXTURE2D(_EarthSideNormal, sampler_EarthSideNormal, mX), microStrength));
            tnY = EarthRnm(tnY, UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, mY), microStrength));
            tnZ = EarthRnm(tnZ, UnpackNormalScale(SAMPLE_TEXTURE2D(_EarthSideNormal, sampler_EarthSideNormal, mZ), microStrength));
        }
        // 트라이플래너 RNM: 각 투영면의 접공간 노멀을 메시 법선(그 축 성분은 절댓값)에 재배향하고 축 부호를 되돌린다.
        float3 absN = abs(nOS);
        tnX = EarthRnm(float3(nOS.zy, absN.x), tnX);
        tnY = EarthRnm(float3(nOS.xz, absN.y), tnY);
        tnZ = EarthRnm(float3(nOS.xy, absN.z), tnZ);
        tnX.z *= nOS.x < 0 ? -1 : 1;
        tnY.z *= nOS.y < 0 ? -1 : 1;
        tnZ.z *= nOS.z < 0 ? -1 : 1;
        float3 triN = TransformObjectToWorldNormal(SafeNormalize(tnX.zyx * blend.x + tnY.xzy * blend.y + tnZ.xyz * blend.z));
        // 결합 휘도: 매크로 결 × 마이크로 입자(평균 .11로 나눠 평균 1). 사진 색에도 같은 비율을 곱해 입자 요철이 색에도 남는다.
        float microGain = lerp(1.0, clamp(microLuma / .11, .4, 1.6), .5);
        grain = saturate(macroLuma * microGain);
        float3 soilPhoto = photo * microGain;
        // 사진 휘도 대비를 1.5제곱으로 키운다(중앙 .11 유지): 흙덩이 그늘과 밝은 알갱이가 갈라져 평평한 색 판으로 보이지 않는다.
        float photoLuma = .11 * pow(max(dot(soilPhoto, lumaW), 1e-4) / .11, 1.5);
        float3 photoHue = soilPhoto / max(dot(soilPhoto, lumaW), 1e-4);
        // 균열 깊이: 매크로 휘도가 틈(≈.02)에 가까울수록 1. 틈새는 키라이트를 덜 받아 미세 음영이 진다.
        float crevice = 1.0 - smoothstep(.02, .075, macroLuma);
        // 부호 있는 표면 곡률(1/m, 볼록 +): 법선의 화면 미분을 위치의 화면 미분에 투영한다. 메시 법선이라 텍스처 잡음과 무관하다.
        float3 dpx = ddx(input.world), dpy = ddy(input.world);
        float curvature = (dot(ddx(meshN), dpx) + dot(ddy(meshN), dpy)) / max(dot(dpx, dpx) + dot(dpy, dpy), 1e-8);
        float cavity = saturate(-curvature * .05), ridge = saturate(curvature * .05);
        float microAO = (1.0 - .55 * crevice) * (1.0 - .40 * cavity) * (1.0 + .12 * ridge) * selfShadow;
        // 한 층 안의 가는 퇴적 줄무늬: 매크로 결로 위상을 비틀어 자로 그은 띠가 아닌 퇴적암 결로 보인다(rev4는 진폭 .14 → .08).
        float bedding = .92 + .08 * sin(h * 150.0 + sin(p.x * 11.0 + p.z * 5.0) * 2.0 + macroLuma * 9.0);
        // 층리: 램프의 명도 계단을 제곱근으로 압축(사암 1.46 · 황토 1 · 이암 .51 · 현무암 .26배)하고 색조는 45%만 섞는다.
        float strataLuma = max(dot(strata, lumaW), 1e-4);
        float3 strataTint = lerp(photoHue, strata / strataLuma, .45) * sqrt(strataLuma / .235);
        float3 side = photoLuma * strataTint * bedding * microAO * 1.9;
        b.normalDelta = triN - normal;
        // 윗면: 마른 흙 사진 색 그대로. 단구가 높을수록 밝은 사암 쪽으로 명도·색조를 옮겨 62.5° 위에서도 단차가 명도 계단으로 읽힌다.
        float tier = smoothstep(.16, .25, p.y) * .55 + smoothstep(.26, .34, p.y) * .45;
        float3 soil = lerp(ochre * 1.1, sandstone * 1.2, saturate(.1 + .85 * tier + .4 * (DecayNoise(p * 9.0) - .5)));
        float rimShade = lerp(1.0, .72, smoothstep(.32, .55, length(p.xz)));
        float3 topSoil = photoLuma * lerp(photoHue, soil / max(dot(soil, lumaW), 1e-4), .3) * lerp(1.1, 1.55, tier)
            * (1.0 - .5 * crevice) * rimShade * selfShadow;
        // 부유 자갈: 같은 흙 사진을 어둡고 차갑게(현무암 쪽) 둔다.
        float3 rock = photoLuma * lerp(photoHue, basalt / max(dot(basalt, lumaW), 1e-4), .4) * .9 * lerp(1.0, microAO * 1.12, .7);
        b.albedo = (part < .35 ? topSoil : (part > .7 ? rock : side)) * .93;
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
        // LOD: 코어 폭은 픽셀 1.5개 이상. 지그재그 경로와 곁가지 2개(Lichtenberg)는 전투·최소 줌에서도 절반 세기로 남고
        //      (Phase 3: * detail → * max(detail, .5)), 전극 유리의 우주 반사만 근접 전용이다.
        // 색(오너 확정 결정 2): 흰 코어 + 기존 보라·청백 코로나를 그대로 둔다.
        float detail = saturate(_LegionElementDetail);
        float shape = max(detail, .5);
        float strand = step(.5, part);
        float clock = LightningStrikeClock(time + input.elementData.x, uv.x);
        float strike = floor(clock);
        float strength = .55 + .45 * LightningHash(strike * 1.37 + .2);
        // 끊어지는 점멸(Phase 3): 방전 주기 끝 약 12%(.84~1)는 짧은 암전(잔광 바닥 .10만 남음)이고, 방전 여덟 중 하나 꼴로 통째로 쉬어 리듬이 생긴다.
        float gap = 1.0 - smoothstep(.84, .92, frac(clock));
        float rest = LightningHash(strike * 2.71 + .9) < .12 ? .06 : 1.0;
        float envelope = (.10 + .90 * exp(-LightningAfterglowDecay * frac(clock)) * strength * gap * rest) * (1.0 + .9 * pulse);
        const float3 coronaTint = float3(.48, .35, 1.35);
        const float coreHdr = 5.0;

        // 관 단면의 화면 가로 위치 s(-1~1): 기하 법선을 시선·관 방향에 모두 수직인 축에 투영한다.
        float3 shapeN = SafeNormalize(input.normal);
        float3 across = cross(view, input.tangent.xyz);
        float acrossLength = length(across);
        float s = acrossLength > .05 ? dot(shapeN, across / acrossLength) : sqrt(saturate(1.0 - facing * facing));
        float footprint = min(fwidth(s), 1.0);

        float path = LightningZigzag(uv.x, strike) * .38 * shape;
        float d = abs(s - path);
        float sigmaCore = max(lerp(.16, .09, detail), .9 * footprint);   // 반치폭 ≥ 1.5px
        float edgeFade = 1.0 - smoothstep(.8, 1.0, abs(s));
        float core = exp(-d * d / (sigmaCore * sigmaCore));
        float corona = exp(-d / .32) * edgeFade;

        float branchCore = 0, branchCorona = 0;
        {
            [unroll] for (int k = 0; k < 2; k++)
            {
                float seed = strike * 3.1 + k * 17.3;
                float start = .15 + .6 * LightningHash(seed);
                float run = max(uv.x - start, 0.0);
                float side = LightningHash(seed + 4.1) > .5 ? 1.0 : -1.0;
                float branchPath = path + side * run * 2.2 + .12 * LightningZigzag(uv.x * 2.0, seed) * saturate(run * 6.0);
                float alive = step(start, uv.x) * exp(-run * 5.0) * edgeFade * shape;
                float bd = abs(s - branchPath);
                float sigmaBranch = max(.05, .7 * footprint);
                branchCore += exp(-bd * bd / (sigmaBranch * sigmaBranch)) * alive;
                branchCorona += exp(-bd / .16) * alive;
            }
        }

        // 필라멘트가 유리 벽(가닥 끝)과 주 채널 마디(뿌리)에 닿는 접촉점이 밝다.
        float contact = smoothstep(.86, 1.0, uv.x) + .5 * smoothstep(.10, 0.0, uv.x);
        // 광원 계층 상한 6.0(비율 보존): 접촉점·피격 맥동에서도 흰 코어가 무한히 날리지 않는다.
        float3 strandLight = ClampHuePreserving((coreHdr * (core + .35 * branchCore) + coronaTint * (1.25 * corona + .4 * branchCorona))
            * (1.0 + 1.6 * contact) * envelope * _EmissionStrength, 6.0);
        float strandAlpha = saturate(core + .35 * branchCore + .85 * corona + .4 * branchCorona) * (.35 + .65 * saturate(envelope));

        // 전극: 어두운 유리 Fresnel 테두리(근접만 우주 반사) 속에서 채널 뿌리가 모인 중심이 달아오른다.
        float glassFresnel = .04 + .96 * pow(1.0 - facing, 5.0);
        float3 glass = float3(.010, .012, .020);
        [branch] if (detail > .01)
            glass = lerp(glass, ElementSpaceRadiance(reflect(-view, normal), input.world, 900.0, float3(.80, .75, 1.0)), detail);
        float3 electrode = ClampHuePreserving((coreHdr * .6 * pow(facing, 10.0) + coronaTint * 1.1 * pow(facing, 2.5)) * envelope * _EmissionStrength, 6.0);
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
            // 얇은 코랄 꽃잎의 따뜻한 역광 SSS(Phase 3 강화): 키라이트·빅뱅 역광이 뒤에서 비치면 꽃잎이 속에서 달아오른다.
            float3 backDir;
            float backEnergy = BurstBacklightEnergy(input.world, backDir);
            float through = saturate(dot(-view, ElementKeyDir()) * .5 + .5);
            float sss = .10 + .30 * through * through + .45 * backEnergy * pow(saturate(dot(-view, backDir)), 2);
            b.emission += float3(.9, .36, .34) * edge * .6 + float3(.95, .28, .22) * sss * (.6 + .4 * input.detail.z);
            b.roughness = .58;
        }
        else
        {
            // 꽃가루 알갱이의 명암과 황금 생명 에너지 맥동(Phase 3: ±5% → 깊은 호흡 .55~1.45배, 공격 때 더 세게).
            float breath = .5 + .5 * sin(time * 2.2 + input.elementData.x);
            b.emission *= (.8 + .35 * DecayNoise(p * 55)) * (.55 + .9 * breath * breath + .6 * attack);
            b.roughness = .75;
        }
        b.emission *= _EmissionStrength * (1 + .4 * pulse);
        // 발광 포인트 계층 상한 3.0(비율 보존): 맥동 정점에서도 황금색이 흰색으로 날리지 않는다.
        if (part >= .75) b.emission = ClampHuePreserving(b.emission, 3.0);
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
    float3 totalInternal = trapped * edge * float3(.42, .92, 1.0) * .45;

    // 부피 산란(단일 산란 근사): 얼음 속 미세 기포가 주광을 흩뜨려, 두꺼운 곳일수록 푸르게 빛난다.
    // 산란량 = 1-exp(-σs·경로), 위상 함수는 전방 산란(g≈.55)과 등방 산란을 섞는다.
    float scatterDepth = 1.0 - exp(-1.9 * path);
    float forward = dot(-view, mainLight.direction);
    float phase = .22 + .78 * pow(saturate(.5 + .5 * forward), 3.0);
    // 우주 전장의 주광은 약하다(프리팹 방향광 0.15). 얼음 면 명암이 읽히도록 인스펙터 배율로 반응을 키운다.
    float3 lightIn = mainLight.color * mainLight.shadowAttenuation * _IceLightGain;
    // 산란 색은 인스펙터의 흰 정도로 빙청에서 서리백으로, 밝기는 _IceBrightness로 조절한다.
    // Phase 3: 청색(약 210°)이던 기본 색을 청록 쪽(약 183°)으로 옮긴다. 우주 배경 투과·반사가 섞여 화면 색상은 약 200°가 되고 결정 자수정(272°)과 70° 이상 벌어진다.
    float3 scatterTint = lerp(float3(.04, .70, .74), float3(.80, .97, 1.0), _IceWhiteness);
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
    // 서리 백색 #F2FAFF(선형 .888, .955, 1.0): 균열·서리·모서리·윤곽이 같은 서리색으로 빛난다.
    const float3 frostWhite = float3(.888, .955, 1.0);
    float3 scattered = frostWhite * scatterLight * scatterMask * (.25 + .9 * pulse);

    // 빅뱅 역광(Phase 3 rev): 광원 밝기·진행 광파를 그대로 받아 광파 고점에서 칼날이 반짝이고 역광이 꺼지면 사라진다.
    float3 backDir;
    float backEnergy = BurstBacklightEnergy(positionWS, backDir);
    // 화면 미분 평면 법선(결정 CrystalOptics와 같은 방식, 퇴화하면 모양 법선으로 폴백)과 면별 해시로 칼날 면마다 따로 반짝인다.
    float3 flatN = cross(ddy(positionWS), ddx(positionWS));
    float flatLength = length(flatN);
    flatN = flatLength > 1e-12 ? flatN / flatLength : shapeNormal;
    flatN *= dot(flatN, shapeNormal) < 0.0 ? -1.0 : 1.0;
    float facetKey = frac(sin(dot(floor(flatN * 5.0 + .5), float3(127.1, 311.7, 74.7))) * 43758.5453);
    float shimmer = .5 + .5 * sin(_Time.y * 2.4 + facetKey * 6.2831853 + shapeCosine * 11.0);
    shimmer *= shimmer; shimmer *= shimmer;
    // 정반사 정렬(윤곽 쪽 면)과 칼날을 지난 역광의 투과 정렬(정면 쪽 면). 전장 카메라는 빅뱅을 거의 등지고 보므로 둘 다 있어야 모든 면이 반응한다.
    float mirror = pow(saturate(dot(reflect(-view, flatN), backDir)), 10.0);
    float through = pow(saturate(dot(refracted, backDir)), 6.0);
    float towardBurst = smoothstep(-.25, .85, dot(flatN, backDir));
    float sparkle = (mirror * (.4 + .6 * towardBurst) + through * .45) * (.3 + .7 * shimmer) * lerp(.45, 1.0, step(.4, facetKey));
    float3 burstGlint = ClampHuePreserving(lerp(float3(.55, .95, 1.0), float3(.92, .99, 1.0), shimmer * mirror)
        * sparkle * backEnergy * _IceBurstGlint * 6.5, 2.2);
    float burstLift = 1.0 + saturate(backEnergy * 2.5) * _IceBurstGlint;

    // 모서리 반짝임: 평평한 면이 꺾이는 곳(화면 미분으로 법선이 급히 바뀌는 곳)이 가늘게 빛난다. 빅뱅 광파에 맞춰 함께 맥동한다.
    float crease = saturate(length(fwidth(shapeNormal)) * 2.5 - .15);
    float3 glint = crease * (lightIn * (.35 + .65 * diffuse) * .5 + float3(.18, .36, .40) * edge) * frostWhite * burstLift;
    // 서리 백색 가장자리(Phase 3): 칼날 윤곽이 얇은 서리 띠로 밝아 전투 줌 30px에서도 결정의 굵은 보라 기둥과 갈린다.
    float3 frostRim = frostWhite * pow(1.0 - shapeCosine, 2.5) * (.32 + .25 * saturate(frost * 2.0)) * lerp(1.0, burstLift, .5);

    // 표면의 미세한 긁힘·녹은 자국이 주광을 약하게 확산 반사해 면의 방향을 드러낸다.
    float3 sheen = lightIn * saturate(dot(shapeNormal, mainLight.direction)) * float3(.40, .78, .80) * .09 * _IceBrightness;

    return (transmitted + volume + shine) * (1.0 - fresnel) + reflection + totalInternal + scattered + glint + sheen + frostRim + burstGlint;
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

// 2D 셀룰러(보로노이) 경계 거리 F2 - F1(Worley 1996). 셀 점은 시간에 따라 제자리에서 느리게 맴돌아
// 경계(밝은 집광선)가 모였다 흩어진다. 0이 셀 경계다(자체 구현, 3×3 이웃).
float WaterVoronoiEdge(float2 x, float time)
{
    float2 cell = floor(x), f = frac(x);
    float f1 = 8.0, f2 = 8.0;
    [unroll] for (int j = -1; j <= 1; j++)
    [unroll] for (int i = -1; i <= 1; i++)
    {
        float2 g = float2(i, j);
        float2 h = frac(sin(float2(dot(cell + g, float2(127.1, 311.7)), dot(cell + g, float2(269.5, 183.3)))) * 43758.5453);
        float2 o = .5 + .38 * sin(time * (.55 + .5 * h) + 6.2831853 * h);
        float2 r = g + o - f;
        float d = dot(r, r);
        f2 = min(f2, max(f1, d));
        f1 = min(f1, d);
    }
    return sqrt(f2) - sqrt(f1);
}

// 굴절 코스틱(Phase 3 rev2): 직교 사인파 그물 대신 컬 워핑한 2겹 비대칭 보로노이 경계. 셀 경계가 집광선이다.
// q = 굴절된 내부 광선 좌표(구 반지름 단위의 시선 평면 좌표). dispersion = 색수차 배율(1 ± 소폭)로 위상이 R/G/B마다 어긋난다.
float WaterCausticLayer(float2 q, float time, float dispersion)
{
    q *= dispersion;
    // 2옥타브 컬 워핑을 셀 크기 단위의 좌표에 건다. 워핑 파장이 셀과 비슷해야 셀 경계(이등분 직선)가 물결처럼 휜다.
    float2 x = q * 2.2 + float2(time * .07, -time * .05);
    x += .30 * sin(x.yx * float2(2.1, 1.7) + time * float2(.53, -.47));
    x += .12 * sin(x.yx * float2(4.7, 3.9) - time * float2(.71, .62));
    float wide = WaterVoronoiEdge(x, time);
    // 둘째 겹: 37° 돌리고 배율·흐름을 달리한 셀. 선을 직접 긋지 않고, 첫 겹 집광선이 둘째 겹 경계와 만나는 곳만
    // 굵고 밝게 해 빛줄기가 군데군데 모였다(밝음) 흩어지는(옅음) 리듬을 만든다.
    float2 y = float2(.799 * q.x - .602 * q.y, .602 * q.x + .799 * q.y) * 3.1 - float2(time * .05, time * .09);
    y += .30 * sin(y.yx * float2(1.9, 2.3) - time * float2(.41, .58));
    float converge = 1.0 - smoothstep(0.0, .30, WaterVoronoiEdge(y, time * 1.3 + 2.1));
    // rev3: 날카로운 균열선 대신 가우스 단면의 부드러운 집광 띠(폭 .06~.16 셀)와, 두 겹이 만나는 곳에 고이는 둥근 빛 웅덩이.
    float width = .06 + .10 * converge;
    float ribbon = exp(-wide * wide / (width * width));
    float halo = 1.0 - smoothstep(0.0, .42, wide);
    return ribbon * (.30 + .70 * converge) + halo * halo * converge * .22 + .04 * halo;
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
    // rev3: 출렁이는 표면 법선을 .65 섞어(예전 .35) 반사·굴절·정반사 점이 액체 표면을 따라 흔들린다.
    float3 normal = SafeNormalize(lerp(sphereNormal, surfaceNormal, .65));
    // 2방향 교차 모세관 잔물결: 구 표면 방향 위에서 서로 엇갈려 흐르는 두 파열(+근접 고주파 한 겹)의 높이 기울기로 법선을 기울인다.
    float rippleClock = _Time.y;
    float3 k1 = float3(9.0, 3.2, -4.1), k2 = float3(-3.6, 8.4, 5.3), k3 = float3(8.2, -10.1, 14.1);
    float3 ripple = k1 * (.012 * cos(dot(sphereNormal, k1) - rippleClock * 2.6))
        + k2 * (.010 * cos(dot(sphereNormal, k2) + rippleClock * 2.1))
        + k3 * (.004 * detail * cos(dot(sphereNormal, k3) - rippleClock * 3.4));
    ripple -= normal * dot(ripple, normal);
    normal = SafeNormalize(normal - ripple * lerp(.6, 1.0, detail));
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
    // rev3: 현 길이 계수 .75 → .95로 가운데(긴 현)는 깊은 심청록, 얇은 가장자리는 맑게 대비를 키운다.
    float3 transmittance = exp(-sigma * (chord / radius) * .95);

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
    // 물구슬을 드러낸다. 밝기는 재질의 _EmissionStrength로 조절한다.
    // 내부 집광 가중치(Phase 3 rev2): 구 전체에 균일하게 깔지 않는다. 주광·빅뱅 역광은 출구 광선이 광원을 향할 때,
    // 앞쪽 키라이트는 빛이 구를 지나 모이는 반대편 내벽(출구 법선이 키라이트 반대)에서 가장 밝고 그늘 쪽은 .12까지 부드럽게 준다(근접 무늬는 제곱).
    float3 burstDir;
    float burstEnergy = BurstBacklightEnergy(positionWS, burstDir);
    float3 keyDir = ElementKeyDir();
    float focus = max(max(smoothstep(-.2, .85, dot(outward, toLight)) * saturate(dot(lightIn, 1.5)),
        smoothstep(-.1, .85, dot(exitNormal, -keyDir))),
        saturate(burstEnergy * 2.5) * smoothstep(-.25, .8, dot(outward, burstDir)));
    focus = .12 + .88 * focus;
    float clock = _Time.y;
    // 전투·최소 줌: 그물 무늬 없이 집광 초승달이 물결처럼 미세하게 흔들린다.
    float shimmer = .8 + .2 * sin(clock * 2.1 + dot(exitNormal, float3(3.1, 2.3, -1.7)) * 3.0);
    float3 net = float3(.06, .55, .62) * focus * focus * shimmer * .14 * (1.0 - detail);
    [branch] if (detail > .01)
    {
        // 굴절된 내부 광선 좌표: 현의 중간점(구 반지름 단위)을 시선 평면에 투영한다. 몸이 움직이지 않으면 무늬도 제자리에서 흐른다.
        float3 mid = (entry + exitPoint) * .5 - center;
        float3 across = SafeNormalize(cross(view, abs(view.y) < .99 ? float3(0, 1, 0) : float3(1, 0, 0)));
        float2 q = float2(dot(mid, across), dot(mid, cross(across, view))) / radius + exitNormal.xz * .35;
        float3 caustic3 = float3(WaterCausticLayer(q, clock, 1.03), WaterCausticLayer(q, clock, 1.0), WaterCausticLayer(q, clock, .97));
        // 시선과 마주보는 깊은 안쪽이 더 또렷하고, 얇은 가장자리는 Fresnel 반사에 묻힌다.
        net = lerp(net, float3(.20, .95, 1.05) * caustic3 * focus * focus * (.35 + .65 * cosine) * .50, detail);
    }
    float rim = 1.0 - cosine;
    rim *= rim * sqrt(rim);
    // Blinn 지수 100(전투)~400(근접): 전투 화면 물방울에서 2~3px 크기의 점 반사가 된다.
    float gloss = pow(saturate(dot(normal, SafeNormalize(keyDir + view))), lerp(100.0, 400.0, detail));
    float3 glow = (float3(.012, .15, .21) * (.45 + .55 * cosine)
        + net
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
