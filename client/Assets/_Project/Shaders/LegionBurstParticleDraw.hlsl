#ifndef LEGION_BURST_PARTICLE_DRAW_INCLUDED
#define LEGION_BURST_PARTICLE_DRAW_INCLUDED

// MapTestSpaceRendererFeature의 RadialParticleCount와 같아야 합니다.
#define LEGION_BURST_RADIAL_PARTICLES 1152u

struct BurstParticleVaryings
{
    float4 positionCS : SV_POSITION;
    float2 local : TEXCOORD0;
    nointerpolation float3 light : TEXCOORD1;
    nointerpolation float viewDepth : TEXCOORD2;
};

BurstParticleVaryings BurstParticleVertex(uint vertex : SV_VertexID, uint index : SV_InstanceID)
{
    BurstParticleVaryings output = (BurstParticleVaryings)0;
    output.positionCS = float4(2.0, 2.0, .5, 1.0);
    float3 emitter = _BurstLayer.xzy;
    // 앞 번호는 사방으로 퍼지는 입자, 그 뒤 번호는 카메라 옆을 스치는 입자입니다.
    LegionBurstGrain grain;
    if (index < LEGION_BURST_RADIAL_PARTICLES)
        grain = LegionBurstParticle(index, _SpaceTime, emitter, _BurstParticleSettings.z);
    else
        grain = LegionBurstCameraGrain(index, _SpaceTime, emitter, _BurstParticleSettings.z, GetCameraPositionWS(),
            UNITY_MATRIX_V[0].xyz, UNITY_MATRIX_V[1].xyz, _BurstCameraStream);
    float height = GetCameraPositionWS().y - emitter.y;
    // 화면 가장자리에서만 먼 원점을 보정한다. 높이에 대한 일차식이라 입자와 꼬리가 한 직선에 있다.
    float2 shear = -_BurstImageOffset.xy * (height / max(height * height, .0001));
    float3 drawPosition = grain.positionWS;
    drawPosition.xz += _BurstImageOffset.xy + shear * (grain.positionWS.y - emitter.y);
    float3 drawDirection = grain.directionWS;
    drawDirection.xz += shear * drawDirection.y;
    float depth = -TransformWorldToView(drawPosition).z;
    if (depth <= _ProjectionParams.y || grain.emission <= 0.0) return output;
    float4 center = TransformWorldToHClip(drawPosition);
    float4 tip = TransformWorldToHClip(drawPosition + drawDirection);
    float2 screenSize = _ScaledScreenParams.xy;
    float2 displacement = (tip.xy * center.w - center.xy * tip.w) * screenSize;
    float2 along = displacement * rsqrt(max(1e-10, dot(displacement, displacement)));
    if (dot(along, along) < .5) along = float2(1, 0);
    float2 across = float2(-along.y, along.x);
    float displayScale = max(.45, screenSize.y / 940.0);
    float projected = .5 * screenSize.y * abs(UNITY_MATRIX_P[1][1]) * grain.size / center.w;
    float width = clamp(projected, .95 * displayScale, 7.0 * displayScale) * max(0.0, _BurstParticleSettings.y);
    float2 corner = float2(vertex == 1u || vertex == 4u || vertex == 5u ? 1.0 : -1.0,
                           vertex == 2u || vertex == 3u || vertex == 5u ? 1.0 : -1.0);
    float3 viewRay = unity_OrthoParams.w > .5 ? -UNITY_MATRIX_V[2].xyz : normalize(drawPosition - GetCameraPositionWS());
    float facing = abs(dot(normalize(drawDirection), viewRay));
    float elongation = lerp(3.6, 1.25, facing * facing * facing);
    float2 pixelOffset = width * (along * (elongation * corner.x) + across * corner.y);
    output.positionCS = center;
    output.positionCS.xy += pixelOffset * (2.0 / screenSize) * center.w;
    // 카메라 원평면 밖에도 먼 우주가 보인다. 실제 가림에 쓰는 가까운 입자의 깊이는 보존한다.
    #if UNITY_REVERSED_Z
    output.positionCS.z = max(output.positionCS.z, 0.0);
    #else
    output.positionCS.z = min(output.positionCS.z, center.w);
    #endif
    output.local = corner;
    output.viewDepth = depth;
    float pulse = LegionBurstPulse(_SpaceTime, grain.radiusMeters);
    float delivery = pulse / (1.0 + .00065 * grain.radiusMeters);
    float reveal = LegionBurstReveal(_SpaceOpening.x);
    float nearFade = smoothstep(_ProjectionParams.y + .15, _ProjectionParams.y + 8.0, depth);
    float scattering = lerp(.68, 1.0, facing * facing);
    float brightness = grain.emission * max(0.0, _BurstParticleSettings.x) * nearFade * reveal;
    output.light = float3(brightness, delivery, scattering);
    return output;
}

float4 BurstParticleFragment(BurstParticleVaryings input) : SV_Target
{
    float r2 = dot(input.local, input.local);
    clip(1.0 - r2);
    // 행성은 하늘 합성에서 그리므로 불투명 물체의 깊이와 별도로 같은 구의 표면까지 확인한다.
    float3 eye, ray;
    WorldRay(input.positionCS.xy / _ScaledScreenParams.xy, eye, ray);
    input.light.x *= OutsideSpaceWorldDim(eye, ray);
    float distanceAlong = (input.viewDepth + TransformWorldToView(eye).z)
                        / max(.001, dot(ray, -UNITY_MATRIX_V[2].xyz));
    float visibility = LegionFarVisibility();
    if (visibility > 0.0)
    {
        float3 toPlanet = LegionPlanetCenter() - eye;
        float alongRay = dot(toPlanet, ray);
        float3 miss = toPlanet - ray * alongRay;
        float halfChordSq = _LegionFarPlanet.w * _LegionFarPlanet.w - dot(miss, miss);
        if (halfChordSq > 0.0 && alongRay > 0.0 && distanceAlong > alongRay - sqrt(halfChordSq))
            input.light.x *= 1.0 - visibility;
    }
    return float4(LegionBurstParticleRadiance(r2, input.light.x, input.light.y, input.light.z), 0.0);
}

#endif
