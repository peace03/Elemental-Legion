#ifndef ELEMENTAL_LEGION_MAP_TEST_TRAVEL_DUST_INCLUDED
#define ELEMENTAL_LEGION_MAP_TEST_TRAVEL_DUST_INCLUDED

// XZ 바람 방향, 이동 거리(m), 먼지 구역 크기의 역수입니다.
float4 _MapTestDustFlow;
// 기본 밀도, 짙은 구역의 추가 밀도, 층의 반높이(m), 최대 불투명도입니다.
float4 _MapTestDustDensity;
float4 _MapTestDustColor;

float MapTestDustLocalDensity(float3 positionWS)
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
    return heightFade * (_MapTestDustDensity.x + band * _MapTestDustDensity.y);
}

float MapTestDustOpacity(float3 origin, float3 direction, float distance)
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
    float opticalDepth = 0.0;
    [unroll] for (int i = 0; i < sampleCount; i++)
    {
        opticalDepth += MapTestDustLocalDensity(samplePosition);
        samplePosition += direction * stepLength;
    }
    return min(1.0 - exp(-opticalDepth * stepLength), _MapTestDustDensity.w);
}

float MapTestDustAtSurface(float3 positionWS)
{
    if (_MapTestDustDensity.w <= 0.0)
        return 0.0;

    if (IsPerspectiveProjection())
    {
        float3 camera = GetCameraPositionWS();
        float3 displacement = positionWS - camera;
        float distance = length(displacement);
        return MapTestDustOpacity(camera, displacement / max(distance, 0.0001), distance);
    }

    float3 direction = GetViewForwardDir();
    float distance = -TransformWorldToView(positionWS).z;
    return MapTestDustOpacity(positionWS - direction * distance, direction, distance);
}

float3 MapTestDustPremultiplied(float3 color, float alpha, float dustOpacity)
{
    return lerp(color, _MapTestDustColor.rgb * alpha, dustOpacity);
}

#endif
