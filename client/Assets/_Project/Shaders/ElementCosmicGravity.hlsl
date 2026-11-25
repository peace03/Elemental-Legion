#ifndef ELEMENT_COSMIC_GRAVITY_INCLUDED
#define ELEMENT_COSMIC_GRAVITY_INCLUDED

// 한 픽셀보다 얇은 띠는 폭을 넓히되, 넓힌 만큼 밝기를 줄여 원거리의 깜박임을 억제한다.
float GravityBand(float distanceToBand, float width, float pixel)
{
    float visibleWidth = sqrt(width * width + 0.23 * pixel * pixel);
    float d = distanceToBand / visibleWidth;
    return (width / visibleWidth) * exp2(-d * d);
}

float GravityFilament(float phase)
{
    float visibility = 1.0 - smoothstep(1.3, 4.8, fwidth(phase));
    return 0.5 + 0.5 * cos(phase) * visibility;
}

float GravityGasNoise(float2 p)
{
    float2 cell = floor(p);
    float2 blend = frac(p);
    blend = blend * blend * (3.0 - 2.0 * blend);
    float4 corners = dot(cell, float2(23.71, 41.37)) + float4(0.0, 23.71, 41.37, 65.08);
    float4 samples = frac(sin(corners) * 1742.31);
    return lerp(lerp(samples.x, samples.y, blend.x), lerp(samples.z, samples.w, blend.x), blend.y);
}

float GravitySpecks(float2 q, float time, float seed, float pixel)
{
    // 궤도마다 다른 속도로 도는 먼지 네 점을 납작하게 투영한다.
    float light = 0.0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float orbit = 0.53 + 0.115 * i;
        float angle = 2.39 * i + seed * 6.28 - time * (0.31 - i * 0.035);
        float sn, cs;
        sincos(angle, sn, cs);
        float2 delta = q - float2(orbit * cs, orbit * sn * 0.17 - 0.018);
        float width = 0.006 + 0.0017 * i;
        float footprint = width * width + 0.22 * pixel * pixel;
        float spot = exp2(-dot(delta, delta) / footprint) * width * width / footprint;
        light += spot * smoothstep(0.36, 0.49, abs(q.x));
    }
    return light;
}

float4 CosmicGravity(float2 p, float t, float seed, float4 action)
{
    float time = t + 8.0 * seed;
    float tilt = 0.545 + 0.009 * sin(0.36 * time) + 0.021 * action.z;
    float sn, cs;
    sincos(tilt, sn, cs);
    float2 q = float2(cs * p.x - sn * p.y, sn * p.x + cs * p.y);
    q /= 1.0 + 0.025 * action.x - 0.018 * action.y;
    float pixel = max(0.00045, max(length(ddx(q)), length(ddy(q))));
    float radial = length(q);
    float angle = atan2(q.y + 0.00001, q.x + 0.00001);
    float upper = smoothstep(-0.085, 0.055, q.y);
    float coreRadius = lerp(0.343, 0.368, upper);

    // 원반의 뒷면이 중심 위로 휘어 보인다. 두 거리장의 접합 부분을 둥글려 양옆에서 원반으로 이어 준다.
    float x = abs(q.x);
    float tip = 1.0 - smoothstep(0.78, 1.095, x);
    float outskirts = smoothstep(0.28, 0.82, x);
    float outerFlow = q.x * 11.0 - 0.68 * time;
    float diskHeight = sqrt(saturate(1.0 - q.x * q.x / 1.21));
    float backDistance = q.y - (0.025 + 0.018 * diskHeight)
        - outskirts * (0.008 * sin(outerFlow) + 0.004 * sin(2.3 * outerFlow + 17.0 * q.y));
    float rimDistance = radial - coreRadius;
    float junction = max(0.0, 0.155 - abs(rimDistance - backDistance));
    float bentDistance = min(rimDistance, backDistance) - junction * junction / 0.62;
    float arcDistance = lerp(rimDistance, bentDistance, upper);
    float orbitPhase = angle + 0.38 * time;
    float arcClouds = GravityGasNoise(float2(9.0 * cos(orbitPhase), 6.0 * sin(orbitPhase) + 24.0 * arcDistance));
    float lowerLight = (0.12 + 0.56 * smoothstep(-0.34, 0.28, -q.x))
        * (0.19 + 0.72 * smoothstep(0.19, 0.83, arcClouds));
    float upperLight = lerp(1.0, 0.045 + 0.28 * arcClouds, smoothstep(0.32, 0.72, x));
    float arcLight = lerp(lowerLight, upperLight, upper) * tip;
    float turbulence = sin(5.0 * orbitPhase + 23.0 * arcDistance)
        + 0.44 * sin(13.0 * orbitPhase - 41.0 * arcDistance);
    float arcStrands = GravityFilament(arcDistance * 271.0 + 1.15 * turbulence);
    float arcLayers = GravityFilament(arcDistance * 103.0 - 0.9 * turbulence);
    float outerGas = GravityBand(arcDistance - 0.037, 0.054, pixel)
        * (0.14 + 0.86 * arcStrands * arcLayers) * arcLight * (0.48 + 0.95 * arcClouds);
    float hotArc = GravityBand(arcDistance, lerp(0.006, 0.012, upper), pixel) * arcLight;
    float arcGlow = GravityBand(arcDistance, 0.038, pixel) * arcLight;
    float photon = GravityBand(radial - (coreRadius - 0.038), 0.0028, pixel) * lerp(0.09, 0.78, upper);

    // 앞면의 띠는 검은 중심을 가로지른다. 가운데의 밝은 안쪽 모서리와 바깥쪽 가스의 움직임을 따로 계산한다.
    float diskMid = -0.010 - 0.049 * diskHeight + outskirts * 0.007 * sin(outerFlow + 0.9);
    float diskDistance = q.y - diskMid;
    float laneWidth = 0.013 + 0.022 * diskHeight;
    float drift = 9.0 * q.x - 0.86 * time;
    float warp = (1.3 + 1.15 * outskirts) * sin(drift + 16.0 * diskDistance)
        + 0.50 * sin(2.7 * drift - 24.0 * diskDistance);
    float gasStrands = GravityFilament(288.0 * diskDistance + warp);
    float gasLanes = GravityFilament(115.0 * diskDistance - 0.68 * warp);
    float diskClouds = GravityGasNoise(float2(q.x * 23.0 - time, diskDistance * 74.0 + 0.53 * warp));
    float diskGas = GravityBand(diskDistance + 0.013, laneWidth, pixel)
        * (0.18 + 0.82 * gasLanes * gasStrands) * (0.36 + 1.23 * diskClouds) * tip;
    float frontEdge = diskDistance - 0.008 * diskHeight - 0.0023 * sin(drift);
    float innerHeat = lerp(0.89 + 0.12 * diskClouds, 0.022 + 0.37 * diskClouds * diskClouds, outskirts);
    innerHeat *= 1.0 - 0.19 * smoothstep(0.18, 0.95, q.x);
    float diskEdge = GravityBand(frontEdge, 0.010 + 0.004 * diskHeight, pixel) * tip * innerHeat;
    float diskGlow = GravityBand(frontEdge, 0.036, pixel) * tip * innerHeat;
    float specks = GravitySpecks(q, time, seed, pixel) * tip;
    // 원반 가장자리의 짧고 끊긴 불씨를 궤도 방향으로 흘린다. 원거리에서는 가는 줄무늬만 남긴다.
    float dustLane = diskDistance + 0.022 * sin(outerFlow * 0.67 + 0.4);
    float grain = GravityGasNoise(float2(71.0 * q.x - 2.7 * time, 154.0 * dustLane + warp));
    float grains = smoothstep(0.63, 0.89, grain) * smoothstep(0.27, 0.77, diskClouds);
    float sparks = grains * outskirts * tip * GravityBand(dustLane, 0.079, pixel)
        * (1.0 - smoothstep(0.009, 0.039, pixel));

    float shadow = 1.0 - smoothstep(coreRadius - pixel * 0.55, coreRadius + pixel * 0.55, radial);
    float arcAlpha = saturate(outerGas * 1.2 + arcGlow * 0.89 + photon + hotArc);
    float diskAlpha = saturate(diskGas * 1.35 + diskGlow * 0.85 + diskEdge + specks + sparks);
    float3 emission = float3(0.006, 0.0020, 0.0017) * shadow;
    emission += float3(1.65, 0.29, 0.042) * outerGas + float3(1.20, 0.39, 0.093) * arcGlow;
    emission += lerp(float3(1.9, 0.56, 0.14), float3(2.65, 1.86, 0.93), upper) * hotArc;
    emission += float3(1.15, 0.62, 0.23) * photon;
    emission *= 1.0 - diskGas * 0.65;
    emission += float3(1.30, 0.24, 0.037) * diskGas + float3(1.05, 0.39, 0.082) * diskGlow;
    emission += float3(2.48, 1.58, 0.65) * diskEdge + float3(1.12, 0.66, 0.32) * specks;
    emission += float3(1.85, 0.48, 0.10) * sparks;
    emission *= 1.0 + 0.28 * action.x + 0.31 * action.y + 0.14 * action.w;
    float alpha = 1.0 - (1.0 - shadow) * (1.0 - arcAlpha) * (1.0 - diskAlpha);
    return float4(emission, alpha);
}

#endif
