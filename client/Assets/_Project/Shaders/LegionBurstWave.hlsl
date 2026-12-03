#ifndef LEGION_BURST_WAVE_INCLUDED
#define LEGION_BURST_WAVE_INCLUDED

uint LegionBurstHash(uint h)
{
    h ^= h >> 16;
    h *= 0x7feb352du;
    h ^= h >> 15;
    h *= 0x846ca68bu;
    return h ^ (h >> 16);
}

float LegionBurstRandom(uint seed)
{
    return float(LegionBurstHash(seed) >> 8) * (1.0 / 16777216.0);
}

float LegionBurstPeakTime(uint cell)
{
    return cell == 0u ? .90 : 4.0 * cell + .65 + 1.65 * LegionBurstRandom(cell);
}

// 빛이 입자까지 날아온 시간만큼 되돌려 발사 시각을 찾는다. 앞서 발사한 파면도 계속 비행한다.
float LegionBurstWave(float clock, float distanceMeters, float pulseSpeed, float waveSpeed)
{
    if (pulseSpeed <= 0.0 || (distanceMeters > 0.0 && waveSpeed <= 0.0)) return 0.0;
    float retarded = (clock - distanceMeters / (330.0 * max(waveSpeed, .001))) * pulseSpeed;
    if (retarded < 0.0) return 0.0;
    uint cell = (uint)floor(retarded * .25);
    float age = retarded - LegionBurstPeakTime(cell);
    // 다음 최대 밝기에 이르는 십자의 짧은 상승과 직전 파면의 감쇠를 모두 포함한다.
    float previous = cell > 0u ? retarded - LegionBurstPeakTime(cell - 1u) : 100.0;
    float width = .40 + .18 * saturate(distanceMeters / 1000.0);
    float2 dt = float2(age, previous);
    float2 onset = distanceMeters > 0.0 ? smoothstep(0.0, .025, dt) : smoothstep(-.23, 0.0, dt);
    float2 pulse = exp2(-5.0 * pow(max(0.0, dt) / width, 2.0)) * onset;
    return max(pulse.x, pulse.y);
}

// 표면에서 실제 원점까지의 거리로 빛의 도달 시각을 구하고, 원점을 향한 면에 산란이 더 잘 보이게 한다.
// ambient는 섬광 사이에도 남는 빅뱅의 상시 조명 비율이다.
float LegionBurstSurfaceWave(float3 pointWS, float3 normalWS, float3 emitter, float clock, float pulseSpeed, float waveSpeed,
    float ambient)
{
    float3 toSource = emitter - pointWS;
    float distanceMeters = length(toSource);
    float front = dot(normalWS, toSource / max(.001, distanceMeters));
    float facing = .10 + .90 * smoothstep(-.30, .75, front);
    float wave = LegionBurstWave(clock, distanceMeters, pulseSpeed, waveSpeed);
    return facing * (saturate(ambient) + wave) / (1.0 + .00065 * distanceMeters);
}

#endif
