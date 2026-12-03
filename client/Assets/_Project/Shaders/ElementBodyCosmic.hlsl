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

// 빛: 작은 3D 항성(Tools/Art/element_light_star.py). R .2 광구 / .85 홍염 아치 / .95 회절 스파이크 판.
//  - 광구: 쌀알 무늬 fbm(전투 2옥타브, 근접 4옥타브)과 흑점, 태양 관측의 2차 주연 감광
//    I(μ)=1-u1(1-μ)-u2(1-μ)²(u1≈.6, u2≈.2). 가장자리로 갈수록 온도가 낮아 붉다.
//  - 홍염: 관을 따라 흐르는 플라스마 띠(4~7초 주기). 공격 때 정점 단계에서 솟고 밝아진다.
//  - 스파이크: 정점 단계가 화면 평면으로 편 판. 끝으로 갈수록 감쇠, 가장자리는 프리즘처럼 파장별로 갈라진다.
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
        float spots = 0;
        [branch] if (detail > .01)
            spots = smoothstep(.60, .74, CosmicSunFbm(input.local * 3.3 + float3(seed * 3.7, time * .02, 0), 2)) * detail;
        float edge = 1.0 - mu;
        float limb = max(1.0 - .6 * edge - .2 * edge * edge, .12);
        float heat = limb * (.74 + .52 * cells) * (1.0 - .55 * spots);
        float3 color = lerp(float3(1.0, .50, .12), float3(1.0, .84, .50), smoothstep(.35, 1.0, heat)) * heat;
        b.emission = ClampHuePreserving(color * 1.45 * _EmissionStrength * (1.0 + .45 * attack + .3 * hit), 6.0);
        b.alpha = 1;
    }
    else if (part < .9)
    {
        float g = input.detail.y;
        float period = 4.0 + 3.0 * g;
        float flow = input.uv.x * 2.6 - time / period + g * 5.3;
        float bands = .35 + .65 * pow(.5 + .5 * sin(flow * 6.2831853), 3.0);
        float3 plasma = lerp(float3(1.0, .30, .06), float3(1.0, .66, .28), bands) * bands * (3.0 + 2.8 * attack);
        float alpha = saturate(pow(mu, .7) * (.55 + .45 * bands));
        alpha *= 1.0 - CosmicSphereOcclusion(input.world, input.droplet);
        b.emission = ClampHuePreserving(plasma * _EmissionStrength, 6.0);
        b.alpha = alpha;
    }
    else if (input.detail.z > .5)
    {
        // 코로나: 화면 평면 판 위에서 광구 밖으로 지수로 줄어드는 빛(e-폴딩 광구 반지름의 0.3배). 광구 안쪽은 비워 표면을 덮지 않는다.
        float2 q = input.uv * 2.0 - 1.0;
        float r = max(length(q) * .52 / LightPhotosphereRadiusOS, 1e-3);   // 광구 반지름 단위
        // 전투 줌(detail 0)은 e-폴딩을 짧게(광구의 .23배) 해 둥근 후광이 빛살을 덮지 않는다.
        float corona = exp(-(r - 1.0) * lerp(4.4, 3.3, detail)) * smoothstep(.95, 1.05, r) * (1.0 - smoothstep(.55, 1.0, length(q)));
        float streak = .75 + .25 * CosmicSunNoise(float3(atan2(q.y, q.x) * 3.0, r * 2.0 - time * .2, seed));
        float3 light = float3(1.0, .70, .34) * corona * streak * (.75 + .9 * attack) * _EmissionStrength;
        float alpha = saturate(corona * 1.5);
        b.emission = ClampHuePreserving(light, 6.0) / max(alpha, .05);
        b.alpha = alpha;
    }
    else
    {
        // 빛살: 끝까지 밝게 뻗다가 마지막 30%에서 사라져 코로나 바깥으로 뚜렷한 선이 남는다(Phase 2 폴리시).
        // 단면은 가운데 황금백 심, 끝으로 갈수록 판의 두 가장자리가 파랑·빨강으로 갈라지는 프리즘 번짐.
        float along = saturate(input.uv.x);
        float signedAcross = input.uv.y * 2.0 - 1.0;
        float across = abs(signedAcross);
        float falloff = (1.0 - .5 * along) * (1.0 - smoothstep(.70, 1.0, along));
        float core = pow(1.0 - across, 1.5);
        float3 prism = lerp(float3(.50, .75, 1.35), float3(1.35, .55, .22), signedAcross * .5 + .5);
        float dispersion = saturate(smoothstep(.45, .95, along) * .75 + smoothstep(.35, .9, across) * .35);
        float3 light = lerp(float3(1.0, .84, .52), prism, dispersion)
            * core * falloff * (4.8 + 2.2 * attack) * (.9 + .1 * sin(time * 3.1 + seed)) * _EmissionStrength;
        float alpha = saturate(core * falloff * 1.4);
        // 블렌딩이 알파를 곱하므로 빛의 양을 알파로 나눠 가산 발광처럼 더한다.
        b.emission = ClampHuePreserving(light, 6.0) / max(alpha, .05);
        b.alpha = alpha;
    }
}

// ---------------------------------------------------------------------------
// 암흑물질 B안 "Cosmic Web Void"(Tools/Art/element_dark_matter.py). R .85 굴절 껍질 / .2 공허 핵 / .55 필라멘트.
//  - 껍질: 특이 등온 구(SIS) 렌즈. 상 θ의 광원은 β = θ - θE·θ̂라 아인슈타인 반경 안은 반대편 배경이 뒤집힌다.
//    장면 색은 픽셀마다 한 번만 읽는다. 윤곽으로 갈수록 렌즈가 0으로 녹고, 끊긴 은청색 Fresnel 림(≤ .35)이 남는다.
//  - 핵: 알베도 0의 칠흑. 경계는 움직이는 잡음으로 연기처럼 녹는다(정점 단계 1.5% 호흡과 함께).
//  - 필라멘트: 남보라·인디고 → 은백. 물질 매듭이 끝에서 핵(노드) 쪽으로 흘러든다. 원형 고리 무늬는 없다.
static const float DarkShellToCoreRatio = .34 / .19;

void DarkMatterBody(Varyings input, float3 view, float time, inout BodySurface b)
{
    float part = input.detail.x;
    float seed = input.elementData.x;
    float attack = input.action.x, hit = input.action.y;
    float3 shapeN = SafeNormalize(input.normal);
    float facing = dot(shapeN, view);
    float mu = saturate(abs(facing));
    b.albedo = 0;
    b.roughness = .9;
    b.unlit = 1;
    if (part > .7)
    {
        float front = step(0.0, facing);
        float lensWeight = smoothstep(.12, .62, mu) * front;
        float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
        float2 centerUV = WaterSceneUV(input.droplet.xyz);
        float aspect = _ScreenParams.x / _ScreenParams.y;
        float4 centerCS = TransformWorldToHClip(input.droplet.xyz);
        float shellUV = input.droplet.w * DarkShellToCoreRatio * abs(UNITY_MATRIX_P[1][1]) * .5 / max(centerCS.w, 1e-3);
        float thetaE = shellUV * (.55 + .22 * attack + .08 * sin(time * .9 + seed));
        float2 theta = (screen - centerUV) * float2(aspect, 1.0);
        float2 beta = theta - thetaE * theta / max(length(theta), 1e-5);
        float3 lensed = SampleSceneColor(saturate(centerUV + beta / float2(aspect, 1.0))) * float3(.86, .88, 1.05);
        float broken = smoothstep(.38, .72, CosmicSunNoise(input.local * 7.0 + float3(0, time * .25, seed)));
        float rimMask = pow(1.0 - mu, 3.0) * front * broken;
        float3 rim = float3(.62, .72, .95) * rimMask * .35 * (1.0 + .6 * hit);
        float alpha = saturate(lensWeight + rimMask);
        b.emission = (lensed * lensWeight + rim) / max(alpha, .05);
        b.alpha = alpha;
    }
    else if (part < .4)
    {
        float smoke = CosmicSunNoise(input.local * 15.0 + float3(time * .5, -time * .35, seed)) - .5;
        b.emission = 0;
        b.alpha = smoothstep(.04, .30, mu + .22 * smoke);
    }
    else
    {
        // 넓은 관을 연기 같은 성운 띠로 그린다(Phase 2 폴리시). 단면 위치는 시선 각 mu(가운데 1 → 윤곽 0)로 읽는다.
        //  - 단면 위치 s: 법선을 시선·관 방향(MikkTSpace 접선 = UV.x 방향)에 모두 수직인 축에 투영한다(번개와 같은 방식).
        //    면 수가 적은 관에서도 윤곽에서 |s| → 1이 되어 가장자리가 각진 막대가 아니라 부드럽게 녹는다.
        //  - 띠: 남보라·인디고(#26185A → #5E46B8) 연기. 흐르는 잡음이 가장자리를 뜯는다.
        //  - 코어: 가운데 은청(#B8CAFF) 가닥. 매듭에서 조금 더 밝다. fwidth로 코어 폭을 픽셀 하나 이상으로 둬
        //    전투 줌(정점 단계가 관을 최소 반폭으로 부풀린다)에서도 끊긴 점이 아니라 이어진 선이 된다.
        float g = input.detail.y;
        float kind = input.detail.z;   // 0 주 가닥, .5 곁가지, 1 이음 가닥
        float along = saturate(input.uv.x);
        float knots = pow(.5 + .5 * sin((along * 4.0 + time * .3 + g * 7.0) * 6.2831853), 6.0);
        float smoke = CosmicSunNoise(input.local * 11.0 + float3(time * .35, -time * .22, g * 9.0));
        float3 acrossAxis = cross(view, input.tangent.xyz);
        float acrossLength = length(acrossAxis);
        float s = acrossLength > .05 ? abs(dot(shapeN, acrossAxis / acrossLength)) : sqrt(saturate(1.0 - mu * mu));
        // 띠는 가운데에서 윤곽까지 완만하게(대략 가우스) 옅어져 네온 관이 아니라 연기처럼 번진다.
        float veil = pow(saturate(1.0 - s / (.9 + .1 * smoke)), 1.6);
        float coreWidth = max(.30, 1.5 * fwidth(s));
        float core = (1.0 - smoothstep(0.0, coreWidth, s)) * (.6 + .4 * knots) * lerp(1.0, .55, kind);
        float3 nebula = lerp(float3(.0185, .0091, .102), float3(.112, .0612, .479), .5 + .5 * sin(g * 11.0 + along * 4.0));
        float3 silver = float3(.479, .591, 1.0);
        float3 light = (nebula * 1.5 * (.6 + .8 * smoke) + silver * core * 1.4)
            * (1.0 + .8 * attack + .4 * hit) * _EmissionStrength;
        float tipFade = 1.0 - smoothstep(.80, 1.0, along) * step(kind, .1);
        float alpha = saturate(veil * (.5 + .4 * smoke) + core * .45) * lerp(1.0, .75, step(.9, kind)) * tipFade;
        alpha *= 1.0 - CosmicSphereOcclusion(input.world, input.droplet);
        b.emission = ClampHuePreserving(light, 3.0);
        b.alpha = alpha;
    }
}

// ---------------------------------------------------------------------------
// 중력: 3D 강착 블랙홀(Tools/Art/element_gravity_disk.py). R .2 사건의 지평선 / .55 강착 원반 / .85 렌즈로 휜 뒷면 호.
// 원반·호 UV = ((r - 3rs)/6rs, φ/2π)라 아래 수식이 예전 렌즈 룩업과 같은 원반 좌표에서 돈다.
// 케플러 차등 회전 가스, 흑체 온도, 도플러 빔잉·중력 적색 이동은 예전 2D 판의 수식을 그대로 옮겼다. 장면 색은 읽지 않는다.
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
    if (part < .4)
    {
        // 칠흑 구의 윤곽에 1~2px 광자 고리. 다가오는 왼쪽(화면 -x)이 밝고 푸르다.
        float ring = saturate(1.0 - mu / max(fwidth(mu) * 1.6, 1e-4));
        float approach = saturate(.5 - .5 * dot(shapeN, UNITY_MATRIX_V[0].xyz));
        b.emission = lerp(float3(1.55, .80, .42), float3(1.05, 1.15, 1.45), approach) * ring * (.55 + .9 * approach) * 1.6 * boost;
        b.alpha = 1;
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
    if (part > .7)
        // 뒷면 호: G는 호 끝 페이드, B 1은 아래쪽 2차 상(더 어둡다).
        alpha *= smoothstep(0.0, .35, input.detail.y) * lerp(1.0, .6, input.detail.z);
    b.alpha = alpha * (1.0 - CosmicSphereOcclusion(input.world, input.droplet));
}

// ---------------------------------------------------------------------------
// 자기장 A안(Tools/Art/element_magnet_field.py). R .2 크롬 구 코어 / .85 쌍극자 자력선 관 8개. 불투명이다.
//  - 코어: 금속성 1·거칠기 .2 크롬. 우주 반사 환경·HDR 큐브 반사·공용 키라이트가 형태를 세운다.
//    위 N극 코발트(#2E6BFF), 아래 S극 진홍(#E8402A) 극관이 빛난다(비율 보존 상한 3.0).
//  - 관: UV.x = 장선 위치 τ(N 0 → S 1). 메시가 asinh(tanλ) = ∫secλ dλ로 구워 두어
//    τ가 일정하게 늘면 위도 속도가 cosλ에 비례해 극 근처에서 느려진다. 플라스마 덩어리가 N→S로 흐르고
//    공격 때 빨라진다. 색은 N 쪽 일렉트릭 블루에서 S 쪽 진홍으로 바뀐다.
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
        b.emission = space * b.albedo + ClampHuePreserving(cap * _EmissionStrength, 3.0);
    }
    else
    {
        float tau = saturate(input.uv.x);
        float g = input.detail.y;
        float speed = .30 * (1.0 + 1.8 * attack);
        float pulse = MagnetismPulse(frac(tau * 2.2 - time * speed - g * 1.7 - seed * .3));
        float warm = smoothstep(.45, .95, tau);
        float3 baseColor = lerp(float3(.10, .55, 1.65), float3(1.30, .34, .30), warm);
        float3 pulseColor = lerp(float3(.75, 1.65, 2.60), float3(2.30, .85, .45), warm);
        b.albedo = .02;
        b.roughness = .35;
        b.emission = ClampHuePreserving((baseColor * .8 + pulseColor * pulse * 1.3) * (.6 + .4 * sqrt(mu))
            * (1.0 + .3 * hit) * _EmissionStrength, 3.0);
    }
}

#endif
