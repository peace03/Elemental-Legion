#ifndef ELEMENT_COSMIC_RIFT_FIELD_INCLUDED
#define ELEMENT_COSMIC_RIFT_FIELD_INCLUDED

// 경계가 픽셀 내부를 지나는 길이로 얇은 균열의 피복률을 구한다.
float RiftStroke(float distance, float halfWidth, float pixelWidth)
{
    float lower = max(distance - pixelWidth * 0.5, -halfWidth);
    float upper = min(distance + pixelWidth * 0.5, halfWidth);
    return saturate((upper - lower) / pixelWidth);
}

float RiftHash(float2 cell)
{
    float3 h = frac(float3(cell.xyx) * float3(0.1031, 0.11369, 0.13787));
    h += dot(h, h.yzx + 19.19);
    return frac((h.x + h.y) * h.z);
}

// 1차원 잡음은 꺾인 암석 단면에, 2차원 잡음은 틈 너머의 성운에 사용한다.
float RiftJag(float y, float salt)
{
    float base = floor(y);
    return lerp(RiftHash(float2(base, salt)), RiftHash(float2(base + 1.0, salt)), frac(y)) - 0.5;
}

float RiftCloud(float2 p)
{
    float2 base = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(RiftHash(base), RiftHash(base + float2(1, 0)), f.x);
    float b = lerp(RiftHash(base + float2(0, 1)), RiftHash(base + 1.0), f.x);
    return lerp(a, b, f.y);
}

float4 CosmicDecay(float2 p, float t, float seed, float4 action)
{
    float px = max(0.001, max(fwidth(p.x), fwidth(p.y)));
    float beat = t * 0.51 + seed * 6.2831853;
    float y = p.y;
    float ends = 1.0 - smoothstep(0.89, 0.96, abs(y));
    float taper = saturate(1.0 - pow(abs(y) / 0.95, 1.55));
    float spine = 0.25 * y + 0.052 * sin(4.0 * y + 0.70)
                + 0.048 * RiftJag(y * 5.3 + 0.041 * sin(beat), 3.0);
    float localX = p.x - spine;
    float side = step(0.0, localX);
    float salt = 9.0 + side * 22.0;
    float teeth = 0.086 * RiftJag(y * 8.6 + seed * 0.62, salt)
                + 0.039 * RiftJag(y * 23.2, salt + 1.0)
                + 0.012 * RiftJag(y * 59.3, salt + 2.0);
    float belly = exp2(-14.8 * (y + 0.17) * (y + 0.17));
    float halfGap = taper * (0.076 + 0.125 * belly + 0.034 * sin(9.6 * y + side * 1.6)
                            + teeth + 0.008 * sin(beat + y * 4.2) + 0.030 * action.x);
    float gap = abs(localX) - max(0.0, halfGap);
    float aa = clamp(fwidth(gap), px * 0.85, px * 2.0);
    float inside = saturate(0.5 - gap / aa);
    float rim = RiftStroke(gap, max(0.0058, aa * 0.36), aa) * ends;
    float flicker = 0.50 + 0.50 * sin(y * 10.4 - beat * 1.33 + 2.7 * side + teeth * 36.0);

    // 가장자리 가까이에서 짧은 잔금이 본선에 붙었다 떨어지며, 바깥 가지는 양끝에서 가늘어진다.
    float laceNoise = RiftJag(y * 22.0 + seed, salt + 6.0);
    float laceOffset = 0.012 + 0.038 * abs(sin(8.0 * y + side * 3.1 + laceNoise * 3.8));
    float lace = RiftStroke(gap - laceOffset, 0.0027, aa)
               * saturate(0.48 + 1.5 * laceNoise + flicker * 0.29);
    float outer = max(gap, 0.0);
    float row = (y + 1.11) * 2.14 + side * 0.39;
    float band = floor(row);
    float drift = RiftHash(float2(band, salt));
    float extent = 0.18 + 0.26 * RiftHash(float2(band, salt + 3.0));
    float branchPath = (frac(row) - 0.50) / 2.14
                     - (drift - 0.50) * 0.91 * outer
                     - saturate(outer * 17.0) * (0.072 * RiftJag(outer * 13.0 + band, salt)
                                                + 0.027 * RiftJag(outer * 43.0, salt + 2.0));
    float branchWidth = saturate(1.0 - outer / extent);
    float growth = smoothstep(-px, px, gap) * branchWidth;
    float branches = RiftStroke(branchPath, max(0.0031, px * 0.17) * branchWidth, px) * growth;
    float forkPath = branchPath + (outer - extent * 0.40) * (0.34 + 0.28 * drift);
    branches += RiftStroke(forkPath, 0.0022 * branchWidth, px) * growth * smoothstep(0.34, 0.53, outer / extent);
    float filaments = saturate(0.84 * lace + 0.93 * branches) * ends;

    // 성운에서 빛이 나는 부분과 별에만 알파를 주어 주변 전장이 그대로 비친다.
    float3 gasColor = 0.0;
    float gasAlpha = 0.0;
    if (inside > 0.0 && ends > 0.0)
    {
        float2 sky = float2(localX + 0.20 * y, y - t * 0.014) + float2(seed * 3.7, 2.63);
        float cloud = 0.56 * RiftCloud(sky * 5.1) + 0.29 * RiftCloud(sky * 12.6)
                    + 0.15 * RiftCloud(sky * 34.0);
        float dust = smoothstep(0.31, 0.78, cloud);
        float ridge = smoothstep(0.53, 0.74, cloud);
        float2 starPos = sky * 11.3;
        float2 cell = floor(starPos);
        float starKey = RiftHash(cell + 6.0);
        float2 starCenter = 0.18 + 0.64 * float2(starKey, RiftHash(cell + 12.7));
        float distance = length(frac(starPos) - starCenter) / 11.3;
        float starRadius = lerp(0.0030, 0.012, starKey * starKey);
        float star = saturate(0.5 + (starRadius - distance) / px) * saturate(2.0 * starRadius / px)
                   * smoothstep(0.41, 0.86, starKey);
        float reveal = inside * ends;
        gasAlpha = saturate(0.028 + 0.35 * dust + 0.32 * ridge + star) * reveal;
        gasColor = (float3(0.027, 0.084, 0.108) * (0.17 + 0.68 * dust)
                  + float3(0.36, 0.19, 0.064) * dust * dust + float3(0.63, 0.61, 0.46) * ridge
                  + float3(2.2, 2.08, 1.73) * star) * reveal;
    }
    float filAlpha = 0.83 * filaments;
    float rimAlpha = rim * 0.94;
    float3 color = gasColor * (1.0 - filAlpha)
                 + float3(1.08, 0.49, 0.16) * filAlpha * (0.68 + 0.50 * flicker);
    float3 hotEdge = lerp(float3(1.75, 0.81, 0.22), float3(2.70, 2.10, 1.24), flicker * flicker);
    color = color * (1.0 - rimAlpha) + hotEdge * rimAlpha * (1.0 + 0.35 * action.y + 0.28 * action.w);
    return float4(color, 1.0 - (1.0 - gasAlpha) * (1.0 - filAlpha) * (1.0 - rimAlpha));
}

float4 CosmicMagnetism(float2 p, float t, float seed, float4 action)
{
    const float phaseRange = 11.4;
    float breath = sin(t * 0.67 + seed * 6.2831853);
    float2 shapeScale = float2(1.0 + 0.023 * breath + action.x * 0.055, 0.94 - 0.022 * breath);
    float2 q = p / shapeScale;
    float radius = length(q);

    // r = k cos²θ 에서 k가 같은 점은 양쪽 극으로 돌아오는 한 쌍의 곡선을 이룬다.
    // 무한히 큰 k를 넓은 간격의 유한한 위상으로 바꾼다.
    float axial = abs(q.x);
    float falloff = 2.20 * radius;
    float denominator = max(1e-8, axial * axial + falloff * radius * radius);
    float inverseRoot = rsqrt(denominator);
    float phaseBase = max(0.0001, 1.0 - axial * inverseRoot);
    float phase = phaseRange * pow(phaseBase, 0.70);
    float lineIndex = min(floor(phase + 0.5), floor(phaseRange));

    // 위상과 이웃 곡선의 간격을 픽셀 거리로 환산해 모든 곡선에 같은 선 폭을 적용한다.
    float localPerPixel = max(0.001, max(length(ddx(p)), length(ddy(p))));
    // 세로축 양옆의 대칭 픽셀에서도 기울기가 상쇄되지 않게 수식으로 구한다.
    float2 axialGradient = float2(denominator - axial * axial * (1.0 + 1.5 * falloff),
                                  -1.5 * axial * falloff * q.y) * (inverseRoot / denominator);
    float phasePerPixel = max(0.001, length(axialGradient / shapeScale) * (0.70 * phase / phaseBase) * localPerPixel);
    float halfWidthPixels = max(0.72, 0.012 / localPerPixel);
    float distancePixels = (phase - lineIndex) / phasePerPixel;
    float separationPixels = rcp(phasePerPixel);
    // 중심에서 여러 곡선이 겹치는 부분만 서서히 흐려 한 덩어리로 뭉치는 것을 막는다.
    float separation = smoothstep(halfWidthPixels, 2.0 * halfWidthPixels + 1.35, separationPixels);
    float horizontal = axial / max(radius, 0.001);
    float envelope = (0.42 + 0.58 * sqrt(horizontal)) * (1.0 - smoothstep(0.69, 1.01, length(q * float2(1.02, 1.06))));
    float wireAlpha = 0.87 * RiftStroke(distancePixels, halfWidthPixels, 1.0) * separation * envelope;

    // 각 고리에서 아래쪽 극점부터 위쪽 극점까지 이동하는 밝은 머리와 점점 옅어지는 꼬리를 만든다.
    float progress = atan2(q.y, axial + 1e-5) * 0.3183099 + 0.5;
    float offset = lineIndex * 0.137 + seed * 0.23 + step(0.0, q.x) * 0.27;
    float travelSpeed = 0.85 * (0.48 + 0.24 * action.z);
    float travel = frac(progress - t * travelSpeed + offset);
    float pulse = smoothstep(0.70, 0.95, travel) * (1.0 - smoothstep(0.95, 1.0, travel));
    // 기본 선은 약한 은청색으로 남기고 이동광과 피격 증폭은 빛이 흐르는 구간에만 적용한다.
    float3 wireLight = float3(0.86, 1.14, 1.43) * 0.29
                     + float3(1.32, 1.92, 2.70) * pulse * (1.0 + 0.22 * action.y);

    float dark = 0.39 * exp2(-3.6 * dot(q, q)) * (1.0 - smoothstep(0.68, 0.99, radius));
    float core = exp2(-62.0 * radius);
    float flare = exp2(-80.0 * (abs(q.x) + abs(q.y) * 0.39));
    float glint = saturate(core + flare * 0.42) * (1.0 + 0.08 * breath + action.w * 0.3);
    float pearlAlpha = saturate(glint);
    float3 color = float3(0.014, 0.017, 0.023) * dark * (1.0 - wireAlpha)
                 + wireLight * wireAlpha;
    color = color * (1.0 - pearlAlpha) + float3(0.48, 0.53, 0.64) * glint;
    float alpha = 1.0 - (1.0 - dark) * (1.0 - wireAlpha) * (1.0 - pearlAlpha);
    return float4(color, alpha);
}

#endif
