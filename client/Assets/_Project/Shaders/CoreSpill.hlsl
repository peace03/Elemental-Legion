#ifndef LEGION_CORE_SPILL_INCLUDED
#define LEGION_CORE_SPILL_INCLUDED

// 원소핵이 가까운 물체만 약하게 비추는 빛입니다. 전장의 원소·우주 시설 셰이더는 URP 점광원을 받지 않고
// 반투명이라 깊이 텍스처에도 남지 않으므로, ElementalVisuals가 가까운 원소핵을 전역 값으로 넘깁니다.
#define LEGION_CORE_LIGHTS 16
// xyz: 세계 위치, w: 도달 반지름(m)
float4 _LegionCoreLights[LEGION_CORE_LIGHTS];
float4 _LegionCoreLightColors[LEGION_CORE_LIGHTS];
float _LegionCoreLightCount;

float3 LegionCoreSpill(float3 positionWS, float3 normalWS)
{
    float3 light = 0;
    int count = min((int)_LegionCoreLightCount, LEGION_CORE_LIGHTS);
    [loop] for (int index = 0; index < count; ++index)
    {
        float3 toLight = _LegionCoreLights[index].xyz - positionWS;
        float reach = _LegionCoreLights[index].w;
        float distanceSquared = dot(toLight, toLight);
        float near = saturate(1 - distanceSquared / (reach * reach));
        // 빛을 등진 면도 조금은 밝혀 얇은 원소 몸체가 얼룩지지 않게 한다.
        float facing = saturate(dot(normalWS, toLight * rsqrt(max(distanceSquared, 1e-4))) * .6 + .4);
        light += _LegionCoreLightColors[index].rgb * (near * near * facing);
    }
    return light;
}

#endif
