#ifndef ELEMENTAL_LEGION_LAVA_BOUNCE
#define ELEMENTAL_LEGION_LAVA_BOUNCE

// MapTestTerrain이 전역으로 공개한다. 다른 씬에서는 _LavaBounce.x가 0이라 계산하지 않는다.
TEXTURE2D(_LavaHeatMap);   SAMPLER(sampler_LavaHeatMap);
TEXTURE2D(_LavaGroundMap); SAMPLER(sampler_LavaGroundMap);
float4 _LavaHeatRect;   // xy: 지도 원점(월드 XZ), zw: 1/크기(m)
float4 _LavaBounce;     // x: 강도, y: 영향 높이(m), z: 번짐 밉, w: 미사용
float4 _LavaGround;     // x: 높이 배율, y: 높이 오프셋 (높이 = r*x + y)
half4 _LavaBounceColor;

// 열린 용암에서 올라오는 빛. 아래·옆을 향한 면일수록, 지면에 가까울수록 강하다.
// 위에서 내려다보는 전장 카메라에는 지붕이 주로 보이므로 윗면에도 .4를 남긴다.
half3 LavaBounce(float3 positionWS, half3 normalWS)
{
    if (_LavaBounce.x <= 0) return 0;
    float2 uv = (positionWS.xz - _LavaHeatRect.xy) * _LavaHeatRect.zw;
    if (any(uv < 0) || any(uv > 1)) return 0;
    // 번진 밉은 용암 강 옆에서 .2~.3으로 낮아지므로 두 배로 올려 강가의 건물도 빛을 받게 한다.
    half heat = saturate(2 * SAMPLE_TEXTURE2D_LOD(_LavaHeatMap, sampler_LavaHeatMap, uv, _LavaBounce.z).b);
    float ground = SAMPLE_TEXTURE2D_LOD(_LavaGroundMap, sampler_LavaGroundMap, uv, 0).r * _LavaGround.x + _LavaGround.y;
    half facing = .7 - normalWS.y * .3;
    half falloff = saturate(1 - (positionWS.y - ground) / max(.1, _LavaBounce.y));
    return _LavaBounceColor.rgb * (_LavaBounce.x * heat * facing * falloff * falloff);
}

#endif
