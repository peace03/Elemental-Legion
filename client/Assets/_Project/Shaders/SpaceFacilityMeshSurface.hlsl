#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_MESH_SURFACE
#define ELEMENTAL_LEGION_SPACE_FACILITY_MESH_SURFACE

float SpaceFacilityLightPanel(float3 reflected, float3 axis, float sharpness)
{
    return exp2(-sharpness * (1.0 - saturate(dot(reflected, axis))));
}

half3 ShadeSpaceFacilityMesh(float2 uv, half3 source, half rough, half metal, InputData lighting, SurfaceData surface)
{
    // 필터링으로 경계가 겹쳐도 마스크의 밝은 채널이 다른 부위를 덮지 않게 한다.
    half4 weights = saturate(SAMPLE_TEXTURE2D(_SpaceSurfaceMask,sampler_SpaceSurfaceMask,uv));
    weights /= max(1.0h, dot(weights, half4(1.0h, 1.0h, 1.0h, 1.0h)));
    half metalArea = weights.r + weights.g;
    half energized = weights.b + weights.a;
    half luma = dot(source, half3(.2126,.7152,.0722));
    half sourceDetail = sqrt(saturate(luma));
    half3 steel = _SpaceSteelTint.rgb * (.35h + .90h * sourceDetail);
    half3 brass = _SpaceBrassTint.rgb * (.44h + .96h * sourceDetail);
    half3 core = max(_SpaceCoreTint.rgb, 0.0h);
    half active = saturate(_SpaceSurfaceState.y);
    half3 inlay = max(_SpaceInlayTint.rgb, 0.0h);
    half3 flow = max(_SpaceFlowTint.rgb, 0.0h);
    half3 energyColor = core * weights.b + inlay * weights.a;
    half3 steelPanel = lerp(source, steel, .76h);
    half3 paint = _FacilityBodyColor.rgb * (.13h + .82h * sourceDetail);
    // 마스크 경계의 황동·보석·홈에 칠이 번지지 않도록 강철 비중이 큰 면만 도색한다.
    steelPanel = lerp(steelPanel, paint, .90h * saturate(_FacilityBodyColor.a) * smoothstep(.50h, .90h, weights.r));
    surface.albedo = source * (1.0h - metalArea)
        + steelPanel * weights.r + lerp(source, brass, .80h) * weights.g;
    surface.albedo = lerp(surface.albedo, source * .67h + saturate(energyColor) * .19h, energized * .52h);
    // 배치 전에는 가능 여부를 시설 전체에 표시한다.
    half preview = .62h * saturate(_FacilityPreviewColor.a);
    half3 previewColor = _FacilityPreviewColor.rgb * (.45h + .65h * luma);
    surface.albedo = lerp(surface.albedo, previewColor, preview * lerp(.77h, .65h, saturate(_UseSourceColor)));
    surface.metallic = saturate(lerp(metal, .89h, metalArea) - energized * .52h);
    rough = lerp(rough, lerp(.32h, .235h, weights.g), metalArea * .76h);
    rough = lerp(rough, .19h, energized * .72h);
    surface.smoothness = 1.0h - clamp(rough, .09h, .93h);
    surface.occlusion = lerp(1.0h, .48h + .52h * smoothstep(.02h, .36h, luma), metalArea * .60h);

    float3 normal = lighting.normalWS;
    float3 view = lighting.viewDirectionWS;
    float3 reflected = reflect(-view, normal);
    float rim = 1.0 - saturate(dot(normal, view));
    float fresnel = rim * rim * rim * rim * rim;
    float radiusInverse = max(0.0, _SpaceSurfaceAnchor.w);
    float3 worldOffset = (lighting.positionWS - _SpaceSurfaceAnchor.xyz) * radiusInverse;
    float3 local = FacilityMeshLocalOffset(worldOffset);
    float activity = lerp(.13, 1.0, active);
    float phase = _SpaceSurfaceState.x * max(_SpaceSurfaceFx.y, 0.0) * .54 + _SpaceSurfaceState.z * 6.2831853;
    float3 flowAxes = float3(2.75, 5.35, -2.24);
    float carrier = dot(local, flowAxes) - phase;
    float band = .5 + .5 * cos(carrier + .30 * sin(dot(local, float3(-3.3, 2.0, 4.1)) + phase * .44));
    float flowVisibility = 1.0 - smoothstep(.25, 1.6, fwidth(carrier));
    float energyFlow = pow(saturate(band), 12.0) * flowVisibility;
    float pulse = .92 + .08 * sin(phase * 1.55);
    float capturePulse = saturate(_SpaceSurfaceState.w);
    half brightFacet = smoothstep(.13h, .67h, luma);
    // 보라색 결정의 전류에 가는 폭을 줘 밝은 면과 어두운 면을 함께 남긴다.
    float violet = smoothstep(.10, .40, core.r - core.g) * smoothstep(.18, .63, core.b - core.r);
    float crooked = .06 * sin(local.y * 19.4 - phase) + .021 * sin(local.y * 43.0 + phase * 1.2);
    float fracture = min(abs(local.x - .36 * local.z - crooked), abs(local.z + .23 * local.x + crooked * 1.33));
    float electric = exp2(-fracture * 67.0) * (.24 + .76 * energyFlow) * violet * flowVisibility;
    // 밝은 원본 면과 일치하도록 결정의 반사와 내부 에너지를 분리한다.
    surface.emission = max(_SpaceSurfaceFx.x, 0.0) * activity * pulse * (
        core * weights.b * (.13h + .33h * brightFacet * brightFacet + .18h * fresnel + .40h * energyFlow
            + capturePulse * (.32h + .88h * brightFacet))
        + inlay * weights.a * (.24h + .28h * fresnel + .31h * energyFlow)
        + flow * (energized * (.07h * brightFacet * fresnel + .26h * energyFlow) + weights.b * electric * .90));

    half3 color = UniversalFragmentPBR(lighting, surface).rgb;
    half3 environment = SAMPLE_TEXTURECUBE_LOD(_ReflectionCube,sampler_ReflectionCube,reflected,rough*_ReflectionMipCount).rgb;
    half3 reflectionTint = lerp(.04h, surface.albedo, surface.metallic);
    color += environment * lerp(reflectionTint, 1.0h, fresnel) * _ReflectionStrength;
    float coolPanel = SpaceFacilityLightPanel(reflected, float3(-.48,.80,-.36), lerp(42.0,12.0,rough));
    float goldPanel = SpaceFacilityLightPanel(reflected, float3(.65,.49,.58275), lerp(67.0,17.0,rough));
    float strip = dot(reflected, float3(.89,-.33,.314)) - .18;
    float stripLight = exp2(-strip * strip * lerp(480.0,140.0,rough))
        * smoothstep(.22,.88,dot(reflected,float3(-.30,.91,-.28443)));
    half3 key = half3(.75,.87,1.0) * (.58 * coolPanel + .28 * stripLight);
    half3 warm = half3(1.,.78,.48) * (.77 * goldPanel + .69 * stripLight);
    color += max(_SpaceSurfaceFx.z, 0.0) * (weights.r * key + weights.g * warm)
        * surface.occlusion * (.43h + .57h * sourceDetail + .30h * fresnel);
    color += energized * half3(.51,.82,1.0) * (.22 * coolPanel + .13 * stripLight) * (.31 + .69 * fresnel);

    // 핵과 마주 보는 금속에만 가까운 빛을 더하고 어두운 이음새는 유지한다.
    float distanceSquared = dot(local, local);
    float inward = saturate(dot(normal, -worldOffset * rsqrt(max(.002, distanceSquared))));
    float nearCore = saturate(1.0 - distanceSquared * 1.18);
    float bounce = inward * nearCore * nearCore * min(1.0, radiusInverse * 64.0);
    color += core * (bounce * metalArea * activity * surface.occlusion * max(_SpaceSurfaceFx.w, 0.0) * .52);
    return color;
}

#endif
