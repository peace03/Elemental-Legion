#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_NUCLEUS_SHAPE
#define ELEMENTAL_LEGION_SPACE_FACILITY_NUCLEUS_SHAPE

static const float NucleusPlateAlloy = 6.0;
static const float NucleusPlateBrass = 7.0;

float3 NucleusArtSpace(float3 p)
{
    // 전면 기준 시점의 위쪽과 깊이를 분리해 각 장갑을 핵 앞뒤로 감는다.
    return float3(p.x, 0.9659258 * p.y + 0.2588190 * p.z, -0.2588190 * p.y + 0.9659258 * p.z);
}

float NucleusCrystal(float3 p)
{
    p = NucleusArtSpace(p);
    p.y += 0.008;
    p.xz = RotateFacility(p.xz, float2(0.9663899, 0.2570806));
    p.xy = RotateFacility(p.xy, float2(0.9855848, 0.1691824));
    float3 a = abs(p);

    // 정이십면체의 모서리를 구면에 올린 뒤 생기는 80개 삼각 면을 대칭으로 접어 계산한다.
    const float radius = 0.453;
    const float lower = radius * 0.9341724;
    const float upper = radius * 0.9435222;
    const float3 corner = float3(0.0, 0.9341724, 0.3568221);
    float plane = max(max(dot(a, corner), dot(a, corner.yzx)), dot(a, corner.zxy));
    float inner = max(plane, dot(a, float3(0.5773503, 0.5773503, 0.5773503))) - lower;

    const float3 edge = float3(0.0, 0.7778675, 0.6284283);
    float outer = max(max(dot(a, edge), dot(a, edge.yzx)), dot(a, edge.zxy));
    const float3 north = float3(0.1947387, 0.2680349, 0.9435222);
    outer = max(outer, max(max(dot(a, north), dot(a, north.yzx)), dot(a, north.zxy)));
    const float3 south = float3(0.3150939, 0.5831288, 0.7487835);
    outer = max(outer, max(max(dot(a, south), dot(a, south.yzx)), dot(a, south.zxy)));
    return max(inner, outer - upper);
}

void AddNucleusArmor(inout float2 nearest, float3 p, float4 ellipse, float2 majorAxis,
    float4 sweep, float4 depth, float4 profile)
{
    float2 q = p.xy - ellipse.xy;
    float2 onAxes = float2(dot(q, majorAxis), dot(q, float2(-majorAxis.y, majorAxis.x)));
    float2 ellipsePoint = onAxes / ellipse.zw;
    float r = length(ellipsePoint);
    float radialMetric = length(ellipsePoint / (max(r, 0.002) * ellipse.zw));
    float minRadius = min(ellipse.z, ellipse.w);
    float radial = (r - 1.0) / max(0.25, lerp(rcp(minRadius), radialMetric, smoothstep(0.10, 0.54, r)));

    float2 direction = sweep.xy;
    float angle = atan2(dot(ellipsePoint, float2(-direction.y, direction.x)), dot(ellipsePoint, direction) + 0.000001);
    float t = saturate(0.5 + angle * sweep.w / (2.0 * sweep.z));
    float cap = (abs(angle) - sweep.z) * minRadius;
    // 투영 외곽선을 유지하면서 베지어 깊이와 단면 회전으로 판을 핵 앞뒤로 감는다.
    float3 firstDepth = lerp(depth.xyz, depth.yzw, t);
    float2 secondDepth = lerp(firstDepth.xy, firstDepth.yz, t);
    float z = lerp(secondDepth.x, secondDepth.y, t);
    float taper = min(saturate(t / 0.18), saturate((1.0 - t) / 0.31));
    float2 size = profile.xy * lerp(0.025, 1.0, taper);
    float twist = profile.z * (1.0 - 1.74 * t);
    float2 section = RotateFacility(float2(radial, p.z - z), float2(1.0, twist) * rsqrt(1.0 + twist * twist));

    // 단면의 바깥 평면은 장갑판이고, 모서리를 깎아 넓고 각진 황동 테두리를 만든다.
    float across = section.y / max(size.y, 0.002);
    float along = t * profile.w + 0.15 * across - 0.09 * abs(across);
    float seam = abs(frac(along + 0.13) - 0.5);
    float panelGroove = (1.0 - smoothstep(0.011, 0.039, seam)) * taper;
    float bevel = min(0.025, min(size.x, size.y) * 0.68);
    float2 face = abs(section) - size;
    face.x += 0.012 * panelGroove * (1.0 - smoothstep(0.65, 0.84, abs(across)));
    float corner = (face.x + face.y + bevel) * 0.7071068;
    float distance = max(cap, max(max(face.x, face.y), corner));
    float surface = NucleusPlateAlloy;
    if (corner >= max(face.x, face.y) - 0.010 || cap > -0.014 || taper < 0.11)
        surface = NucleusPlateBrass;
    if (section.x < 0.0 && abs(across) < 0.72 && taper > 0.47)
    {
        float lightSeam = 1.0 - smoothstep(0.012, 0.064, seam);
        if (lightSeam > 0.58 || (abs(across + 0.56) < 0.063 && seam > 0.14))
            surface = InlaySurface;
    }
    AddSurface(nearest, distance * 0.55, surface);
}

void AddNucleusRearProng(inout float2 nearest, float3 p)
{
    // 후면에서 오른쪽 장갑과 중심을 잇는 갈래를 결정 뒤까지 휜다.
    float t = saturate((p.x - 0.025) / 0.832);
    float y = -0.094 + t * (0.60 - 0.38 * t);
    float z = lerp(0.46, 0.24, t * t);
    float thickness = min(t * 6.5, 1.0);
    float2 section = float2((p.y - y) * 0.88, (p.z - z) * 0.69);
    float2 size = float2(0.044, 0.049) * lerp(0.035, 1.0, thickness);
    float2 face = abs(section) - size;
    float corner = (face.x + face.y + size.x * 0.52) * 0.7071068;
    float cap = max(0.025 - p.x, p.x - 0.857);
    float surface = (corner >= max(face.x, face.y) || section.y > 0.026) ? NucleusPlateBrass : NucleusPlateAlloy;
    AddSurface(nearest, 0.68 * max(max(face.x, face.y), max(corner, cap)), surface);
}

float NucleusPlateEdge(float2 p, float2 start, float2 end)
{
    float2 edge = end - start;
    return dot(p - start, normalize(float2(-edge.y, edge.x)));
}

void AddNucleusSidePlate(inout float2 nearest, float side, float edge, float groove, float inlay)
{
    float recess = 0.009 * groove * (1.0 - smoothstep(-0.047, -0.030, edge));
    side += recess;
    float corner = (side + edge + 0.023) * 0.7071068;
    float surface = edge > -0.022 ? NucleusPlateBrass : NucleusPlateAlloy;
    if (inlay > 0.0 && edge < -0.020 && edge > -0.062)
        surface = InlaySurface;
    AddSurface(nearest, 0.45 * max(max(side, edge), corner), surface);
}

void AddNucleusUpperPlate(inout float2 nearest, float3 p)
{
    float2 panel = p.zy;
    const float2 top = float2(-0.166, 0.905);
    const float2 shoulder = float2(0.220, 0.559);
    const float2 tip = float2(-0.053, 0.168);
    const float2 heel = float2(-0.286, 0.618);
    float edge = max(max(NucleusPlateEdge(panel, top, shoulder), NucleusPlateEdge(panel, shoulder, tip)),
        max(NucleusPlateEdge(panel, tip, heel), NucleusPlateEdge(panel, heel, top)));

    // 판의 깊이를 늘리되 전면에서는 기존 왼쪽 장갑의 곡선을 따라 붙인다.
    float upper = saturate((p.y - 0.23) / 0.715);
    float center = -0.923 + 0.861 * upper * upper;
    float fold = abs(p.z + 0.05 + 0.13 * (p.y - 0.52));
    float slab = abs(p.x - center - 0.24 * fold) - 0.056;
    float seam = min(abs(p.y - 0.659 + 0.37 * (p.z + 0.09)),
        min(abs(p.y - 0.477 - 0.54 * (p.z + 0.02)), abs(p.z + 0.10 - 0.24 * (p.y - 0.57))));
    float groove = 1.0 - smoothstep(0.004, 0.012, seam);
    AddNucleusSidePlate(nearest, slab, edge, groove, 0.34 - p.y);
}

void AddNucleusSideArmor(inout float2 nearest, float3 p)
{
    AddNucleusUpperPlate(nearest, p);

    // 오른쪽 판은 낮게 달고 축 쪽을 향해 비틀어 옆에서도 결정 위로 걸치게 한다.
    float rightShift = 0.18 * saturate((p.y - 0.225) / 0.45);
    float3 rightPlate = float3(-p.x - rightShift + 0.011, (p.y + 0.022) / 0.90, p.z - 0.082);
    AddNucleusUpperPlate(nearest, rightPlate);

    // 아래 장갑을 측면의 V 곡선으로 이어 난간 사이에 결정이 드러나게 한다.
    float depth = p.z + 0.048;
    float curve = -0.776 + 1.72 * sqrt(depth * depth + 0.0046) + 0.23 * depth;
    float span = 1.0 - smoothstep(0.28, 0.44, abs(depth));
    float skirtEdge = max((abs(p.y - curve) - (0.029 + 0.136 * span)) * 0.62, abs(depth) - 0.435);
    float shoulderBlend = smoothstep(-0.23, 0.36, p.z);
    float skirtX = -0.790 + 0.32 * smoothstep(0.50, 0.94, -p.y) + 0.56 * shoulderBlend;
    float skirt = abs(p.x - skirtX) - 0.055;
    float split = abs(frac(7.0 * depth + 0.45 + p.y * 0.73) - 0.5);
    AddNucleusSidePlate(nearest, skirt, skirtEdge, 1.0 - smoothstep(0.022, 0.074, split),
        0.042 - split);
}

void AddNucleusSpindle(inout float2 nearest, float3 p)
{
    float y = abs(p.y);
    float3 shaft = float3(p.x, y, p.z + 0.015);
    float3 finial = shaft - float3(0.0, 0.753, 0.0);
    AddSurface(nearest, Spike(finial, 0.112, 0.203), BrassSurface);
    float3 jewel = float3(finial.x, finial.y + 0.007, abs(finial.z) - 0.066);
    AddSurface(nearest, Spike(jewel, 0.062, 0.156), InlaySurface);
    AddSurface(nearest, Spike(shaft - float3(0.0, 0.513, 0.0), 0.061, 0.158), BrassSurface);
    AddSurface(nearest, Spike(shaft - float3(0.0, 1.016, 0.0), 0.035, 0.105), HeatedBrassSurface);

    // 위아래 연결부에 실제 턱을 둘러 다이아몬드와 끝침 사이의 층을 만든다.
    AddSurface(nearest, Torus(shaft - float3(0.0, 0.614, 0.0), 0.057, 0.019), BrassSurface);
    AddSurface(nearest, Torus(shaft - float3(0.0, 0.945, 0.0), 0.032, 0.017), BrassSurface);
    float t;
    AddSurface(nearest, BeamDistance(shaft, float3(0.0, 0.594, 0.027), float3(0.0, 0.679, 0.025), 0.045, 0.043, t), AlloySurface);
}

float2 Nucleus(float3 p)
{
    float2 nearest = float2(NucleusCrystal(p), CrystalSurface);
    float3 art = NucleusArtSpace(p);
    float3 armor = art;
    armor.x /= 0.965;

    // 시안에서 각 장갑의 중심선을 따로 맞춘다. 양 끝과 가운데의 깊이로 핵을 앞뒤에서 감싼다.
    AddNucleusArmor(nearest, armor, float4(0.3736, 0.2291, 1.3365, 0.6611), float2(-0.99917, 0.04084),
        float4(0.97294, -0.23107, 0.94736, 1.0), float4(0.08, 0.35, 0.22, -0.33), float4(0.125, 0.189, 0.47, 4.8));
    AddNucleusArmor(nearest, armor, float4(0.1149, -0.1070, 0.8261, 0.6847), float2(-0.99843, -0.05594),
        float4(-0.85865, -0.51257, 1.64646, -1.0), float4(0.33, 0.42, 0.31, -0.11), float4(0.139, 0.104, -0.43, 6.3));
    float3 foreground = art;
    foreground.x /= 0.878;
    float climb = smoothstep(-0.89, 0.15, foreground.x);
    foreground.y -= 0.107 * sin(climb * 3.14159265) + 0.026 * climb;
    AddNucleusArmor(nearest, foreground, float4(1.7659, -0.646, 2.7036, 0.687), float2(-1.0, 0.00128),
        float4(0.98984, -0.14220, 0.78933, 1.0), float4(-0.49, -0.43, -0.12, -0.16), float4(0.161, 0.128, 0.89, 4.8));
    AddNucleusArmor(nearest, armor, float4(-0.1814, -0.2462, 0.7831, 0.4996), float2(-0.99870, -0.05089),
        float4(0.94683, 0.32175, 2.21745, 1.0), float4(0.48, 0.29, 0.12, 0.38), float4(0.097, 0.108, -0.62, 7.5));
    AddNucleusRearProng(nearest, art);
    AddNucleusSideArmor(nearest, art);

    // 좌우의 고리를 앞뒤에서 열고 끝을 가늘게 줄여 결정 중앙을 드러낸다.
    float3 orbit = p - float3(0.0, -0.028, 0.004);
    orbit.yz = RotateFacility(orbit.yz, float2(0.982, -0.18888));
    orbit.xy = RotateFacility(orbit.xy, float2(0.9964, 0.08478));
    float2 ringBand = float2(length(orbit.xz) - 0.493, orbit.y);
    float opening = 0.53 * abs(orbit.z) - abs(orbit.x);
    float ringTaper = lerp(0.14, 1.0, smoothstep(0.0, 0.094, -opening));
    AddSurface(nearest, max(opening, RoundedSection(ringBand,
        float2(0.027, 0.018) * ringTaper, 0.0065 * ringTaper)) * 0.75, BrassSurface);
    AddSurface(nearest, max(opening + 0.019,
        Torus(orbit - float3(0.0, 0.017, 0.0), 0.498, 0.0085)) * 0.75, AlloySurface);

    AddNucleusSpindle(nearest, p);
    return nearest;
}

#endif
