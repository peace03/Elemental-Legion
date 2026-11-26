#ifndef ELEMENTAL_LEGION_MAP_TEST_TRAVEL_DUST_INCLUDED
#define ELEMENTAL_LEGION_MAP_TEST_TRAVEL_DUST_INCLUDED

// XZ 바람 방향, 이동 거리(m), 먼지 구역 크기의 역수입니다.
float4 _MapTestDustFlow;
// 기본 밀도, 짙은 구역의 추가 밀도, 층의 반높이(m), 최대 불투명도입니다.
float4 _MapTestDustDensity;
float4 _MapTestDustColor;
// 빅뱅의 월드 위치와 전장 수평 도달 거리 제곱의 역수입니다. 0이면 산란을 끕니다.
float4 _MapTestDustLight;
float4 _MapTestDustLightColor;
// 성운으로 이어지는 산란의 강도, 공통 빛결의 위상과 진폭, 오프닝 산란광의 배율입니다.
float4 _MapTestBurstPropagation;

float MapTestBurstLightWave(float distanceFromCore, float coreDepth)
{
    // 한 번의 밝은 파면이 핵부터 전장까지 지나가도록 두 지점은 반 주기만큼 떨어뜨립니다.
    float phase = distanceFromCore * (PI / max(coreDepth, 1.0)) - _MapTestBurstPropagation.y;
    float crest = 0.5 + 0.5 * cos(phase);
    float pulse = crest * crest;
    return 1.0 + _MapTestBurstPropagation.z * (2.0 * pulse * pulse - 0.6);
}

float MapTestBurstBeam(float3 fromCore, float coreDepth)
{
    // 같은 월드 좌표를 따라 핵 주변에서 좁게 시작한 빛이 이동 평면으로 갈수록 퍼집니다.
    float rise = saturate(fromCore.y / max(coreDepth, 1.0));
    float width = lerp(0.22, 1.0, rise);
    float radiusSquared = dot(fromCore.xz, fromCore.xz) * (_MapTestDustLight.w / (width * width));
    float surrounding = saturate(1.0 - radiusSquared);
    float center = saturate(1.0 - 2.5 * radiusSquared);
    return 0.38 * surrounding * surrounding + 0.62 * center * center;
}

// x는 전체 먼지 밀도, y는 빛을 강하게 산란시키는 짙은 결의 밀도입니다.
float2 MapTestDustLocalDensity(float3 positionWS)
{
    float2 wind = _MapTestDustFlow.xy;
    float along = dot(positionWS.xz, wind) - _MapTestDustFlow.z;
    float across = dot(positionWS.xz, float2(-wind.y, wind.x));
    float3 phase = float3(along, across, positionWS.y) * (_MapTestDustFlow.w * TWO_PI);
    // 큰 먼지층은 함께 이동하고, 내부의 결만 같은 방향으로 조금 빠르게 이동합니다.
    float edge = sin(phase.y * 0.83 + phase.z * 0.59);
    float broad = sin(phase.x + 0.97 * edge);
    float folds = sin(phase.x * 0.59 + phase.y * 0.76 - phase.z * 0.46
        - _MapTestDustFlow.z * (_MapTestDustFlow.w * 0.62));
    float ripples = sin(phase.x * 2.13 + phase.y * 1.31 + phase.z * 1.72 + folds * 1.35
        - _MapTestDustFlow.z * (_MapTestDustFlow.w * 3.2));
    float band = smoothstep(-0.17, 0.86, broad * 0.58 + folds * 0.29 + ripples * 0.13);
    float height = abs(positionWS.y) / _MapTestDustDensity.z;
    float heightFade = 1.0 - smoothstep(0.43, 1.0, height);
    float patchDensity = band * _MapTestDustDensity.y;
    return heightFade * float2(_MapTestDustDensity.x + patchDensity, band * patchDensity);
}

// x는 불투명도, y는 빅뱅까지의 거리와 앞쪽 먼지의 감쇠를 반영한 산란량입니다.
float2 MapTestDustAlongRay(float3 origin, float3 direction, float distance)
{
    if (_MapTestDustDensity.w <= 0.0)
        return 0.0;

    float halfHeight = _MapTestDustDensity.z;
    float entry = 0.0;
    float exit = distance;
    if (abs(direction.y) > 0.0001)
    {
        float bottom = (-halfHeight - origin.y) / direction.y;
        float top = (halfHeight - origin.y) / direction.y;
        entry = max(entry, min(bottom, top));
        exit = min(exit, max(bottom, top));
    }
    else if (abs(origin.y) >= halfHeight)
        return 0.0;

    // 전장 위아래를 거의 평행하게 바라볼 때도 적분할 거리를 제한합니다.
    float segment = min(exit - entry, 2.0 * halfHeight);
    if (segment <= 0.0)
        return 0.0;

    const int sampleCount = 6;
    float stepLength = segment / sampleCount;
    float3 samplePosition = origin + direction * (entry + 0.5 * stepLength);
    float2 toLight = _MapTestDustLight.xz - origin.xz;
    float2 horizontalRay = direction.xz;
    float nearest = clamp(dot(toLight, horizontalRay) / max(dot(horizontalRay, horizontalRay), 0.000001),
        entry, entry + segment);
    float2 miss = toLight - horizontalRay * nearest;
    bool receivesLight = _MapTestDustLightColor.w > 0.0 && dot(miss, miss) * _MapTestDustLight.w < 1.0;
    bool propagates = _MapTestBurstPropagation.x > 0.0;
    float sourceDepth = abs(_MapTestDustLight.y);
    float sourceDepthSquared = sourceDepth * sourceDepth;
    float opticalDepth = 0.0;
    float transmission = 1.0;
    float scatter = 0.0;
    [unroll] for (int i = 0; i < sampleCount; i++)
    {
        float2 density = MapTestDustLocalDensity(samplePosition);
        opticalDepth += density.x * stepLength;
        if (receivesLight)
        {
            float3 fromLight = samplePosition - _MapTestDustLight.xyz;
            // 가는 먼지 사이의 어두운 구간을 남기면서, 빛은 광원에서 멀어질수록 줄입니다.
            float distanceSquared = dot(fromLight, fromLight);
            float lightDistance = saturate(sourceDepthSquared / max(1.0, distanceSquared));
            float light = saturate(1.0 - dot(fromLight.xz, fromLight.xz) * _MapTestDustLight.w);
            light = propagates
                ? MapTestBurstBeam(fromLight, sourceDepth) * MapTestBurstLightWave(sqrt(distanceSquared), sourceDepth)
                : light * light;
            float litFraction = density.y / max(density.x, 0.0001);
            float nextTransmission = exp(-opticalDepth);
            scatter += (transmission - nextTransmission) * light * lightDistance * litFraction;
            transmission = nextTransmission;
        }
        samplePosition += direction * stepLength;
    }
    float opacity = 1.0 - (receivesLight ? transmission : exp(-opticalDepth));
    float cappedOpacity = min(opacity, _MapTestDustDensity.w);
    return float2(cappedOpacity, scatter * (cappedOpacity / max(opacity, 0.0001)));
}

float2 MapTestDustAtSurface(float3 positionWS)
{
    if (_MapTestDustDensity.w <= 0.0)
        return 0.0;

    if (IsPerspectiveProjection())
    {
        float3 camera = GetCameraPositionWS();
        float3 displacement = positionWS - camera;
        float distance = length(displacement);
        return MapTestDustAlongRay(camera, displacement / max(distance, 0.0001), distance);
    }

    float3 direction = GetViewForwardDir();
    float distance = -TransformWorldToView(positionWS).z;
    return MapTestDustAlongRay(positionWS - direction * distance, direction, distance);
}

float3 MapTestDustScatter(float2 dust)
{
    return _MapTestDustColor.rgb * dust.x + _MapTestDustLightColor.rgb * dust.y;
}

float3 MapTestDustPremultiplied(float3 color, float alpha, float2 dust)
{
    return color * (1.0 - dust.x) + MapTestDustScatter(dust) * alpha;
}

#endif
