#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_SHAPES
#define ELEMENTAL_LEGION_SPACE_FACILITY_SHAPES

static const float AlloySurface = 0.0;
static const float BrassSurface = 1.0;
static const float InlaySurface = 2.0;
static const float CrystalSurface = 3.0;
static const float StreamSurface = 4.0;
static const float HeatedBrassSurface = 5.0;

struct FacilityShape
{
    int kind;
};

FacilityShape GetFacilityShape()
{
    FacilityShape shape;
    shape.kind = (int)_FacilityKind;
    return shape;
}

void AddSurface(inout float2 nearest, float distance, float surface)
{
    if (distance < nearest.x) nearest = float2(distance, surface);
}

float BeamDistance(float3 p, float3 a, float3 b, float widthA, float widthB, out float axis)
{
    float3 ab = b - a;
    float3 local = p - a;
    axis = saturate(dot(local, ab) / dot(ab, ab));
    return length(local - ab * axis) - lerp(widthA, widthB, axis);
}

float Icosahedron(float3 p, float inradius)
{
    float3 a = abs(p);
    float3 n = float3(0.0, 0.3568221, 0.9341724);
    float d = max(dot(a, n), max(dot(a, n.yzx), dot(a, n.zxy)));
    return max(d, dot(a, float3(0.5773503, 0.5773503, 0.5773503))) - inradius;
}

float Prism(float3 p, float width, float halfHeight, float shoulder)
{
    float2 a = abs(p.xz);
    float radial = max(a.x, dot(a, float2(0.5, 0.8660254)));
    float tipSlope = width / (halfHeight * (1.0 - shoulder));
    float tip = (radial + (abs(p.y) - halfHeight * shoulder) * tipSlope - width)
        * rsqrt(1.0 + tipSlope * tipSlope);
    return max(radial - width, tip);
}

float Spike(float3 p, float width, float halfHeight)
{
    float2 a = abs(p.xz);
    float radial = max(a.x, a.y);
    float slope = width / halfHeight;
    return (radial + abs(p.y) * slope - width) * rsqrt(1.0 + slope * slope);
}

float RoundedSection(float2 coordinates, float2 extents, float bevel)
{
    float2 d = abs(coordinates) - extents + bevel;
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - bevel;
}

float Torus(float3 p, float radius, float tube)
{
    return length(float2(length(p.xz) - radius, p.y)) - tube;
}

float3 ThreeArmSector(float3 p)
{
    float3 q = float3(abs(p.x), p.yz);
    if (q.x * 0.8660254 - q.z * 0.5 > q.z)
        q.xz = RotateFacility(q.xz, float2(-0.5, 0.8660254));
    q.x = abs(q.x);
    return q;
}

#include "SpaceFacilityNucleusShape.hlsl"
#include "SpaceFacilitySatelliteShapes.hlsl"
#include "SpaceFacilityForgeShapes.hlsl"

float CrystalDistance(float3 p, int kind)
{
    if (kind == 2) return IgnitionCrystal(p);
    if (kind == 3) return CollectorCrystal(p);
    if (kind >= 4) return GuardianCrystal(p);
    return NucleusCrystal(p);
}

float2 FacilityField(float3 p, FacilityShape shape)
{
    float2 result = float2(4.0, AlloySurface);
    switch (shape.kind)
    {
        case 0:
            // 가져온 금속 틀을 사용할 때는 중앙 결정만 그린다.
            result = _FacilityActivity.w > 1.5 ? float2(NucleusCrystal(p), CrystalSurface) : Nucleus(p);
            break;
        case 1: result = Cohesion(p); break;
        case 2: result = Ignition(p); break;
        case 3: result = Collector(p); break;
        case 4:
        case 5: result = Guardian(p); break;
    }
    return result;
}

#endif
