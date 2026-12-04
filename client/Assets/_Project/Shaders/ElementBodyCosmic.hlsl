#ifndef ELEMENTAL_LEGION_BODY_COSMIC_INCLUDED
#define ELEMENTAL_LEGION_BODY_COSMIC_INCLUDED

// Phase 2 우주 원소(빛 7·암흑물질 10·중력 11·자기장 12)의 3D 메시 본체.
// 예전 2D 판(ElementCosmicBody.shader)의 수식 중 필요한 것만 옮겨 메시 UV·정점색 위에서 계산한다.
// ElementBodyRealism.hlsl의 EvaluateElementBody가 부르며, Varyings·BodySurface·BodyLine·ClampHuePreserving을 쓴다.
// 중심 구(광구·공허 핵·사건의 지평선)의 세계 중심·반지름은 정점 단계가 Varyings.droplet에 넣는다.

float2 WaterSceneUV(float3 positionWS);

// 카메라에서 이 픽셀로 가는 시선이 중심 구를 먼저 지나면 1(가려짐). 투명 메시는 깊이를 쓰지 않으므로
// 구 뒤로 지나는 홍염·원반·필라멘트를 해석적으로 가린다. 구 윤곽은 픽셀 폭만큼 부드럽게 둔다.
float CosmicSphereOcclusion(float3 positionWS, float4 sphere)
{
    float3 ray = positionWS - _WorldSpaceCameraPos;
    float distanceToPixel = length(ray);
    ray /= max(distanceToPixel, 1e-5);
    float3 toCenter = sphere.xyz - _WorldSpaceCameraPos;
    float along = dot(toCenter, ray);
    float impact = length(toCenter - ray * along);
    float width = max(fwidth(impact), sphere.w * .02);
    return step(along, distanceToPixel) * (1.0 - smoothstep(sphere.w - width, sphere.w + width, impact));
}

// ---------------------------------------------------------------------------
// 태양 표면 잡음. sidigrid의 "2d Sun with Bloom filter Coronal flares"(godotshaders.com, CC0)를 HLSL로 옮긴 것이다
// (Docs/third-party.md). 3D 광구 위에서 물체 좌표로 읽는다.
float CosmicSunHash(float3 p)
{
    p = frac(p * .1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float CosmicSunNoise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);
    float x00 = lerp(CosmicSunHash(i), CosmicSunHash(i + float3(1, 0, 0)), u.x);
    float x10 = lerp(CosmicSunHash(i + float3(0, 1, 0)), CosmicSunHash(i + float3(1, 1, 0)), u.x);
    float x01 = lerp(CosmicSunHash(i + float3(0, 0, 1)), CosmicSunHash(i + float3(1, 0, 1)), u.x);
    float x11 = lerp(CosmicSunHash(i + float3(0, 1, 1)), CosmicSunHash(i + float3(1, 1, 1)), u.x);
    return lerp(lerp(x00, x10, u.y), lerp(x01, x11, u.y), u.z);
}

float CosmicSunFbm(float3 p, int octaves)
{
    const float2x2 rot = float2x2(.80, .60, -.60, .80);
    float value = 0.0, amplitude = .5;
    [loop] for (int i = 0; i < 5; i++)
    {
        if (i >= octaves) break;
        value += amplitude * CosmicSunNoise(p);
        p.xy = mul(rot, p.xy);
        p.yz = mul(rot, p.yz);
        p *= 2.02;
        amplitude *= .5;
    }
    return value;
}

// 빛: 작은 3D 항성(Tools/Art/element_light_star.py). R .2 광구 / .85 황금 궤도 리본 / .95 코로나 판.
//  - 광구: 눈부신 아이보리 백열 중심(#FFFDF5 → #FFE9A8)에서 가장자리 샴페인 골드 → 황금-호박색으로 옅게 감광한다.
//    주연 감광을 약하게(u1 .30, u2 .08) 둬 가장자리가 탁한 갈색으로 꺾이지 않는다. 쌀알 무늬 fbm은 전투 2·근접 4옥타브.
//  - 코로나 판: 광구 밖으로 지수 감쇠하는 방사형 코로나 섬유(방향 벡터 잡음이라 각도 이음매가 없다)가 바깥으로 천천히
//    흘러 나간다. 아주 옅은 6갈래 회절 글레어는 exp(-5(r-1))로 곧 녹아 막대기처럼 보이지 않는다.
//  - 궤도 리본: 광구를 휘감는 투명한 황금-백색 플라스마 가닥. 폭 방향 가우스, 양 끝은 메시가 가늘게 녹이고,
//    광구 뒤로 지나는 부분은 구 교차로 가린다. 빛 덩어리가 리본을 따라 흐르고 공격 때 밝아진다.
//  - 광원 상한 ClampHuePreserving(..., 6.0).
static const float LightCoronaHalfOS = .58;

void LightStarBody(Varyings input, float3 view, float time, inout BodySurface b)
{
    float part = input.detail.x;
    float seed = input.elementData.x;
    float detail = saturate(_LegionElementDetail);
    float attack = input.action.x, hit = input.action.y;
    float mu = saturate(abs(dot(SafeNormalize(input.normal), view)));
    b.albedo = 0;
    b.roughness = .9;
    b.unlit = 1;
    if (part < .5)
    {
        float3 q = input.local * 9.0 + float3(seed * 7.1, time * .16, 0);
        float cells = CosmicSunFbm(q, detail > .5 ? 4 : 2);
        float edge = 1.0 - mu;
        float limb = 1.0 - .18 * edge - .06 * edge * edge;
        float granule = .84 + .32 * cells;
        // 선형 색: #FFFDF5 (1, .98, .91) · #FFE9A8 (1, .81, .39) · 샴페인 골드 (1, .66, .24) · 황금-호박 (1, .48, .10)
        float3 ivory = lerp(float3(1.0, .81, .39), float3(1.0, .98, .91), smoothstep(.75, .98, mu));
        float3 gold = lerp(float3(1.0, .56, .14), float3(1.0, .68, .26), smoothstep(.0, .40, mu));
        float3 color = lerp(gold, ivory, smoothstep(.30, .90, mu)) * limb * granule;
        // 1.2배: ACES 뒤 중심은 아이보리 백색, 가장자리는 황금색으로 남는다(3배는 원판 전체가 흰색으로 날아갔다).
        b.emission = ClampHuePreserving(color * 1.2 * _EmissionStrength * (1.0 + .45 * attack + .3 * hit), 6.0);
        b.alpha = 1;
    }
    else if (part < .9)
    {
        float along = saturate(input.uv.x);
        float across = input.uv.y * 2.0 - 1.0;
        float g = input.detail.y;
        float silk = exp(-3.2 * across * across);
        float flow = frac(along * 3.0 - time * .32 + g * 3.1);
        float pulse = pow(flow, 5.0) * (1.0 - smoothstep(.93, 1.0, flow));
        float ends = smoothstep(0.0, .10, along) * (1.0 - smoothstep(.70, 1.0, along));
        float3 color = lerp(float3(1.0, .42, .07), float3(1.0, .80, .42), silk * (.35 + .65 * pulse));
        float3 light = color * silk * ends * (1.6 + 2.4 * pulse) * (1.0 + .8 * attack + .3 * hit) * _EmissionStrength;
        float alpha = saturate(silk * ends * (.55 + .45 * pulse));
        alpha *= 1.0 - CosmicSphereOcclusion(input.world, input.droplet);
        b.emission = ClampHuePreserving(light, 6.0) / max(alpha, .05);
        b.alpha = alpha;
    }
    else
    {
        float2 q = input.uv * 2.0 - 1.0;
        float plate = length(q);
        float r = max(plate * LightCoronaHalfOS / LightPhotosphereRadiusOS, 1e-3);   // 광구 반지름 단위(판 끝 2.07)
        float2 dir = q / max(plate, 1e-4);
        // 코로나 섬유: 굵은 줄기 + 가는 섬유. 반경 좌표를 시간에 따라 밀어 바깥으로 천천히 흘러 나간다.
        float coarse = CosmicSunNoise(float3(dir * 6.5 + seed, r * .8 - time * .10));
        float fine = CosmicSunNoise(float3(dir * 19.0 + seed * 2.0, r * 1.4 - time * .18));
        float fibers = .40 + .85 * coarse * coarse + .55 * fine * lerp(.6, 1.0, detail);
        // 이동 중 광구는 한 축이 눌린다(squash = 가장 작은 축 / 가장 큰 축, 정지 1). 코로나를 눌린 윤곽부터 시작해
        // 광구와 코로나 사이에 어두운 틈이 생기지 않는다. 정지 상태(squash 1)는 예전과 같다.
        float squash = input.elementData.y > .05 ? saturate(input.elementData.y) : 1.0;
        float fall = exp(-(r - squash) * lerp(3.4, 2.7, detail));
        // 광구 가장자리와 살짝 겹쳐 시작해 윤곽에 어두운 선이 남지 않는다.
        float inner = smoothstep(.90 * squash, squash, r);
        float outer = 1.0 - smoothstep(.55, 1.0, plate);
        // 6갈래 회절 글레어: 아주 가늘고 짧다(광구 밖 반지름 .2 안에서 대부분 녹는다).
        float angle = atan2(dir.y, dir.x);
        float glare = pow(abs(cos(3.0 * angle + 1.5707963)), 120.0) * exp(-(r - 1.0) * 5.0) * .45;
        float3 light = (float3(1.0, .74, .38) * fall * fibers + float3(1.0, .90, .70) * glare)
            * inner * outer * (.85 + .9 * attack) * _EmissionStrength;
        float alpha = saturate(dot(light, float3(.2126, .7152, .0722)) * 1.4);
        b.emission = ClampHuePreserving(light, 6.0) / max(alpha, .05);
        b.alpha = alpha;
    }
}

// ---------------------------------------------------------------------------
// 암흑물질 B안 "Cosmic Web Void"(Tools/Art/element_dark_matter.py). R .85 굴절 껍질 / .2 공허 핵 / .55 필라멘트.
// Phase 2 2차 반려 수정: 선명한 보라 선이 핵 밖으로 곧게 뻗어 가시 공처럼 보이던 것을, 넓고 부드러운 남보라·인디고
// 볼륨 안개 속에서 섬세한 은청 별빛 기류가 핵 쪽으로 빨려 드는 3D 코스믹 웹 보이드로 바꿨다(원형 고리 무늬 없음).
//  - 껍질: 특이 등온 구(SIS) 렌즈. 상 θ의 광원은 β = θ - θE·θ̂라 아인슈타인 반경 안은 반대편 배경이 뒤집힌다.
//    장면 색은 픽셀마다 한 번만 읽는다. 렌즈 위에 핵 쪽으로 짙어지는 인디고 연기 안개를 얹어 핵 경계와 렌즈를 녹인다.
//    윤곽 림은 잘게 끊긴 아주 옅은 은청(≤ .12)만 남겨 원형 선으로 읽히지 않는다.
//  - 핵: 알베도 0의 칠흑. 경계는 움직이는 잡음으로 연기처럼 녹고 가장자리에 짙은 인디고 연기가 스민다.
//  - 필라멘트: 단면 전체에 넓게 깔리는 남보라·인디고(#1E1248 → #4E3AA8) 연기 띠 + 가운데 아주 가는 은청(#B8CAFF)
//    별빛 기류. 기류는 끝 → 핵 방향으로 흐른다. 가닥 끝·이음 가닥 양 끝은 길게 녹아 바깥으로 풀린다.
static const float DarkShellToCoreRatio = .34 / .19;
static const float3 DarkIndigoDeep = float3(.0129, .0060, .0648);   // #1E1248 (선형)
static const float3 DarkIndigo = float3(.0762, .0423, .392);        // #4E3AA8 (선형)
static const float3 DarkSilver = float3(.479, .591, 1.0);           // #B8CAFF (선형)
// Phase 2 3차: 군데군데 점화·맥동하는 보라-바이올렛 에너지(선형 HDR). 자수정의 각진 마젠타 프리즘과 달리 부드러운 잡음 덩어리로만 쓴다.
static const float3 DarkVioletLow = float3(.85, .20, 1.55);
static const float3 DarkVioletHigh = float3(1.15, .35, 1.95);

// 최소·전투 줌(디테일 0)에서 띠 알파 하한·보라 노드 휘도·크기를 끌어올리는 배율(1.65 → 근접 1).
float DarkMatterReadabilityLift()
{
    return lerp(1.65, 1.0, saturate(_LegionElementDetail));
}

void DarkMatterBody(Varyings input, float3 view, float time, inout BodySurface b)
{
    float part = input.detail.x;
    float seed = input.elementData.x;
    float attack = input.action.x, hit = input.action.y;
    float3 shapeN = SafeNormalize(input.normal);
    float facing = dot(shapeN, view);
    float mu = saturate(abs(facing));
    float lift = DarkMatterReadabilityLift();
    b.albedo = 0;
    b.roughness = .9;
    b.unlit = 1;
    if (part > .7)
    {
        float front = step(0.0, facing);
        float lensWeight = smoothstep(.12, .62, mu) * front;
        float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
        float2 centerUV = WaterSceneUV(input.droplet.xyz);
        float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
        float4 centerCS = TransformWorldToHClip(input.droplet.xyz);
        float shellUV = input.droplet.w * DarkShellToCoreRatio * abs(UNITY_MATRIX_P[1][1]) * .5 / max(centerCS.w, 1e-3);
        float thetaE = shellUV * (.55 + .22 * attack + .08 * sin(time * .9 + seed));
        float2 theta = (screen - centerUV) * float2(aspect, 1.0);
        float2 beta = theta - thetaE * theta / max(length(theta), 1e-5);
        float3 lensed = SampleSceneColor(saturate(centerUV + beta / float2(aspect, 1.0))) * float3(.86, .88, 1.05);
        // 인디고 연기 안개: 핵 쪽(mu → 1)으로 짙고 윤곽으로 녹는다. 두 겹 잡음이 천천히 소용돌이치며 안개를 조각내
        // 꽉 찬 원판(도넛)으로 읽히지 않는다.
        float smoke = CosmicSunNoise(input.local * 6.0 + float3(time * .12, -time * .09, seed));
        float wisps = CosmicSunNoise(input.local * 15.0 + float3(-time * .21, time * .14, seed * 2.0));
        float hazeMask = smoothstep(.15, .80, mu) * smoothstep(.25, .75, smoke) * (.6 + .6 * wisps) * front;
        float3 haze = lerp(DarkIndigoDeep, DarkIndigo, saturate(smoke * 1.2 - .1)) * 1.6 * (1.0 + .5 * attack);
        float broken = smoothstep(.55, .80, CosmicSunNoise(input.local * 9.0 + float3(0, time * .25, seed)));
        float rimMask = pow(1.0 - mu, 3.0) * front * broken;
        float3 rim = float3(.62, .72, .95) * rimMask * .12 * (1.0 + .6 * hit);
        float hazeAlpha = hazeMask * .50;
        // 안개 속 보라 성운 포켓: 저주파 3D 잡음이라 껍질 위에 2~3곳만 비대칭으로 떠오르고 숨 쉬듯 밝아졌다 잦아든다.
        float pocketField = CosmicSunNoise(input.local * 3.4 + float3(seed * 1.7, time * .05, -seed));
        float breathe = .55 + .45 * sin(time * 1.25 + pocketField * 11.0 + seed);
        float pocketAlpha = smoothstep(.62 - .05 * (lift - 1.0), .88, pocketField) * smoothstep(.10, .55, mu) * front
            * breathe * (.55 + .45 * smoke) * .42 * lift;
        float3 pocket = ClampHuePreserving(lerp(DarkVioletLow, DarkVioletHigh, wisps) * (1.0 + .5 * attack), 3.0);
        float alpha = saturate(lensWeight + rimMask * .5 + hazeAlpha + pocketAlpha);
        b.emission = (lensed * lensWeight * (1.0 - hazeAlpha) + haze * hazeAlpha + rim + pocket * pocketAlpha) / max(alpha, .05);
        b.alpha = alpha;
    }
    else if (part < .4)
    {
        float smoke = CosmicSunNoise(input.local * 15.0 + float3(time * .5, -time * .35, seed)) - .5;
        // 칠흑 핵의 경계에 짙은 인디고 연기가 스며 바깥 안개와 이어진다.
        b.emission = DarkIndigo * pow(1.0 - mu, 2.5) * (.55 + 1.2 * max(smoke, 0.0));
        b.alpha = smoothstep(.04, .30, mu + .22 * smoke);
    }
    else
    {
        // 넓은 관을 연기 같은 성운 띠로 그린다. 단면 위치는 시선 각 mu(가운데 1 → 윤곽 0)로 읽는다.
        //  - 단면 위치 s: 법선을 시선·관 방향(MikkTSpace 접선 = UV.x 방향)에 모두 수직인 축에 투영한다(번개와 같은 방식).
        //    면 수가 적은 관에서도 윤곽에서 |s| → 1이 되어 가장자리가 각진 막대가 아니라 부드럽게 녹는다.
        //  - 기류: 가운데 아주 가는 은청 가닥. 밝은 덩어리가 끝 → 핵 방향으로 흐른다. fwidth로 폭을 1px 이상 둬
        //    전투 줌(정점 단계가 관을 최소 반폭으로 부풀린다)에서도 끊긴 점이 아니라 이어진 흐름이 된다.
        float g = input.detail.y;
        float kind = input.detail.z;   // 0 주 가닥, .5 곁가지, 1 이음 가닥
        float along = saturate(input.uv.x);
        float stream = pow(.5 + .5 * sin((along * 5.0 + time * .45 + g * 7.0) * 6.2831853), 8.0);
        float smoke = CosmicSunNoise(input.local * 9.0 + float3(time * .30, -time * .20, g * 9.0));
        float wisps = CosmicSunNoise(input.local * 23.0 + float3(-time * .40, time * .25, g * 5.0));
        float3 acrossAxis = cross(view, input.tangent.xyz);
        float acrossLength = length(acrossAxis);
        float s = acrossLength > .05 ? abs(dot(shapeN, acrossAxis / acrossLength)) : sqrt(saturate(1.0 - mu * mu));
        // 띠는 가운데에서 윤곽까지 넓고 완만하게 옅어지고, 잡음이 가장자리를 뜯어 연기처럼 번진다.
        float veil = pow(saturate(1.0 - s / (.75 + .25 * smoke)), 1.2);
        float coreWidth = max(.16, 1.3 * fwidth(s));
        // 은청 기류는 흐르는 밝은 덩어리에서만 빛나고 나머지는 거의 꺼져 딱딱한 선으로 이어 보이지 않는다.
        float core = (1.0 - smoothstep(0.0, coreWidth, s)) * (.06 + .94 * stream) * lerp(1.0, .6, step(.25, kind));
        float3 nebula = lerp(DarkIndigoDeep, DarkIndigo, saturate(.25 + .75 * smoke)) * lerp(1.0, lift, .7);
        float3 light = (nebula * (1.0 + .7 * wisps) + DarkSilver * core * 1.1)
            * (1.0 + .8 * attack + .4 * hit) * _EmissionStrength;
        // 보라 발광 노드: 3D 잡음(물체 좌표라 겹친 가닥·갈림점은 같은 값으로 함께 빛난다) × 가닥 위상 g × 진행파 along.
        // 이음 가닥 양 끝(다른 가닥과 만나는 매듭)·주 가닥 가운데(이음·곁가지가 갈라지는 교차점)·곁가지 끝 근방은
        // 문턱을 낮춰 더 자주 점화한다. 최소·전투 줌에서는 문턱을 조금 낮춰(노드가 커진다) 알파(화면 휘도)를 lift배로 올린다.
        float liftAmount = saturate((lift - 1.0) / .65);
        float junction = kind > .75 ? 1.0 - sin(3.14159265 * along)
            : kind > .25 ? smoothstep(.70, .92, along) : smoothstep(.20, .45, along) * (1.0 - smoothstep(.70, .90, along));
        float nodeField = CosmicSunNoise(input.local * 7.0 + float3(time * .18, -time * .12, g * 13.0));
        float threshold = .66 - .10 * junction - .03 * liftAmount;
        float travel = .5 + .5 * sin(along * 6.0 - time * 1.8 + g * 6.2831853);
        float flicker = .65 + .35 * sin(time * 3.1 + g * 17.0 + nodeField * 9.0);
        float node = smoothstep(threshold, threshold + .10, nodeField) * (.2 + .8 * travel * travel) * flicker;
        float3 violet = lerp(DarkVioletLow, DarkVioletHigh, saturate(wisps * 1.2)) * (1.0 + .6 * attack);
        // 더하지 않고 노드 자리의 색을 바이올렛으로 바꾼다. 은청·인디고 위에 더하면 ACES·블룸에서 분홍빛 흰색으로 날아간다.
        light = lerp(light, violet, saturate(node));
        // 주 가닥·곁가지는 끝으로 길게 녹아 바깥으로 풀리고, 이음 가닥은 양 끝이 녹아 다른 가닥 속으로 스민다.
        float fade = kind > .75 ? smoothstep(0.0, .30, along) * (1.0 - smoothstep(.70, 1.0, along))
            : 1.0 - smoothstep(kind > .25 ? .70 : .45, 1.0, along);
        // 최소·전투 줌에서는 연기 띠 가운데에 알파 하한(.16)을 두고 lift배로 올려 배경과 또렷이 분리한다.
        // 띠 가장자리(veil → 0)는 올리지 않아 가닥 사이의 어두운 틈이 남고 꽉 찬 원판·고리로 뭉치지 않는다.
        float veilAlpha = veil * (.22 + .34 * smoke) * (.7 + .6 * wisps);
        veilAlpha = max(veilAlpha, .16 * veil * veil * liftAmount) * lerp(1.0, lift, veil * veil);
        // 보라 노드는 가닥 끝이 녹는 구간에서도 조금 더 오래 남는다(sqrt(fade)).
        float nodeAlpha = node * (.4 + .6 * veil) * .32 * lift;
        float alpha = saturate(saturate(veilAlpha + core * .45) * fade + nodeAlpha * sqrt(fade));
        alpha *= 1.0 - CosmicSphereOcclusion(input.world, input.droplet);
        b.emission = ClampHuePreserving(light, 3.0);
        b.alpha = alpha;
    }
}

// ---------------------------------------------------------------------------
// 중력: 3D 강착 블랙홀(Tools/Art/element_gravity_disk.py). R .2 사건의 지평선 / .55 강착 원반 / .85 닫힌 렌즈 고리
// / .95 슈바르츠실트 렌즈 원판(2차 반려 수정, 아래 GravityLens).
// 원반 UV = ((r - 3rs)/6rs, φ/2π)라 아래 수식이 예전 렌즈 룩업과 같은 원반 좌표에서 돈다.
// 고리 UV = (반경 비율 0 안 → 1 바깥, ψ/2π). ψ는 화면 극각(0 오른쪽, 90° 위)이고 0과 1에서 정확히 맞물린다.
// 케플러 차등 회전 가스, 흑체 온도, 도플러 빔잉·중력 적색 이동은 예전 2D 판의 수식을 그대로 옮겼다.
// 장면 색은 렌즈 원판만 픽셀마다 한 번 읽는다(원반·고리·지평선은 읽지 않는다).
#define GRAVITY_DISK_IN_RS 3.0
#define GRAVITY_DISK_OUT_RS 9.0
// cos(22도): 메시를 구운 카메라의 원반면 위 고도(element_gravity_disk.py VIEW_INCLINATION)
#define GRAVITY_COS_INCLINATION 0.92718
// 표현 조절값(밸런스 수치 아님). 실제 궤도 속도의 일부만 써서 후퇴 쪽도 주황으로 남긴다.
#define GRAVITY_BEAMING 0.8
#define GRAVITY_SPIN 0.55
#define GRAVITY_FLOW_PERIOD 7.0
// Phase 1 판(.85)보다 원반 휘도를 크게 올린다(측정: 계획서 8절). 상한은 아래 ClampHuePreserving(3.0)이 맡는다.
#define GRAVITY_DISK_GAIN 3.4
// 닫힌 고리 위를 도는 빛줄기의 회전 속도(바퀴/초). 원반 케플러 회전과 같은 방향(화면 반시계, ψ 증가)이다.
#define GRAVITY_RING_TURN_RATE 0.16

float GravityHash(float2 cell)
{
    return frac(sin(dot(cell, float2(23.71, 41.37))) * 1742.31);
}

// y축으로 period 칸마다 반복하는 값 노이즈. 방위각을 이음매 없이 한 바퀴 감싼다.
float GravityOrbitNoise(float2 p, float period)
{
    float2 cell = floor(p);
    float2 blend = frac(p);
    blend = blend * blend * (3.0 - 2.0 * blend);
    float y0 = cell.y - period * floor(cell.y / period);
    float y1 = y0 + 1.0 >= period ? 0.0 : y0 + 1.0;
    float a = GravityHash(float2(cell.x, y0));
    float b = GravityHash(float2(cell.x + 1.0, y0));
    float c = GravityHash(float2(cell.x, y1));
    float d = GravityHash(float2(cell.x + 1.0, y1));
    return lerp(lerp(a, b, blend.x), lerp(c, d, blend.x), blend.y);
}

// 원반 가스: 궤도 방향으로 길게 늘어난 가닥. 나선 위상(log r)으로 감겨 들어가는 팔을 만든다.
float GravityGasLayers(float r, float turn, float offset, float detail)
{
    float spiral = turn + 0.17 * log(r);
    float gas = GravityOrbitNoise(float2(3.1 * r + offset, 16.0 * spiral), 16.0);
    float weight2 = saturate(detail * 2.0);
    float weight3 = saturate(detail * 2.0 - 1.0);
    [branch] if (weight2 > 0.0)
    {
        float fine = GravityOrbitNoise(float2(7.3 * r - offset, 32.0 * spiral + 0.37), 32.0);
        gas = lerp(gas, gas * (0.45 + 1.1 * fine), weight2);
        [branch] if (weight3 > 0.0)
        {
            float hair = GravityOrbitNoise(float2(17.0 * r + 0.5 * offset, 64.0 * spiral + 0.71), 64.0);
            gas = lerp(gas, gas * (0.6 + 0.8 * hair), weight3);
        }
    }
    return gas;
}

// 케플러 차등 회전 ω ∝ r^-1.5. 전단이 끝없이 감기지 않도록 반 주기 어긋난 두 위상을 삼각 가중으로 섞는다.
float GravityDiskGas(float r, float phi, float time, float seed, float detail)
{
    float omega = GRAVITY_SPIN * pow(GRAVITY_DISK_IN_RS / r, 1.5);
    float cycle = time / GRAVITY_FLOW_PERIOD + seed;
    float phaseA = frac(cycle);
    float phaseB = frac(cycle + 0.5);
    float turn = phi * 0.15915494;
    float gasA = GravityGasLayers(r, turn - omega * phaseA * GRAVITY_FLOW_PERIOD * 0.15915494,
        7.3 * floor(cycle), detail);
    float gasB = GravityGasLayers(r, turn - omega * phaseB * GRAVITY_FLOW_PERIOD * 0.15915494 + 0.5,
        7.3 * floor(cycle + 0.5) + 3.1, detail);
    float weightA = 1.0 - abs(2.0 * phaseA - 1.0);
    float gas = lerp(gasB, gasA, weightA);
    return gas * gas * (3.0 - 2.0 * gas);
}

// 관측 온도(도플러·중력 적색 이동 포함)에 따른 흑체 근사 색. 0.8 근처가 백색, 위로 청백, 아래로 주황-적색.
float3 GravityBlackbody(float heat)
{
    float3 color = lerp(float3(0.55, 0.07, 0.015), float3(1.0, 0.28, 0.05), saturate((heat - 0.25) / 0.25));
    color = lerp(color, float3(1.0, 0.70, 0.42), saturate((heat - 0.5) / 0.3));
    color = lerp(color, float3(0.85, 0.88, 0.95), saturate((heat - 0.72) / 0.2));
    return lerp(color, float3(0.25, 0.47, 1.0), saturate((heat - 0.92) / 0.28));
}

// 닫힌 360° 렌즈 고리: 원반 뒷면 빛이 그림자를 한 바퀴 감싼다. 끝을 자르는 페이드는 없다.
//  - 단면: 안쪽(광자 구 쪽)이 뜨거운 황백, 바깥으로 주황. 가장자리는 가우스로 부드럽게 녹는다.
//  - 위쪽 1차 상이 가장 밝고 아래 2차 상은 조금 어둡다(sin ψ로 연속 변화).
//  - 도플러: 왼쪽(cos ψ < 0)이 다가와 청백·더 밝고, 오른쪽은 뜨거운 주황-금색이다.
//  - 흐름: 고리 둘레 u = ψ/2π를 따라 여러 가닥의 빛줄기와 혜성형 광점이 한 방향(ψ 증가)으로 돈다.
//    모든 둘레 주기가 정수라 u = 0과 1이 같은 값이 되어 이음매가 없다.
void GravityRing(Varyings input, float time, float seed, float detail, float boost, inout BodySurface b)
{
    float f = saturate(input.uv.x);
    float u = input.uv.y;
    float psi = u * 6.2831853;
    float turn = time * GRAVITY_RING_TURN_RATE + seed;
    float s = u - turn;
    // 가닥 세 줄(반경 위치가 천천히 흔들린다). 각 가닥을 따라 늘어난 잡음이 흐른다(둘레 주기 정수).
    float lanes = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float center = .22 + .28 * i + .05 * sin(psi * (2 + i) + time * .7 + i * 2.1);
        float width = lerp(.10, .07, detail);
        float lane = exp(-.5 * pow((f - center) / width, 2.0));
        float period = 24.0 + 16.0 * i;   // 정수 주기(24·40·56칸)
        float streak = GravityOrbitNoise(float2(i * 3.7 + f * 2.0, s * period), period);
        // 세제곱으로 가닥 사이에 어두운 틈을 남겨 흐름이 눈에 보인다.
        lanes += lane * (.12 + 1.6 * streak * streak * streak);
    }
    // 혜성형 광점 5개: 진행 방향(ψ 증가) 앞이 밝은 머리, 뒤로 꼬리가 끌린다.
    float slot = s * 5.0 + .37;
    float head = frac(slot);
    // 머리는 head ≈ .88에서 가장 밝고 앞쪽 12%에 걸쳐 부드럽게 꺼진다(급한 앞끝은 고리의 이음매처럼 보였다).
    float comet = exp(-(1.0 - head) * 7.0) * (1.0 - smoothstep(.80, 1.0, head)) * 2.2;
    // 광점 번호를 5로 감아(0~4) 고리를 한 바퀴 돌아도 같은 광점이 같은 반경 줄을 탄다.
    float index = floor(slot) - 5.0 * floor(floor(slot) / 5.0);
    float cometLane = exp(-.5 * pow((f - (.35 + .2 * sin(index * 2.3))) / .16, 2.0));
    float profile = exp(-.5 * pow((f - .42) / .32, 2.0));
    float lower = saturate(-sin(psi));
    float approach = -cos(psi);
    float doppler = 1.0 / (1.0 - .42 * approach);
    float heat = (.90 - .32 * f) * doppler * lerp(1.0, .92, lower);
    float light = (lanes * .9 + comet * cometLane * 3.0) * profile * doppler * doppler * lerp(1.0, .80, lower);
    float3 emission = ClampHuePreserving(GravityBlackbody(heat) * light * 2.2 * boost * _EmissionStrength, 3.0);
    float alpha = saturate(profile * (.15 + 1.0 * lanes + 1.5 * comet * cometLane)) * lerp(1.0, .9, lower);
    b.emission = emission / max(alpha, .02);
    b.alpha = alpha * (1.0 - CosmicSphereOcclusion(input.world, input.droplet));
}

// 실시간 경량 슈바르츠실트 중력 렌즈(Phase 2 2차 반려 수정). 루프·룩업 텍스처 없이 픽셀마다 장면 색을 한 번 읽는다.
//  - 충돌 매개변수 b(rs 단위)는 화면에서 픽셀과 블랙홀 중심 사이 거리다. 그림자 경계 b_c = 3√3/2 안쪽은 지평선 구가 덮는다.
//  - 편향각 α(b) = 2/b + 15π/(16b²) + 0.35·ln(1 + b_c / max(b - b_c, .08)).
//    앞 두 항은 약한 장 전개(2차까지), 로그 항은 광자 구 근처의 강한 장 발산(Bozza 2002 형태)을 경량화한 것이다.
//  - 박막 렌즈 식: 광원 위치 β = b - K·α(b). K는 렌즈 뒤 배경까지의 유효 거리(rs)다. β < 0이면 반대편 배경이 비쳐
//    아인슈타인 고리처럼 뒤집힌다. |β|는 원판 반지름 안으로 잘라 화면 밖을 읽지 않는다.
//  - 원판 가장자리(UV.x .62 → .98)에서 왜곡과 알파를 함께 0으로 녹여 원판 경계에 이음매가 없다.
#define GRAVITY_CRITICAL_B 2.5980762
// 표현 조절값(밸런스 수치 아님). K = 6이면 아인슈타인 고리(b = K·α(b))가 약 4.85rs로 렌즈 고리 바깥 가장자리(4.8rs)와 맞는다.
#define GRAVITY_LENS_DISTANCE_RS 6.0
#define GRAVITY_LENS_RADIUS_RS 9.0

float GravityDeflection(float b)
{
    return 2.0 / b + 2.9452431 / (b * b) + .35 * log(1.0 + GRAVITY_CRITICAL_B / max(b - GRAVITY_CRITICAL_B, .08));
}

void GravityLens(Varyings input, float detail, float boost, inout BodySurface b)
{
    float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
    float2 centerUV = WaterSceneUV(input.droplet.xyz);
    float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
    float4 centerCS = TransformWorldToHClip(input.droplet.xyz);
    // 1rs의 화면 높이(UV). droplet.w는 지평선 구 반지름(그림자 반경 × 1.004)이다.
    float rsUV = max(input.droplet.w / (GRAVITY_CRITICAL_B * 1.004) * abs(UNITY_MATRIX_P[1][1]) * .5 / max(centerCS.w, 1e-3), 1e-6);
    float2 theta = (screen - centerUV) * float2(aspect, 1.0);
    float thetaLength = length(theta);
    float2 direction = theta / max(thetaLength, 1e-6);
    float distanceRs = thetaLength / rsUV;
    float impact = max(distanceRs, GRAVITY_CRITICAL_B + .02);
    float edge = 1.0 - smoothstep(.62, .98, saturate(input.uv.x));
    float bend = GravityDeflection(impact) * GRAVITY_LENS_DISTANCE_RS * edge * _LensStrength;
    float source = clamp(impact - bend, -GRAVITY_LENS_RADIUS_RS, GRAVITY_LENS_RADIUS_RS);
    float3 lensed = SampleSceneColor(saturate(centerUV + direction * source * rsUV / float2(aspect, 1.0)));
    // 그림자 바로 바깥의 얇은 광자 고리(지평선 구 2.61rs와 렌즈 고리 안쪽 2.82rs 사이). 폭은 1px 이상, 왼쪽(다가오는 쪽) 청백.
    float ringWidth = max(.09, 1.2 * fwidth(distanceRs));
    float photon = exp(-pow((distanceRs - GRAVITY_CRITICAL_B * 1.045) / ringWidth, 2.0));
    float approach = saturate(-direction.x);
    float3 photonLight = lerp(float3(1.6, .95, .55), float3(1.15, 1.25, 1.6), approach) * photon * (.7 + .8 * approach)
        * 1.4 * boost * _EmissionStrength;
    float lensAlpha = saturate(edge * 1.6);
    float alpha = saturate(lensAlpha + photon);
    b.emission = (lensed * lensAlpha + ClampHuePreserving(photonLight, 3.0)) / max(alpha, .02);
    b.alpha = alpha;
}

void GravityBody(Varyings input, float3 view, float time, inout BodySurface b)
{
    float part = input.detail.x;
    float seed = frac(input.elementData.x * .15915494);
    float detail = saturate(_LegionElementDetail);
    float boost = 1.0 + .28 * input.action.x + .31 * input.action.y;
    float3 shapeN = SafeNormalize(input.normal);
    float mu = saturate(abs(dot(shapeN, view)));
    b.albedo = 0;
    b.roughness = .9;
    b.unlit = 1;
    if (part > .9)
    {
        GravityLens(input, detail, boost, b);
        return;
    }
    if (part < .4)
    {
        // 칠흑 구의 윤곽에 1~2px 광자 고리. 다가오는 왼쪽(화면 -x)이 밝고 푸르다.
        float ring = saturate(1.0 - mu / max(fwidth(mu) * 1.6, 1e-4));
        float approach = saturate(.5 - .5 * dot(shapeN, UNITY_MATRIX_V[0].xyz));
        b.emission = lerp(float3(1.55, .80, .42), float3(1.05, 1.15, 1.45), approach) * ring * (.55 + .9 * approach) * 1.6 * boost;
        b.alpha = 1;
        return;
    }
    if (part > .7)
    {
        GravityRing(input, time, seed, detail, boost, b);
        return;
    }
    float r = GRAVITY_DISK_IN_RS + (GRAVITY_DISK_OUT_RS - GRAVITY_DISK_IN_RS) * saturate(input.uv.x);
    float phi = input.uv.y * 6.2831853;
    // 바깥 가장자리 페이드를 7.2rs부터 시작해 원반이 링 안을 넓게 채운다(Phase 2 폴리시, 예전 5.6rs).
    float band = smoothstep(GRAVITY_DISK_IN_RS, GRAVITY_DISK_IN_RS + .35, r) * (1.0 - smoothstep(7.2, GRAVITY_DISK_OUT_RS, r));
    float gas = GravityDiskGas(r, phi + seed * 6.2831853, time + 8.0 * seed, seed, detail);
    float density = band * (.12 + .88 * gas);
    // 왼쪽(x < 0)이 다가온다. cosθ = -cosφ cos i. 중력 적색 이동 sqrt(1 - rs/r)을 곱해 관측 온도를 얻는다.
    float beta = GRAVITY_BEAMING * sqrt(.5 / (r - 1.0));
    float doppler = sqrt(1.0 - beta * beta) / (1.0 + beta * cos(phi) * GRAVITY_COS_INCLINATION);
    // 온도 배율 1.2(예전 1.45): 다가오는 쪽만 청백으로 남기고 원반 대부분을 주황~황금색(색상 25~45°)으로 둔다.
    float heat = doppler * sqrt(1.0 - 1.0 / r) * pow(GRAVITY_DISK_IN_RS / r, .6) * 1.2;
    // 실제 빔잉(δ^3~4)은 후퇴 쪽을 거의 지우므로 δ^2로 완화해 양쪽 색이 남게 한다.
    // 반경 감쇠 r^-1.2(예전 1.4): 바깥 주황·암적 띠가 어둠에 묻히지 않는다.
    float light = GRAVITY_DISK_GAIN * density * pow(GRAVITY_DISK_IN_RS / r, 1.2) * doppler * doppler;
    float3 emission = ClampHuePreserving(GravityBlackbody(heat) * light * boost * _EmissionStrength, 3.0);
    float alpha = saturate(density * 3.0);
    // 블렌딩이 알파를 곱하므로 빛을 알파로 나눠 가산처럼 더한다. 가림·페이드는 알파에만 곱해 빛과 함께 줄어든다.
    b.emission = emission / max(alpha, .02);
    b.alpha = alpha * (1.0 - CosmicSphereOcclusion(input.world, input.droplet));
}

// ---------------------------------------------------------------------------
// 자기장 A안(Tools/Art/element_magnet_field.py). R .2 크롬 구 코어 / .85 쌍극자 자력선 관 8개. 불투명이다.
//  - 코어: 금속성 1·거칠기 .2 크롬. 우주 반사 환경·HDR 큐브 반사·공용 키라이트가 형태를 세운다.
//    위 N극 코발트(#2E6BFF), 아래 S극 진홍(#E8402A) 극관이 빛난다(비율 보존 상한 3.0).
//  - 관: UV.x = 장선 위치 τ(N 0 → S 1). 메시가 asinh(tanλ) = ∫secλ dλ로 구워 두어
//    τ가 일정하게 늘면 위도 속도가 cosλ에 비례해 극 근처에서 느려진다. 플라스마 덩어리가 N→S로 흐르고
//    공격 때 빨라진다. 색은 N 쪽 일렉트릭 블루에서 S 쪽 진홍으로 바뀐다.
//  - Phase 3 rev2: 정점 단계가 3D 세차운동과 관의 알펜 파동을, 여기서는 2단 펄스 캐스케이드·코어 빛줄기·극 오로라 링을 맡는다.
// 플라스마 덩어리: 앞쪽은 가파르게 끊기고 뒤쪽은 길게 끌린다.
float MagnetismPulse(float f)
{
    return pow(saturate(f / 0.88), 5.0) * (1.0 - smoothstep(0.88, 1.0, f));
}

static const float MagnetismCoreRadiusOS = .20;

void MagnetismBody(Varyings input, float3 normal, float3 view, float time, inout BodySurface b)
{
    float part = input.detail.x;
    float seed = input.elementData.x;
    float attack = input.action.x, hit = input.action.y;
    float mu = saturate(abs(dot(SafeNormalize(input.normal), view)));
    b.alpha = 1;
    if (part < .5)
    {
        b.albedo = float3(.72, .74, .77);
        b.roughness = .2;
        float y = input.local.y / MagnetismCoreRadiusOS;
        // 극관을 넓혀(위도 약 21° 이상) 전투 줌에서도 파랑·빨강 두 극이 또렷하다.
        float north = smoothstep(.36, .70, y), south = smoothstep(.36, .70, -y);
        float3 space = ElementSpaceRadiance(reflect(-view, normal), input.world, 300.0, float3(.95, .95, 1.0));
        float glow = 1.0 + .25 * sin(time * 2.2 + seed) + .6 * attack + .4 * hit;
        float3 cap = (float3(.027, .147, 1.0) * north + float3(.807, .051, .023) * south) * 2.8 * glow;
        b.albedo *= 1.0 - .85 * saturate(north + south);
        // Phase 3 rev2: 살아 움직이는 자기장. 몸체 고정 좌표(local)의 자기축 방위각으로 무늬를 돌린다(정수 배 주기라 이음새 없음).
        float azimuth = atan2(input.local.z, input.local.x);
        // (1) 크롬 표면의 자기장 유도 빛줄기: 자오선 6줄이 축 둘레로 돌며 지나간다. 적도에서 가장 진하고 극관 안에서는 사라진다.
        float streak = pow(saturate(.5 + .5 * sin(azimuth * 6.0 - time * 1.6 + seed + 1.5 * y)), 24.0) * (1.0 - y * y) * (1.0 - saturate(north + south));
        float3 streakColor = lerp(float3(.85, .30, .22), float3(.30, .55, 1.0), saturate(y * .5 + .5));
        // (2) 극 오로라 링: 극관 바로 바깥 가장자리(위도 약 22°)에서 다섯 갈래로 소용돌이치며 맥동한다. N은 반시계, S는 시계 방향.
        float ringN = exp(-pow((y - .38) / .07, 2.0)), ringS = exp(-pow((-y - .38) / .07, 2.0));
        float swirlN = .45 + .55 * pow(saturate(.5 + .5 * sin(azimuth * 5.0 + time * 3.1 + 6.0 * y + seed)), 2.0);
        float swirlS = .45 + .55 * pow(saturate(.5 + .5 * sin(azimuth * 5.0 - time * 3.1 - 6.0 * y + seed)), 2.0);
        float beat = .70 + .30 * sin(time * 4.3 + seed) + .5 * attack;
        float3 aurora = (float3(.35, .85, 1.9) * ringN * swirlN + float3(1.9, .55, .30) * ringS * swirlS) * 1.5 * beat;
        b.emission = space * b.albedo + ClampHuePreserving((cap + aurora + streakColor * streak * .9) * _EmissionStrength, 3.0);
    }
    else
    {
        float tau = saturate(input.uv.x);
        float g = input.detail.y;
        // Phase 3 rev2 다중 위상 N→S 플라스마 펄스 캐스케이드: 가닥마다 속도 .75~1.1(공격 때 최대 2.8배),
        // 큰 덩어리 뒤를 1.55배 빠른 작은 덩어리가 쫓는 2단 펄스, 고주파 전류 지글거림.
        float strandSpeed = lerp(.75, 1.1, frac(g * 7.13 + .37)) * (1.0 + 1.8 * attack);
        float pulseMain = MagnetismPulse(frac(tau * 2.2 - time * strandSpeed - g * 1.7 - seed * .3));
        float pulseChase = MagnetismPulse(frac(tau * 3.4 - time * strandSpeed * 1.55 - g * 3.1 - seed * .5 + .5)) * .55;
        float jitter = .82 + .18 * sin(tau * 140.0 - time * 37.0 + g * 23.0) * sin(time * 13.0 + g * 5.0);
        float pulse = (pulseMain + pulseChase) * jitter;
        float warm = smoothstep(.45, .95, tau);
        float3 baseColor = lerp(float3(.10, .55, 1.65), float3(1.30, .34, .30), warm);
        float3 pulseColor = lerp(float3(.75, 1.65, 2.60), float3(2.30, .85, .45), warm);
        b.albedo = .02;
        b.roughness = .35;
        b.emission = ClampHuePreserving((baseColor * .8 * jitter + pulseColor * pulse * 1.3) * (.6 + .4 * sqrt(mu))
            * (1.0 + .3 * hit) * _EmissionStrength, 3.0);
    }
}

#endif
