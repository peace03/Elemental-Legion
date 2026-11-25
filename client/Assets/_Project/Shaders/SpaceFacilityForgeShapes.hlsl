#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_FORGE_SHAPES
#define ELEMENTAL_LEGION_SPACE_FACILITY_FORGE_SHAPES

float CohesionTeardrop(float3 p, float size)
{
    float2 q = abs(p.xz);
    float facet = max(q.x, dot(q, float2(0.5, 0.8660254)));
    float edge = lerp(facet, length(q), 0.36) * 1.16;
    float crown = (edge + p.y * 0.54 - size) * 0.82;
    float bulb = (length(float2(edge, min(0.0, p.y) * 2.05)) - size) * 0.49;
    return max(crown, bulb);
}

void AddCohesionSocket(inout float2 nearest, float3 p, float size)
{
    p.yz = RotateFacility(p.yz, float2(0.97437, 0.22495));
    AddSurface(nearest, CohesionTeardrop(p, size), CrystalSurface);

    // 물방울 아래의 얕은 받침과 위로 접힌 테두리 사이에 틈을 둔다.
    float3 cup = p + float3(0.0, 0.034, 0.0);
    cup.z *= 0.83;
    float lip = Torus(cup, size * 1.18, size * 0.105);
    AddSurface(nearest, lip * 0.83, BrassSurface);
    float saddle = abs(p.x) * 0.81 + abs(p.z + 0.017) - size * 1.46;
    saddle = max(saddle, abs(p.y + 0.082 + 0.17 * p.z) - size * 0.21);
    AddSurface(nearest, saddle * 0.72, AlloySurface);
    float fin = Spike(p + float3(0.0, 0.124, 0.045), size * 0.48, size * 0.91);
    AddSurface(nearest, fin, BrassSurface);

    // 받침의 날을 양쪽으로 펴고 뒤로 갈수록 단면을 좁힌다.
    float spread = abs(p.x) / size;
    float s = saturate((spread - 0.50) / 1.07);
    float curl = 4.0 * s * (1.0 - s);
    float2 flange = p.yz - size * float2(-0.58 + 0.45 * s + 0.27 * curl,
        -0.40 + 1.20 * s + 0.15 * curl);
    flange.y -= 0.31 * flange.x;
    float2 flangeWidth = size * lerp(float2(0.40, 0.29), float2(0.047, 0.045), s);
    float flangeCap = max(0.50 - spread, spread - 1.57) * size;
    float surface = flange.x > flangeWidth.x * 0.40 ? BrassSurface : AlloySurface;
    AddSurface(nearest, max(flangeCap, RoundedSection(flange, flangeWidth, size * 0.056)) * 0.61, surface);
}

float2 Cohesion(float3 p)
{
    p.y *= 0.877193;
    float2 d = float2(4.0, AlloySurface);
    float3 side = float3(abs(p.x), p.yz);
    float t = saturate((side.y + 0.365) / 0.935);
    float arch = 4.0 * t * (1.0 - t);
    float shoulder = lerp(0.797, 0.067, t) + 0.109 * arch;
    float aft = lerp(-0.316, 0.353, t) + 0.044 * arch;
    float2 edge = float2((side.x - shoulder) * 0.78, side.z - aft);
    edge.y += edge.x * (0.30 - 0.79 * t);
    float2 section = float2(0.028 + 0.024 * arch, 0.028 + 0.047 * arch);
    float cap = max(-0.365 - side.y, side.y - 0.570);
    float wing = RoundedSection(edge, section, 0.012);
    float material = abs(edge.x) > section.x * 0.72 || edge.y > section.y * 0.62 ? BrassSurface : AlloySurface;
    AddSurface(d, max(cap, wing) * 0.65, material);

    // 꼭짓점에서 이어지는 짧은 장갑 끝은 창 쪽으로 말려 들어간다.
    float spurT = saturate((side.y + 0.414) / 0.39);
    float spurX = lerp(0.890, 0.654, spurT) + 0.079 * spurT * (1.0 - spurT);
    float2 spur = float2(side.x - spurX, side.z - lerp(-0.267, -0.118, spurT));
    float2 spurWidth = lerp(float2(0.062, 0.045), float2(0.009, 0.009), spurT);
    float spurCap = max(-0.414 - side.y, side.y + 0.024);
    AddSurface(d, max(spurCap, RoundedSection(spur, spurWidth, 0.008)) * 0.71, BrassSurface);

    // 앞쪽 장갑 두 조각은 좌우 꼭짓점보다 높은 중앙으로 휘어 올라간다.
    float u = saturate((side.x - 0.015) / 0.798);
    float bend = 4.0 * u * (1.0 - u);
    float2 front = side.yz - float2(lerp(-0.262, -0.378, u) - 0.059 * bend,
        lerp(-0.114, -0.322, u) - 0.048 * bend);
    front.y -= 0.62 * front.x;
    float2 frontWidth = lerp(float2(0.009, 0.026), float2(0.036, 0.063), u);
    float frontCap = max(0.015 - side.x, side.x - 0.813);
    float frontMaterial = front.x > frontWidth.x * 0.58 || u < 0.17 ? BrassSurface : AlloySurface;
    AddSurface(d, max(frontCap, RoundedSection(front, frontWidth, 0.008)) * 0.72, frontMaterial);

    AddCohesionSocket(d, side - float3(0.795, -0.345, -0.330), 0.110);
    AddCohesionSocket(d, p - float3(0.0, 0.579, 0.369), 0.104);

    float connectorAxis;
    float crest = BeamDistance(side, float3(0.040, 0.549, 0.354), float3(0.292, 0.437, 0.292), 0.038, 0.008, connectorAxis);
    AddSurface(d, crest * 0.83, BrassSurface);
    float3 hoop = p - float3(0.0, -0.468, -0.012);
    hoop.yz = RotateFacility(hoop.yz, float2(0.99255, -0.12187));
    hoop.z *= 1.18;
    float ring = max(Torus(hoop, 0.509, 0.018), hoop.z - 0.18);
    AddSurface(d, ring * 0.81, BrassSurface);

    float3 stem = p - float3(0.0, -0.585, -0.057);
    AddSurface(d, Spike(stem, 0.056, 0.151), BrassSurface);
    AddSurface(d, Torus(stem - float3(0.0, 0.063, 0.0), 0.095, 0.016), AlloySurface);
    float pin = BeamDistance(p, float3(0.0, -0.486, -0.025), float3(0.0, -0.285, -0.056), 0.039, 0.012, connectorAxis);
    AddSurface(d, pin, BrassSurface);
    return d;
}

float3 IgnitionLocal(float3 p)
{
    p.yz = RotateFacility(p.yz, float2(0.98769, -0.15643));
    return p;
}

float IgnitionCrystal(float3 p)
{
    p = IgnitionLocal(p);
    float3 facet = p;
    facet.xz = RotateFacility(facet.xz, float2(0.96593, 0.25882));
    return max(Prism(p, 0.168, 0.851, 0.435), Prism(facet, 0.177, 0.861, 0.453));
}

void AddIgnitionRib(inout float2 nearest, float3 p, bool rear)
{
    float axial = abs(p.y);
    float lower = p.y < 0.0 ? 1.0 : 0.0;
    float t = saturate((axial - 0.209) / 0.735);
    float shoulder = sin(t * 3.14159265);
    float reach = lerp(0.365 + lower * 0.043, 0.081, t * t) + shoulder * 0.049;
    float footing = lerp(-0.112 - lower * 0.020, -0.016, t) - shoulder * 0.021;
    if (rear)
    {
        reach -= 0.061 * (1.0 - t);
        footing += 0.232 * (1.0 - 0.61 * t);
    }
    float2 section = float2(abs(p.x) - reach, p.z - footing);
    section.y += section.x * lerp(0.49, -0.20, t);
    float2 thickness = lerp(float2(0.058 + lower * 0.019, 0.047), float2(0.007, 0.012), t);
    if (rear) thickness *= 0.74;
    float cap = max(0.209 - axial, axial - 0.944);
    float distance = RoundedSection(section, thickness, min(0.012, thickness.y * 0.49));
    float material = section.x < -thickness.x * 0.45 || t > 0.85 ? BrassSurface : AlloySurface;
    AddSurface(nearest, max(cap, distance) * 0.67, material);
}

float2 Ignition(float3 p)
{
    float2 d = float2(IgnitionCrystal(p), CrystalSurface);
    p = IgnitionLocal(p);
    AddIgnitionRib(d, p, false);
    AddIgnitionRib(d, p, true);

    float3 hoop = float3(p.x, p.y - (p.y >= 0.0 ? 0.365 : -0.291), p.z);
    hoop.yz = RotateFacility(hoop.yz, float2(0.99756, 0.06976));
    float hoopRadius = p.y >= 0.0 ? 0.548 : 0.583;
    float2 ring = float2(length(hoop.xz) - hoopRadius, hoop.y);
    AddSurface(d, RoundedSection(ring, float2(0.019, 0.014), 0.008), BrassSurface);
    AddSurface(d, Torus(hoop - float3(0.0, 0.008, 0.0), hoopRadius + 0.013, 0.0065), HeatedBrassSurface);

    // 뒤쪽의 가는 목은 케이지를 잇고 앞에서는 결정 양옆으로 열린 틈을 남긴다.
    float ribAxis;
    float3 side = float3(abs(p.x), p.yz);
    float neck = BeamDistance(side, float3(0.366, -0.244, 0.109), float3(0.293, 0.241, 0.111), 0.021, 0.016, ribAxis);
    AddSurface(d, neck, AlloySurface);
    float3 shoulder = side - float3(0.357, -0.186, -0.096);
    shoulder.xy = RotateFacility(shoulder.xy, float2(0.95630, -0.29237));
    float armor = RoundedSection(shoulder.xy, float2(0.057, 0.094), 0.017);
    armor = max(armor, abs(shoulder.z + 0.31 * shoulder.x) - 0.040);
    AddSurface(d, armor * 0.77, shoulder.x > 0.034 ? BrassSurface : AlloySurface);
    AddSurface(d, Icosahedron(shoulder - float3(-0.006, 0.032, -0.039), 0.016), BrassSurface);

    float3 finial = float3(p.x, abs(p.y) - 1.030, p.z);
    AddSurface(d, Spike(finial, 0.045, 0.131), HeatedBrassSurface);
    AddSurface(d, Spike(finial + float3(0.0, 0.052, 0.0), 0.059, 0.066), BrassSurface);
    return d;
}

#endif
