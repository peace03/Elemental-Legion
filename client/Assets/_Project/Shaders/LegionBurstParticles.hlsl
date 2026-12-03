#ifndef LEGION_BURST_PARTICLES_INCLUDED
#define LEGION_BURST_PARTICLES_INCLUDED

#include "LegionBurstWave.hlsl"

float LegionBurstPulse(float clock, float distanceMeters)
{
    return LegionBurstWave(clock, distanceMeters, _BurstCrossLight.w, _BurstParticleSettings.w);
}

float LegionBurstReveal(float elapsed)
{
    return elapsed < 0.0 ? 1.0 : smoothstep(.70, .89, elapsed);
}

struct LegionBurstGrain
{
    float3 positionWS;
    float3 directionWS;
    float radiusMeters;
    float size;
    float emission;
};

// 모든 입자의 궤도와 광파 거리는 월드 원점과 시각만으로 결정한다. 크기·잔상은 투영 단계에서만 조절한다.
LegionBurstGrain LegionBurstParticle(uint index, float clock, float3 emitter, float speedScale)
{
    uint seed = index * 11u;
    float azimuth = 6.2831853 * LegionBurstRandom(seed + 1u);
    float angleSeed = LegionBurstRandom(seed + 2u);
    float up = index % 4u == 0u ? 2.0 * angleSeed - 1.0
             : index % 4u == 1u ? lerp(.965, 1.0, angleSeed) : lerp(.38, 1.0, angleSeed);
    float sine, cosine;
    sincos(azimuth, sine, cosine);
    float horizontal = sqrt(saturate(1.0 - up * up));
    LegionBurstGrain grain;
    grain.directionWS = float3(cosine * horizontal, up, sine * horizontal);
    float speed = lerp(37.0, 72.0, LegionBurstRandom(seed + 3u)) * max(0.0, speedScale);
    float reach = lerp(1450.0, 1820.0, LegionBurstRandom(seed + 4u));
    // 원점에서 전투 카메라까지의 절반인 약 475m에서 느린 속도와 빠른 속도의 중간에 도달한다.
    // 속도에 smoothstep을 적용한 곡선을 적분해 385m, 640m 양끝에서 위치와 속도가 모두 이어진다.
    const float slow = .52, fast = 1.55;
    const float startRadius = 385.0, endRadius = 640.0;
    const float startTime = startRadius / slow;
    const float rampDuration = 2.0 * (endRadius - startRadius) / (slow + fast);
    float travelTime = startTime + rampDuration + (reach - endRadius) / fast;
    float phase = frac(LegionBurstRandom(seed + 5u) + max(0.0, clock) * (speed / travelTime));
    float age = phase * travelTime;
    float u = saturate((age - startTime) / rampDuration);
    float easedDistance = rampDuration * (slow * u + (fast - slow) * u * u * u * (1.0 - .5 * u));
    grain.radiusMeters = slow * min(age, startTime) + easedDistance + fast * max(0.0, age - startTime - rampDuration);
    grain.positionWS = emitter + grain.directionWS * grain.radiusMeters;
    float weight = LegionBurstRandom(seed + 6u);
    grain.size = lerp(.38, 1.85, weight * weight);
    grain.emission = lerp(.30, 1.3, weight) * smoothstep(1.2, 11.0, grain.radiusMeters)
                   * (1.0 - smoothstep(.91, 1.0, phase));
    return grain;
}

// 빅뱅에서 카메라 옆을 스쳐 지나가는 입자입니다. 카메라 둘레의 고리 위 한 점을 향해 날아가므로
// 멀리서는 빅뱅 중심에 모여 보이다가 가까워질수록 화면 가장자리로 퍼지며 지나간다.
// settings: x 밝기, y 속도 배율, z·w 카메라를 스치는 최소·최대 반경(m)
LegionBurstGrain LegionBurstCameraGrain(uint index, float clock, float3 emitter, float speedScale,
    float3 eye, float3 eyeRight, float3 eyeUp, float4 settings)
{
    uint seed = index * 13u + 7u;
    float angle = 6.2831853 * LegionBurstRandom(seed + 1u);
    float sine, cosine;
    sincos(angle, sine, cosine);
    float passRadius = lerp(max(0.0, settings.z), max(settings.z, settings.w), sqrt(LegionBurstRandom(seed + 2u)));
    float3 target = eye + (eyeRight * cosine + eyeUp * sine) * passRadius;
    float3 toTarget = target - emitter;
    float distanceToTarget = max(1.0, length(toTarget));
    LegionBurstGrain grain;
    grain.directionWS = toTarget / distanceToTarget;
    // 카메라를 지나 조금 더 날아간 뒤 사라진다.
    float reach = distanceToTarget * lerp(1.04, 1.12, LegionBurstRandom(seed + 3u));
    float speed = lerp(60.0, 120.0, LegionBurstRandom(seed + 4u)) * max(0.0, speedScale) * max(0.0, settings.y);
    float phase = frac(LegionBurstRandom(seed + 5u) + max(0.0, clock) * speed / reach);
    // 출발 직후에는 느리고 카메라에 다가올수록 빨라져 가까운 입자가 스치는 속도감이 난다.
    grain.radiusMeters = reach * phase * phase * (.35 + .65 * phase);
    grain.positionWS = emitter + grain.directionWS * grain.radiusMeters;
    float weight = LegionBurstRandom(seed + 6u);
    grain.size = lerp(.06, .22, weight);
    grain.emission = max(0.0, settings.x) * lerp(.45, 1.2, weight)
                   * smoothstep(0.0, .08, phase) * (1.0 - smoothstep(.93, 1.0, phase));
    return grain;
}

float3 LegionBurstParticleRadiance(float squaredUvRadius, float brightness, float delivery, float scattering)
{
    float core = exp2(-7.5 * squaredUvRadius);
    float halo = exp2(-3.0 * squaredUvRadius) * saturate(1.0 - squaredUvRadius);
    // 빛이 지나가지 않는 구간에는 중성 회색 입자의 윤곽만 남긴다.
    float gray = .115 * core + .018 * halo;
    float3 blue = float3(.095, .95, 3.2) * core + float3(.024, .37, 1.24) * (halo * scattering);
    return brightness * (gray + delivery * blue);
}

#endif
