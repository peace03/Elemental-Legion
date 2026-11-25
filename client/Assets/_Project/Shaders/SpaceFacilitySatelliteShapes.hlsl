#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_SATELLITE_SHAPES
#define ELEMENTAL_LEGION_SPACE_FACILITY_SATELLITE_SHAPES

float2 SatelliteCutPolar(float2 p)
{
    float angle = atan2(p.y, p.x + 0.000001) * 1.9098593;
    float cut = frac(angle + 0.5) - 0.5;
    return float2(length(p) * cos(cut * 0.5235988), abs(cut));
}

void AddSatelliteRing(inout float2 nearest, float2 polar, float height, float radius, float2 section, bool cutRim)
{
    float bevel = min(0.013, section.y * 0.52);
    float2 crossSection = float2(polar.x - radius, height);
    float distance = RoundedSection(crossSection, section, bevel);
    if (cutRim)
        distance += 0.008 * smoothstep(0.45, 0.499, polar.y);

    float rim = abs(crossSection.y) / section.y;
    float surface = rim > 0.72 || crossSection.x > section.x * 0.76 ? BrassSurface : AlloySurface;
    AddSurface(nearest, distance, surface);
}

void AddSatelliteMount(inout float2 nearest, float3 p, float3 a, float3 b, float2 sectionAtBase, float2 sectionAtTip)
{
    float3 offset = b - a;
    float lengthAB = length(offset);
    float3 axis = offset / lengthAB;
    float3 side = normalize(cross(float3(0.0, 0.0, 1.0), axis));
    float3 up = cross(axis, side);
    float3 local = p - a;
    float along = dot(local, axis);
    float t = saturate(along / lengthAB);
    float2 section = lerp(sectionAtBase, sectionAtTip, t);
    float2 face = float2(dot(local, side), dot(local, up));
    float shape = RoundedSection(face, section, min(0.012, min(section.x, section.y) * 0.55));
    float surface = abs(face.x) > section.x * 0.76 ? BrassSurface : AlloySurface;
    AddSurface(nearest, max(shape, max(-along, along - lengthAB)) * 0.83, surface);
}

float CollectorCrystal(float3 p)
{
    float3 pearl = p - float3(0.0, 0.16, 0.006);
    return max(length(pearl) - 0.171, Icosahedron(pearl, 0.164));
}

void AddCollectorClaw(inout float2 nearest, float3 p, float2 heightRange, float4 xCurve,
    float3 depth, float2 fullSection)
{
    float lengthY = heightRange.y - heightRange.x;
    float t = saturate((p.y - heightRange.x) / lengthY);
    float s = 1.0 - t;
    float arch = 4.0 * s * t;
    float x = dot(xCurve, float4(s * s * s, 3.0 * s * s * t, 3.0 * s * t * t, t * t * t));
    float z = lerp(depth.x, depth.y, t) + depth.z * arch;
    float width = arch * (0.83 + 0.17 * sin(t * 6.2831853));
    float taper = lerp(0.015, 1.0, width);
    float2 section = fullSection * taper + float2(0.004, 0.005);
    float2 crossSection = float2(p.x - x, p.z - z);
    crossSection.y -= crossSection.x * (0.65 - 0.94 * t);
    float distance = RoundedSection(crossSection, section, min(0.02, section.y * 0.60));
    float cap = max(heightRange.x - p.y, p.y - heightRange.y);
    float lip = abs(crossSection.x) / section.x;
    float surface = lip > 0.75 || abs(crossSection.y) > section.y * 0.77 || t > 0.93
        ? BrassSurface : AlloySurface;
    AddSurface(nearest, max(cap, distance) * 0.56, surface);
}

float2 Collector(float3 p)
{
    float2 nearest = float2(CollectorCrystal(p), CrystalSurface);
    float2 polar = SatelliteCutPolar(p.xz);
    AddSurface(nearest, Torus(p - float3(0.0, -0.006, 0.0), 0.215, 0.029), HeatedBrassSurface);
    AddSatelliteRing(nearest, polar, p.y + 0.053, 0.281, float2(0.058, 0.042), true);
    AddSatelliteRing(nearest, polar, p.y + 0.144, 0.151, float2(0.057, 0.059), false);
    AddSurface(nearest, Torus(p + float3(0.0, 0.201, 0.0), 0.232, 0.031), HeatedBrassSurface);
    AddSatelliteRing(nearest, polar, p.y + 0.261, 0.363, float2(0.082, 0.057), true);
    AddSatelliteRing(nearest, polar, p.y + 0.326, 0.303, float2(0.059, 0.035), true);

    // 집게는 받침 아래에서 출발해 서로 다른 높이와 깊이에서 진주를 감싼다.
    float3 outerClaw = float3(p.x * 1.18, p.y, p.z);
    AddCollectorClaw(nearest, outerClaw, float2(-0.525, 1.0), float4(-0.376, -1.238, -1.095, -0.012),
        float3(-0.20, 0.123, 0.18), float2(0.13, 0.12));
    AddCollectorClaw(nearest, outerClaw, float2(-0.532, 0.535), float4(0.329, 0.962, 0.988, 0.457),
        float3(-0.18, 0.047, 0.134), float2(0.108, 0.094));
    // 큰 집게의 아래쪽을 앞 장갑 받침으로 한 번 더 감싸고 컵과 연결한다.
    AddCollectorClaw(nearest, p, float2(-0.566, 0.095), float4(-0.318, -0.501, -0.617, -0.747),
        float3(-0.211, -0.102, -0.107), float2(0.096, 0.083));
    AddCollectorClaw(nearest, p, float2(-0.596, -0.027), float4(0.300, 0.447, 0.613, 0.704),
        float3(-0.203, -0.142, -0.091), float2(0.089, 0.071));
    AddCollectorClaw(nearest, p, float2(-0.283, 0.421), float4(-0.219, -0.575, -0.466, -0.300),
        float3(0.09, 0.13, 0.09), float2(0.055, 0.054));
    AddCollectorClaw(nearest, p, float2(-0.256, 0.313), float4(0.235, 0.565, 0.482, 0.318),
        float3(0.14, 0.17, 0.060), float2(0.053, 0.047));

    // 받침의 세 갈래 사이로 뒤 고리가 보이고, 각 갈래는 하단 첨두로 좁아진다.
    float3 keel = ThreeArmSector(float3(p.x, p.y, -p.z));
    float rise = saturate((keel.y + 0.788) / 0.508);
    float ribCenter = lerp(0.029, 0.287, rise * rise * 0.45 + rise * 0.55);
    float2 keelSection = float2(lerp(0.010, 0.104, rise), lerp(0.013, 0.073, rise));
    float2 keelCross = float2(keel.x, keel.z - ribCenter);
    float keelDistance = max(max(-0.788 - keel.y, keel.y + 0.280),
        RoundedSection(keelCross, keelSection, min(0.014, keelSection.y * 0.56)));
    AddSurface(nearest, keelDistance * 0.74, keelCross.y > keelSection.y * 0.72 ? BrassSurface : AlloySurface);
    AddSurface(nearest, Spike(p - float3(0.0, -0.777, 0.0), 0.043, 0.119), HeatedBrassSurface);

    AddSatelliteMount(nearest, p, float3(-0.252, -0.264, -0.149), float3(-0.639, -0.205, -0.111),
        float2(0.085, 0.073), float2(0.066, 0.113));
    AddSatelliteMount(nearest, p, float3(0.249, -0.274, -0.156), float3(0.589, -0.252, -0.123),
        float2(0.075, 0.066), float2(0.058, 0.105));
    return nearest;
}

float GuardianCrystal(float3 p)
{
    return Prism(p - float3(0.0, 0.474, 0.001), 0.124, 0.271, 0.0);
}

void AddGuardianWing(inout float2 nearest, float3 p)
{
    float t = saturate((p.y + 0.545) / 0.928);
    float s = 1.0 - t;
    float arch = 4.0 * s * t;
    float x = 0.718 + 0.173 * saturate(t / 0.425)
        - 0.142 * saturate((t - 0.425) / 0.30) - 0.389 * saturate((t - 0.725) / 0.275);
    float z = lerp(-0.107, 0.145, t) - 0.048 * arch;
    float knee = min(t / 0.425, (1.0 - t) / 0.575);
    float2 section = float2(0.01, 0.019) + float2(0.115, 0.118) * knee;
    float2 crossSection = float2(abs(p.x) * 1.20 - x, p.z - z);
    crossSection.y -= crossSection.x * lerp(0.92, -0.27, t) + abs(crossSection.x) * 0.26;
    float distance = RoundedSection(crossSection, section, min(0.018, section.y * 0.51));
    float cap = max(-0.545 - p.y, p.y - 0.383);
    float edge = abs(crossSection.x) / section.x;
    float surface = edge > 0.74 || crossSection.y > section.y * 0.72 ? BrassSurface : AlloySurface;
    if (t > 0.18 && t < 0.51 && crossSection.y < -section.y * 0.52 && crossSection.x > section.x * 0.17)
        surface = InlaySurface;
    AddSurface(nearest, max(distance, cap) * 0.59, surface);
}

void AddGuardianShield(inout float2 nearest, float3 p)
{
    float x = abs(p.x);
    float t = saturate((p.y + 0.774) / 0.640);
    float shoulder = min(t / 0.73, 1.0 - 0.64 * max(0.0, t - 0.73) / 0.27);
    float width = 0.302 * shoulder + 0.005;
    float depth = lerp(-0.520, -0.420, t) + 0.34 * x;
    float thickness = lerp(0.011, 0.058, t);
    float crestPeak = 0.081 * (1.0 - smoothstep(0.010, 0.084, x));
    float notch = 0.054 * (1.0 - smoothstep(0.022, 0.059, abs(x - 0.108)));
    float crest = p.y + 0.206 + x * 0.32 - crestPeak + notch;
    float2 face = float2(x, p.z - depth);
    float bevel = min(0.009, width * 0.60);
    float dist = max(max(-0.774 - p.y, crest), RoundedSection(face, float2(width, thickness), bevel));
    bool front = face.y < -thickness * 0.59;
    float diamond = x * 2.95 + abs(p.y + 0.465);
    float surface = x > width * 0.83 || crest > -0.026 ? BrassSurface : AlloySurface;
    if (diamond < 0.157 && front) surface = InlaySurface;
    AddSurface(nearest, dist * 0.66, surface);

    float inset = max(diamond - 0.120, abs(p.z - depth + 0.047) - 0.014);
    AddSurface(nearest, inset * 0.67, InlaySurface);
}

float2 Guardian(float3 p)
{
    float2 nearest = float2(GuardianCrystal(p), CrystalSurface);
    float2 polar = SatelliteCutPolar(p.xz);
    AddSatelliteRing(nearest, polar, p.y + 0.139, 0.267, float2(0.055, 0.041), true);
    AddSatelliteRing(nearest, polar, p.y - 0.018, 0.316, float2(0.051, 0.038), true);
    AddSatelliteRing(nearest, polar, p.y - 0.089, 0.348, float2(0.036, 0.041), true);
    AddSatelliteRing(nearest, polar, p.y + 0.046, 0.156, float2(0.030, 0.071), false);
    AddSurface(nearest, Torus(p - float3(0.0, 0.104, 0.0), 0.157, 0.028), HeatedBrassSurface);
    AddSurface(nearest, Torus(p - float3(0.0, 0.182, 0.0), 0.117, 0.023), BrassSurface);

    AddGuardianWing(nearest, p);
    AddGuardianShield(nearest, p);

    float3 wingMount = float3(abs(p.x), p.y, p.z);
    AddSatelliteMount(nearest, wingMount, float3(0.322, -0.036, 0.016), float3(0.686, -0.105, -0.038),
        float2(0.048, 0.055), float2(0.036, 0.054));
    AddSatelliteMount(nearest, wingMount, float3(0.551, -0.077, -0.034), float3(0.676, -0.096, -0.057),
        float2(0.034, 0.052), float2(0.046, 0.061));
    AddSatelliteMount(nearest, p, float3(0.0, -0.126, -0.211), float3(0.0, -0.252, -0.418),
        float2(0.076, 0.092), float2(0.064, 0.074));
    AddSurface(nearest, Spike(p + float3(0.0, 0.220, 0.0), 0.112, 0.154), BrassSurface);

    if (_FacilityShapePreview < 0.5 && _FacilityActivity.z > 0.5 && _FacilityActivity.x > 0.5)
    {
        float axis;
        float flicker = sin(_FacilitySettings.x * 19.0) * 0.021;
        float3 arcStart = float3(-0.015, 0.747, 0.002);
        float3 arcKnee = float3(0.064, 0.795 + flicker, -0.043);
        float3 arcDip = float3(0.111, 0.783 - flicker, -0.012);
        float3 arcLift = float3(0.189, 0.832 + flicker, 0.023);
        float3 arcEnd = float3(0.278, 0.855 - flicker, 0.069);
        AddSurface(nearest, BeamDistance(p, arcStart, arcKnee, 0.010, 0.009, axis), StreamSurface);
        AddSurface(nearest, BeamDistance(p, arcKnee, arcDip, 0.009, 0.008, axis), StreamSurface);
        AddSurface(nearest, BeamDistance(p, arcDip, arcLift, 0.008, 0.006, axis), StreamSurface);
        AddSurface(nearest, BeamDistance(p, arcLift, arcEnd, 0.006, 0.004, axis), StreamSurface);
        AddSurface(nearest, BeamDistance(p, arcLift, float3(0.212, 0.896 + flicker, 0.055),
            0.005, 0.003, axis), StreamSurface);
    }
    return nearest;
}

#endif
