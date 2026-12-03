#ifndef LEGION_BURST_BACKLIGHT_INCLUDED
#define LEGION_BURST_BACKLIGHT_INCLUDED

#include "LegionBurstWave.hlsl"

// 우주 배경 렌더러가 매 프레임 설정하는 전역 값입니다.
// xyz: 빅뱅 월드 위치, w: 역광 밝기(0이면 끔)
float4 _LegionBacklightSource;
// x: 맥동 속도, y: 광파 속도, z: 상시 조명 비율, w: 빅뱅 시계(초)
float4 _LegionBacklightWave;

// 전장 아래·뒤의 빅뱅을 광원으로 삼아 원소와 시설의 외곽만 푸르게 비춘다.
// 광원이 물체 뒤에 있을수록, 표면이 광원 쪽을 향할수록 밝다. 섬광은 거리만큼 늦게 도착한다.
float3 LegionBurstBacklight(float3 positionWS, float3 normalWS, float3 viewWS)
{
    float gain = _LegionBacklightSource.w;
    [branch] if (gain <= 0.0) return 0.0;
    float3 toSource = _LegionBacklightSource.xyz - positionWS;
    float distanceMeters = max(.001, length(toSource));
    float3 light = toSource / distanceMeters;
    float rim = 1.0 - saturate(dot(normalWS, viewWS));
    rim *= rim * rim;
    float toward = smoothstep(-.35, .8, dot(normalWS, light));
    float behind = .45 + .55 * saturate(dot(-viewWS, light));
    float wave = LegionBurstWave(_LegionBacklightWave.w, distanceMeters, _LegionBacklightWave.x, _LegionBacklightWave.y);
    float energy = (saturate(_LegionBacklightWave.z) + wave) / (1.0 + .00065 * distanceMeters);
    return float3(.065, .93, 1.68) * (gain * rim * toward * behind * energy);
}

// 역광의 휘도(Rec.709)는 그대로 두고 색조만 원소 색 쪽으로 옮긴다.
// mix 0이면 기존 시안, 1이면 원소 색조. 자수정·우라늄·흙 외곽이 시안으로 물들지 않게 한다.
float3 LegionBacklightTint(float3 backlight, float3 elementColor, float mix)
{
    const float3 luma = float3(.2126, .7152, .0722);
    float3 color = max(elementColor, 0.0);
    float3 hue = color / max(dot(color, luma), 1e-4);
    return lerp(backlight, hue * dot(backlight, luma), saturate(mix));
}

#endif
