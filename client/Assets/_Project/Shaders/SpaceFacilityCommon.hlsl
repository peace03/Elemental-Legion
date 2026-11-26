#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_COMMON
#define ELEMENTAL_LEGION_SPACE_FACILITY_COMMON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _FacilityCenterRadius;
    float4 _FacilityRotation;
    float4 _FacilitySettings;
    float4 _FacilityBodyColor;
    float4 _FacilityPreviewColor;
    float4 _FacilityElement;
    float4 _FacilityActivity;
    float4 _SpaceBrass;
    float4 _SpaceAlloy;
    float4 _ShieldColor;
    float4 _VortexColor;
    float _FacilityKind;
    float _SpaceCoreBoost;
    float _ShieldStrength;
    float _VortexIntensity;
    float _FacilityShapePreview;
    float _NucleusTextureStrength;
CBUFFER_END

static const float3 FacilityExtents = float3(1.12, 1.32, 1.12);

struct FacilityVaryings
{
    float4 positionCS : SV_POSITION;
    float3 proxy : TEXCOORD0;
};

struct FacilityOutput
{
    float4 color : SV_Target;
    float depth : SV_Depth;
};

float3 FacilityCenter()
{
    float3 center = _FacilityCenterRadius.xyz;
    float phase = dot(center.xz, float2(0.071, 0.093));
    center.y += sin(_FacilitySettings.x * 6.2831853 / max(1.0, _FacilitySettings.z) + phase) * _FacilitySettings.y;
    return center;
}

float3 FacilityLocalToWorld(float3 position)
{
    return FacilityCenter() + RotateVectorByQuat(_FacilityRotation, position) * _FacilityCenterRadius.w;
}

float3 FacilityInverseRotate(float3 offset)
{
    // 단위 회전의 켤레를 적용한다. URP 회전식은 회전값이 모두 0인 경우에도 입력을 보존한다.
    return RotateVectorByQuat(float4(-_FacilityRotation.xyz, _FacilityRotation.w), offset);
}

float3 FacilityWorldToLocal(float3 position)
{
    return FacilityInverseRotate(position - FacilityCenter()) / max(0.001, _FacilityCenterRadius.w);
}

FacilityVaryings FacilityVert(uint vertexID : SV_VertexID)
{
    // 바깥 면의 법선을 유지하고 앞면을 컬링해 카메라가 경계 안에 들어가도 광선을 그린다.
    uint face = vertexID / 6u;
    uint corner = vertexID % 6u;
    float u = (corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0;
    float v = corner >= 2u && corner != 3u ? 1.0 : -1.0;
    float signFace = (face & 1u) == 0u ? 1.0 : -1.0;
    float3 box = face < 2u ? float3(signFace, u * signFace, v)
        : face < 4u ? float3(v, signFace, u * signFace)
        : float3(u * signFace, v, signFace);
    FacilityVaryings output;
    output.proxy = box * FacilityExtents;
    output.positionCS = TransformWorldToHClip(FacilityLocalToWorld(output.proxy));
    return output;
}

void FacilityRay(float3 proxy, out float3 origin, out float3 direction)
{
    float3 camera = FacilityWorldToLocal(GetCameraPositionWS());
    if (IsPerspectiveProjection())
    {
        direction = normalize(proxy - camera);
        origin = camera;
    }
    else
    {
        direction = FacilityInverseRotate(GetViewForwardDir());
        origin = proxy - direction * dot(proxy - camera, direction);
    }
}

float FacilityDepth(float3 position)
{
    float4 clipPoint = TransformWorldToHClip(FacilityLocalToWorld(position));
    clip(clipPoint.w);
    float depth = clipPoint.z / clipPoint.w;
    #if !UNITY_REVERSED_Z
    depth = (depth - UNITY_NEAR_CLIP_VALUE) / (1.0 - UNITY_NEAR_CLIP_VALUE);
    #endif
    clip(min(depth, 1.0 - depth));
    return depth;
}

float2 RotateFacility(float2 p, float2 cs)
{
    return float2(dot(p, float2(cs.x, -cs.y)), dot(p, cs.yx));
}

#endif
