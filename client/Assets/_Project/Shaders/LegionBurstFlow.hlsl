#ifndef ELEMENTAL_LEGION_BURST_FLOW_INCLUDED
#define ELEMENTAL_LEGION_BURST_FLOW_INCLUDED

// 오프닝 카메라가 처음 바라보는 월드 축으로 바꾼다. 이후 카메라가 움직여도 축은 회전하지 않는다.
float3 BurstFlowFrame(float3 value)
{
    return float3(value.x, dot(value.yz, float2(.456, .890)), dot(value.yz, float2(.890, -.456)));
}

// 근접해서도 찢긴 가장자리와 작은 갈림이 보이도록 가스 결을 별도 텍스처에서 읽는다.
float BurstFlowGrain(float distanceAlong, float across, float variant, float mip)
{
    float2 uv = float2(distanceAlong, .495 + lerp(-.26, .26, variant) * across);
    float3 sampleColor = SAMPLE_TEXTURE2D_LOD(_BurstFlowTex, sampler_BurstFlowTex, uv, mip).rgb;
    return dot(sampleColor, float3(.13, .37, .50));
}

// 먼지 흐름에 실려 천천히 이동하는 작은 소용돌이다. 평면 전체를 비틀지 않고 한 갈림의 가장자리만 말아 준다.
float2 BurstFlowCurl(float2 coordinate, float2 center, float radius, float spin)
{
    float2 delta = coordinate - center;
    float support = saturate(1.0 - dot(delta, delta) / (radius * radius));
    float s, c;
    sincos(spin * support * support, s, c);
    return center + float2(c * delta.x - s * delta.y, s * delta.x + c * delta.y);
}

// 앞뒤로 기울어진 유한한 가스 면과 시선의 교점에서 두께·방출광을 구한다.
// 어느 면도 전장보다 앞에 오지 않으며, 카메라 뒤 교점은 제외한다. 좌표 단위는 빅뱅 발광 반폭이다.
float2 BurstFlowSheet(float3 eye, float3 ray, float3 plane, float side, float bend, float taper,
                      float clock, float openingFront, float mip, out float distanceToSheet)
{
    distanceToSheet = 1e10;
    float denominator = ray.z - dot(ray.xy, plane.xy);
    if (abs(denominator) < .001) return 0.0;
    float travel = (plane.z + dot(eye.xy, plane.xy) - eye.z) / denominator;
    if (travel <= 0.0) return 0.0;
    float2 hit = eye.xy + travel * ray.xy;
    float radial = hit.x * side;
    if (radial < .055 || radial > 1.90) return 0.0;

    float extension = smoothstep(.08, .73, radial);
    float rightHand = step(0.0, side);
    float downstream = radial - clock;
    float rolling = sin(6.7 * downstream + bend) + .44 * sin(13.2 * downstream + 1.7 * bend);
    float center = bend * radial + extension * (taper * sin(3.8 * radial + bend) + .043 * rolling);
    float rear = step(plane.z, 0.0);
    center -= rear * .33 * smoothstep(.67, 1.45, radial);
    // 좌우에 크게 부푸는 곳과 잘록한 목을 서로 다른 간격으로 놓는다. 밀집한 부분에만 그림자가 생긴다.
    float gathered = sin(radial * lerp(9.1, 6.4, rightHand) - .84 * clock + 3.3 * side + rear);
    float width = .021 + (.175 * extension + .053 * smoothstep(.70, 1.5, radial))
                * lerp(.72, 1.57, smoothstep(-.76, .79, gathered));
    float across = (hit.y - center) / width;
    if (abs(across) > 1.24) return 0.0;
    distanceToSheet = travel;

    float2 sheet = float2(radial, hit.y - center);
    float2 eddy = float2(.83 + .073 * sin(clock + bend * 4.0), width * .40);
    sheet = BurstFlowCurl(sheet, eddy, .205, 1.10 * side);
    eddy = float2(1.31 + .081 * sin(clock + side), width * -.29);
    sheet = BurstFlowCurl(sheet, eddy, .240, -.93 * side);
    float originalAcross = across;
    across = sheet.y / width;
    // 바깥쪽 가장자리의 변형을 늦추어 같은 결의 갈림점과 끝이 이어지도록 한다.
    float shear = .16 * sin(6.0 * downstream + .94 * across + 2.1 * bend)
                + .09 * sin(9.0 * radial - 3.0 * clock + bend);
    across += shear * extension;
    float grainPosition = .105 + .47 * sheet.x + .041 * sin(3.5 * downstream + .71 * across);

    // 반 주기 떨어진 두 재질 좌표를 교차시킨다. 한 좌표가 되감기는 순간에는 그 기여가 0이다.
    float phase = frac(clock + .17 * radial + .19 * bend);
    float phaseB = frac(phase + .5);
    float blend = abs(2.0 * phase - 1.0);
    float grainA = BurstFlowGrain(grainPosition - .052 * (phase - .5), across, rightHand, mip);
    float grainB = BurstFlowGrain(grainPosition - .052 * (phaseB - .5), across, rightHand, mip);
    float grain = max(0.0, lerp(grainA, grainB, blend));
    float edge = 1.0 - smoothstep(.70, 1.24, abs(originalAcross));
    float root = smoothstep(.055, .31, radial);
    float tip = 1.0 - smoothstep(lerp(1.07, 1.37, rightHand), lerp(1.55, 1.85, rightHand), radial);
    float mask = root * tip * edge * (1.0 - smoothstep(openingFront - .26, openingFront, radial));
    // 굵은 접힘의 안쪽에서는 앞가스가 뒤쪽 가닥을 가리고, 드러난 가장자리에만 가는 결이 이어진다.
    float fold = gathered + .82 * sin(8.1 * sheet.x - .57 * clock + 2.9 * across + side)
                          + .44 * sin(13.4 * sheet.x + 2.1 * across - .83 * clock + 3.4 * bend);
    float pocket = smoothstep(-.35, .90, fold) * extension;
    float coarse = BurstFlowGrain(grainPosition, across * .83, rightHand, max(4.4, mip));
    float bulk = saturate(sqrt(coarse) * 2.6);
    float coverage = saturate(sqrt(grain) * 2.2);
    float density = mask * lerp(coverage, saturate(.35 * coverage + 1.25 * bulk), pocket);
    float ridge = grain * .65 + sqrt(grain) * .185;
    float emission = mask * lerp(ridge, .22 * ridge + .19 * coarse + .042 * bulk, pocket);
    return float2(emission, density);
}

// 배경 별과 원본 발광을 각각 통과하는 빛의 비율로 합성한다. 오프닝 먼지·새 별·원시핵은 기존 경로에서 그린다.
void LegionCompositeBurstFlow(inout float3 burst, inout float3 background, float3 eyeFromBurst,
                              float3 direction, float2 burstLocal, float footprint)
{
    if (_BurstFlowStrength <= 0.0 || _SpaceOpening.y <= 0.0) return;
    float age = _SpaceOpening.x < 0.0 ? 10.0 : max(0.0, _SpaceOpening.x - .7);
    float visible = smoothstep(0.0, .26, age);
    // 중심의 빛이 보이도록 비워 두고, 팽창이 끝난 뒤에도 가스의 발광을 유지한다.
    float clearCore = smoothstep(.055, .25, length(burstLocal));
    float gain = _BurstFlowStrength * visible * clearCore;
    if (gain <= 0.0) return;
    // 화면 가장자리 구도 보정은 발광 그림과 가스의 기준점에만 적용하며, 원래 월드 광원의 위치는 보존한다.
    float3 centerOffset = float3(_BurstImageOffset.x, 0.0, _BurstImageOffset.y);
    float3 eye = BurstFlowFrame((eyeFromBurst - centerOffset) / max(1.0, _BurstLayer.w));
    float3 ray = BurstFlowFrame(direction);
    // 오프닝과 인계 이후가 같은 연속 시간을 쓴다. 처음 팽창한 뒤에는 자연스럽게 느려진다.
    float clockAge = max(0.0, _SpaceTime - .7);
    float clock = (clockAge * .11 + .72 * (1.0 - exp2(-clockAge * 1.45))) * _BurstFlowSpeed;
    float front = 2.08 * (1.0 - exp2(-age * 4.8));
    float mip = max(0.0, log2(max(1.0, footprint * 600.0)));

    float3 distances;
    float2 back = BurstFlowSheet(eye, ray, float3(-.15, .19, -.13), 1.0, .10, .085, clock, front, mip, distances.x);
    float2 left = BurstFlowSheet(eye, ray, float3(-.08, -.17, .08), -1.0, .31, -.12, clock, front, mip, distances.y);
    float2 right = BurstFlowSheet(eye, ray, float3(.16, .25, .13), 1.0, -.27, -.21, clock, front, mip, distances.z);
    float3 opacity = saturate(float3(back.y * .19, left.y * .53, right.y * .53) * gain);
    float3 emission = float3(back.x * .51, left.x, right.x);

    // 각 가닥보다 카메라에 가까운 두 가닥만 빛을 가린다. 카메라가 기울어 순서가 바뀌어도 같은 판정을 쓴다.
    float3 throughGas = (1.0 - opacity.yzx * step(distances.yzx, distances))
                      * (1.0 - opacity.zxy * step(distances.zxy, distances));
    // 원본 그림을 놓은 수평면까지의 거리로 앞뒤를 판정하고, 그림이 밝은 곳에서만 뒤쪽 가스를 가린다.
    float distanceToImage = abs(direction.y) > .00001 ? -eyeFromBurst.y / (_BurstLayer.w * direction.y) : 1e10;
    float imageOpacity = .72 * saturate(max(burst.r, max(burst.g, burst.b)));
    float3 throughImage = 1.0 - imageOpacity * step(distanceToImage, distances);
    float3 toImage = 1.0 - opacity * step(distances, distanceToImage);
    float light = min(1.65, _SpaceOpening.y) * _BurstIntensity;
    // 전장에서 가스가 주변 먼지와 겹쳐 어두워지는 만큼 발광을 보정한다.
    float battlefield = _SpaceOpening.x < 0.0 ? 1.0 : smoothstep(5.95, 9.80, _SpaceOpening.x);
    light *= lerp(1.0, _BattlefieldBurstGasGain, battlefield);
    burst = burst * (toImage.x * toImage.y * toImage.z)
          + float3(.17, .56, 1.0) * (gain * light * dot(emission, throughGas * throughImage));
    background *= (1.0 - opacity.x) * (1.0 - opacity.y) * (1.0 - opacity.z);
}
#endif
