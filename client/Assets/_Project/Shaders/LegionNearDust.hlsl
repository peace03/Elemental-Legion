#ifndef ELEMENTAL_LEGION_NEAR_DUST_INCLUDED
#define ELEMENTAL_LEGION_NEAR_DUST_INCLUDED

#include "LegionBurstWave.hlsl"

float3 LegionNearDustSeed(float2 cell)
{
    float3 seed = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yxz + 33.33);
    return frac((seed.xxy + seed.yzz) * seed.zyx);
}

// 화면 한 픽셀보다 작은 조각은 면적 비율만큼 흐려져 축소할 때 깜빡이지 않습니다.
float LegionMineralGrain(float2 local, float2 center, float radius, float pixelWidth)
{
    float2 p = (local - center) * float2(0.91, 1.18);
    p.y += 0.22 * p.x;
    float edge = length(p) + 0.18 * p.x;
    float filter = max(pixelWidth * 0.64, radius * 0.44);
    float coverage = saturate(radius / max(radius, filter));
    float profile = 1.0 - smoothstep(max(0.0, radius - filter), radius + filter, edge);
    float light = saturate(0.72 - 0.32 * p.y / max(radius, pixelWidth));
    return profile * light * coverage * coverage;
}

float LegionNearDustLayer(float3 origin, float3 direction, float height, float spacing, float phase,
                          float worldSize, float4 flow)
{
    float distance = abs(direction.y) > .00001 ? (height - origin.y) / direction.y : -1.0;
    if (distance <= 0.0) return 0.0;
    float2 position = origin.xz + direction.xz * distance;
    float2 wind = flow.xy * (flow.z * (0.026 + phase * 0.005));
    float2 grid = (position - wind) / spacing + float2(13.7, 7.9) * phase;
    float pixelWidth = max(length(ddx(grid)), length(ddy(grid))) * spacing;
    if (any(position < 0.0) || any(position > worldSize)) return 0.0;

    float3 seed = LegionNearDustSeed(floor(grid));
    float2 offset = (frac(grid) - lerp(0.27, 0.73, seed.xy)) * spacing;
    if (seed.z < 0.38 || max(abs(offset.x), abs(offset.y)) > 0.23 * spacing) return 0.0;
    float2 axis = normalize(seed.xy * 2.0 - 1.0 + float2(0.0001, 0.0));
    float2 grain = float2(dot(offset, axis), dot(offset, float2(-axis.y, axis.x)));
    float scale = spacing * lerp(0.057, 0.091, seed.z);
    grain /= scale;
    pixelWidth /= scale;
    float3 chips = LegionNearDustSeed(floor(grid) + float2(17.0, 39.0));
    float ore = LegionMineralGrain(grain, 0.0, lerp(0.078, 0.135, chips.z), pixelWidth);
    ore += chips.x * LegionMineralGrain(grain, float2(0.27 + chips.y * 0.62, seed.x * 0.74 - 0.34), 0.083, pixelWidth);
    ore += chips.y * LegionMineralGrain(grain, float2(-0.28 - chips.x * 0.61, chips.z * 0.84 - 0.4), 0.066, pixelWidth);
    ore += chips.z * LegionMineralGrain(grain, float2(-0.68 - chips.z * 0.34, seed.y - 0.5), 0.051, pixelWidth);
    return ore * lerp(0.45, 1.0, seed.z);
}

// clock: 빅뱅 맥동 시계(초). burstLight: 맥동 속도, 광파 속도, 상시 조명 비율, 밝기. 밝기가 0이면 빅뱅 빛을 받지 않습니다.
float3 LegionCompositeNearDust(float3 space, float3 origin, float3 direction, float worldSize,
                               float elapsed, float strength, float spacing, float3 tint, float4 flow,
                               float3 emitter, float clock, float4 burstLight)
{
    // 오프닝을 마친 카메라는 10초를 계속 보내므로 그 전에 정상 밝기에 도달합니다.
    float opening = elapsed < 0.0 ? 1.0 : smoothstep(8.5, 9.95, elapsed);
    [branch] if (strength > 0.0 && worldSize > 0.0 && opening > 0.0)
    {
        spacing = max(5.0, spacing);
        float grains = LegionNearDustLayer(origin, direction, 3.4, spacing, 1.0, worldSize, flow);
        grains += 0.76 * LegionNearDustLayer(origin, direction, 6.6, spacing * 1.27, 2.0, worldSize, flow);
        float3 lit = tint;
        [branch] if (burstLight.w > 0.0 && grains > 0.0 && abs(direction.y) > .00001)
        {
            // 두 먼지층 사이 높이에서 빅뱅까지의 거리로 광파 도달 시각을 구합니다. 작은 알갱이라 면 방향은 보지 않습니다.
            float3 grainWS = origin + direction * ((5.0 - origin.y) / direction.y);
            float distanceMeters = length(emitter - grainWS);
            float wave = LegionBurstWave(clock, distanceMeters, burstLight.x, burstLight.y);
            lit += float3(.065, .93, 1.68) * (burstLight.w * (saturate(burstLight.z) + wave) / (1.0 + .00065 * distanceMeters));
        }
        space = lerp(space, lit, saturate(grains * opening * strength));
    }
    return space;
}

#endif
