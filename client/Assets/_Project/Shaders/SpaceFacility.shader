Shader "ElementalLegion/SpaceFacility"
{
    Properties
    {
        [HideInInspector] _FacilityRotation("시설의 월드 회전", Vector) = (0,0,0,1)
        [HideInInspector] _FacilityCenterRadius("시설 중심과 반경", Vector) = (0,0,0,1)
        [HideInInspector] _FacilitySettings("시간·부유폭·주기·불투명도", Vector) = (0,0.2,7,1)
        [HideInInspector] _FacilityKind("시설 구분", Float) = 0
        [HideInInspector] _FacilityBodyColor("시설 본체의 소유 색", Color) = (0,0,0,0)
        [HideInInspector] _FacilityPreviewColor("배치 가능 여부 색", Color) = (0,0,0,0)
        [HideInInspector] _FacilityElement("탑재 원소 색", Vector) = (0.5,0.14,1,1)
        [HideInInspector] _FacilityActivity("가동 상태와 포집 섬광", Vector) = (1,0,0,0)
        [HideInInspector] _FacilityShapePreview("시설 단색 검토", Float) = 0
        _SpaceAlloy("외장의 남청색 합금", Color) = (0.27,0.34,0.43,1)
        _SpaceBrass("모서리의 금속 색", Color) = (0.84,0.59,0.32,1)
        _SpaceCoreBoost("결정의 발광 밝기", Range(0,2)) = 0.82
        [NoScaleOffset] _NucleusSteelMap("원시핵 장갑 강판", 2D) = "gray" {}
        [NoScaleOffset] _NucleusBrassMap("원시핵 장갑 황동", 2D) = "gray" {}
        _NucleusTextureStrength("원시핵 장갑 질감 강도", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "SpaceFacility"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FacilityVert
            #pragma fragment FacilityFrag
            #include "SpaceFacilityCommon.hlsl"
            #include "SpaceFacilityShapes.hlsl"
            #include "LegionBurstBacklight.hlsl"
            #include "CoreSpill.hlsl"

            TEXTURE2D(_NucleusSteelMap);
            SAMPLER(sampler_NucleusSteelMap);
            TEXTURE2D(_NucleusBrassMap);
            SAMPLER(sampler_NucleusBrassMap);

            float3 FacilityNormal(float3 p, FacilityShape shape)
            {
                float3 normal = 0.0;
                [loop] for (int sampleIndex = 0; sampleIndex < 4; ++sampleIndex)
                {
                    float2 signs = float2(sampleIndex & 1, sampleIndex >> 1) * 2.0 - 1.0;
                    float3 corner = float3(signs, signs.x * signs.y);
                    normal += corner * FacilityField(p + 0.002 * corner, shape).x;
                }
                return normalize(normal);
            }

            float3 EnergyColor(int kind)
            {
                if (kind == 0) return float3(0.013, 0.72, 1.0);
                if (kind == 1) return float3(0.036, 0.82, 0.93);
                if (kind == 2) return float3(0.41, 0.027, 1.0);
                if (kind == 3) return float3(1.0, 0.51, 0.13);
                float3 selected = max(_FacilityElement.rgb, 0.0);
                float peak = max(selected.r, max(selected.g, selected.b));
                return peak > 0.002 ? selected / peak : float3(0.53, 0.20, 1.0);
            }

            float2 CollectorSpark(float3 origin, float3 direction, float start, float limit, float footprint)
            {
                // 포집 궤적은 작은 구와 광선의 교점을 직접 찾아 본체 추적 횟수에 영향을 주지 않는다.
                float2 spark = float2(limit + 1.0, 0.0);
                [loop] for (uint grainIndex = 0u; grainIndex < 28u; ++grainIndex)
                {
                    float grain = float(grainIndex) + 1.0;
                    float variation = frac(grain * 0.61803399);
                    float phase = frac((grain + variation) / 28.0 - _FacilitySettings.x * lerp(0.30, 0.47, variation));
                    float spread = 0.024 + 0.16 * phase;
                    float3 wander = frac(grain * float3(0.76357, 0.40351, 0.93238)) - 0.5;
                    float3 center = float3(0.017 + 0.98 * phase * phase,
                        0.16 + 0.69 * phase, 0.014 + 0.38 * phase + 0.22 * phase * phase);
                    center += wander * spread;
                    float radius = lerp(0.007, 0.021, variation * variation) * (1.0 - 0.33 * phase);
                    float rasterRadius = max(radius, min(0.022, footprint * 0.47));
                    float3 toCenter = center - origin;
                    float centerDistance = dot(direction, toCenter);
                    float3 offsetFromCenter = toCenter - centerDistance * direction;
                    float offsetSquared = dot(offsetFromCenter, offsetFromCenter);
                    float discriminant = rasterRadius * rasterRadius - offsetSquared;
                    float hitDistance = centerDistance - sqrt(max(0.0, discriminant));
                    if (discriminant >= 0.0 && hitDistance >= start && hitDistance < spark.x)
                    {
                        float coverage = saturate(discriminant / (rasterRadius * rasterRadius));
                        float glow = (0.58 + 1.42 * coverage) * (0.65 + 0.35 * cos(grain + phase * 18.0));
                        spark = float2(hitDistance, glow * saturate(radius / rasterRadius + 0.18));
                    }
                }
                return spark;
            }

            float LightPanel(float3 ray, float3 axis, float focus, float roughness)
            {
                return exp2(-max(0.0, 1.0 - dot(ray, axis)) * focus / (1.0 + roughness * focus));
            }

            float3 FacilityEnvironment(float3 ray, float roughness)
            {
                // 서로 다른 폭의 반사광을 만들어 모서리와 넓은 장갑 면의 명암을 나눈다.
                float warm = LightPanel(ray, float3(-0.58, 0.45, -0.67904), 52.0, roughness);
                float cold = LightPanel(ray, float3(0.64, 0.70, 0.31686), 23.0, roughness);
                float starlight = LightPanel(ray, float3(0.29, 0.12, -0.94947), 132.0, roughness);
                float ribbon = dot(ray, float3(0.42, 0.20, 0.88521)) - 0.19;
                float sash = exp2(-ribbon * ribbon / (0.008 + roughness * 0.51))
                    * smoothstep(0.05, 0.42, dot(ray, float3(-0.25, 0.96, 0.12)));
                return float3(0.034, 0.045, 0.063) + float3(1.85, 1.30, 0.74) * warm
                    + float3(0.45, 0.77, 1.25) * cold + float3(4.4, 3.5, 2.3) * starlight
                    + float3(0.16, 0.65, 0.94) * sash;
            }

            float FacilityOcclusion(float3 p, float3 normal, FacilityShape shape)
            {
                // 표면에서 멀어지는 쪽에 다른 부품이 가까우면 틈새에 드는 빛을 줄인다.
                const float2 reach = float2(0.043, 0.135);
                float2 freeSpace = float2(FacilityField(p + normal * reach.x, shape).x,
                    FacilityField(p + normal * reach.y, shape).x);
                float2 blocked = saturate(1.0 - freeSpace / reach);
                return max(0.29, 1.0 - dot(blocked, float2(0.52, 0.33)));
            }

            float3 CrystalCoordinates(float3 p, int kind)
            {
                if (kind == 0) return p * 2.2;
                if (kind == 2)
                {
                    return IgnitionLocal(p) * float3(4.6, 1.0, 4.6);
                }
                if (kind == 3) return (p - float3(0.0, 0.16, 0.01)) * 5.5;
                if (kind >= 4) return (p - float3(0.0, 0.48, 0.0)) * float3(6.3, 3.4, 6.3);
                return p;
            }

            float CrystalChord(float3 entry, float3 ray, int kind)
            {
                // 볼록한 결정은 입사점 안쪽부터 반대 표면까지 여섯 번 이분 탐색한다.
                float near = 0.0;
                float far = kind == 2 ? 2.2 : kind == 0 ? 1.04 : 0.75;
                [loop] for (int sampleIndex = 0; sampleIndex < 6; ++sampleIndex)
                {
                    float midpoint = (near + far) * 0.5;
                    if (CrystalDistance(entry + ray * midpoint, kind) < 0.0) near = midpoint;
                    else far = midpoint;
                }
                return near;
            }

            float CrystalEdge(float3 position, float3 normal, int kind, float footprint)
            {
                float3 tangent = normalize(cross(normal, abs(normal.y) > 0.9 ? float3(1, 0, 0) : float3(0, 1, 0)));
                float3 across = cross(normal, tangent);
                float span = clamp(0.006 + footprint * 0.75, 0.009, 0.026);
                float surfaceDistance = CrystalDistance(position, kind);
                float ridge = max(max(CrystalDistance(position + span * tangent, kind),
                    CrystalDistance(position - span * tangent, kind)),
                    max(CrystalDistance(position + span * across, kind),
                        CrystalDistance(position - span * across, kind)));
                return smoothstep(0.001, 0.40 * span, ridge - surfaceDistance);
            }

            float2 CrystalLight(float3 q, float reach)
            {
                float halo = exp2(-dot(q, q) * 11.0);
                float planeA = abs(dot(q, float3(1.15, 0.34, 0.78)) + 0.24 * sin(q.y * 9.0 + q.z * 3.0));
                float planeB = abs(dot(q, float3(-0.83, 0.30, 1.02)) + 0.14 * sin(q.x * 8.0) + 0.27);
                float current = exp2(-min(planeA, planeB) * 47.0) * saturate(reach - 0.50 * length(q));
                return float2(halo, current);
            }

            float CrystalFocus(float3 q, int kind)
            {
                // 결정 내부의 밝은 지점을 조금 치우쳐 배치해 어두운 면과 밝은 면을 남긴다.
                float3 hot = q - float3(0.20, -0.26, -0.24);
                float3 bounce = q - float3(-0.29, 0.22, -0.30);
                float primary = exp2(-dot(hot * hot, float3(19.0, 13.0, 20.0)));
                float secondary = exp2(-dot(bounce * bounce, float3(25.0, 18.0, 24.0)));
                return primary + secondary * (kind == 3 ? 0.69 : 0.42);
            }

            float3 ShadeCrystal(float3 p, float3 normal, float3 view, float3 energy, int kind, float luminosity, float footprint)
            {
                float facing = saturate(dot(normal, view));
                float fresnel = 0.055 + 0.945 * pow(1.0 - facing, 5.0);
                float3 reflected = FacilityEnvironment(reflect(-view, normal), 0.012);
                float3 transmitted = refract(-view, normal, 0.625);
                if (kind == 1)
                    return energy * luminosity * (0.28 + 1.13 * pow(1.0 - facing, 2.0))
                        + reflected * (fresnel * 0.74 + 0.085);

                float3 entry = p - normal * 0.005;
                float chord = CrystalChord(entry, transmitted, kind);
                float opticalDepth = chord * (kind == 3 ? 6.0 : kind == 0 ? 2.1 : 3.2);
                float3 absorption = exp2(-opticalDepth * (1.9 - energy * 1.65));
                float3 sourceA = CrystalCoordinates(entry + transmitted * (chord * 0.24), kind);
                float3 sourceB = CrystalCoordinates(entry + transmitted * (chord * 0.58), kind);
                float3 sourceC = CrystalCoordinates(entry + transmitted * (chord * 0.82), kind);
                float2 caustics = CrystalLight(sourceA, 0.63) * 0.37
                    + CrystalLight(sourceB, 0.82) * 0.72 + CrystalLight(sourceC, 0.68) * 0.35;
                float2 inner = saturate(caustics * (1.0 - exp2(-opticalDepth * 3.0)));
                float edge = CrystalEdge(p, normal, kind, footprint);
                float3 facetTint = FacilityEnvironment(transmitted, 0.022) * energy * absorption * 0.13;
                float3 colorReflection = reflected * (0.09 + 0.53 * energy) * fresnel;
                float3 fineLight = lerp(energy, float3(0.91, 0.94, 1.0), 0.52);
                float seamLight = pow(saturate(normal.y * 0.57 - normal.z * 0.61 + normal.x * 0.33 + 0.16), 3.7);
                float3 narrowSeams = fineLight * (edge * (0.23 + 0.25 * inner.x + 0.74 * seamLight)
                    + 1.95 * pow(inner.y, 1.65));
                float3 deepLight = energy * (0.07 + 1.44 * pow(inner.x, 1.20));
                if (kind == 2)
                {
                    // 점화로 내부에서 방향이 다른 두 굴절층의 가는 전류가 교차한다.
                    float filamentA = abs(sourceA.x * 0.78 + sourceA.z * 0.49
                        - 0.27 * sin(sourceA.y * 12.0) - 0.08 * sin(sourceA.y * 31.0));
                    float filamentB = abs(sourceC.x * 0.31 - sourceC.z * 0.86
                        + 0.23 * sin(sourceC.y * 15.0 + 0.43) - 0.15);
                    float conduction = exp2(-min(filamentA, filamentB) * 89.0)
                        * saturate(1.0 - abs(sourceB.y) * 1.25) * saturate(opticalDepth * 2.0);
                    narrowSeams += float3(0.70, 0.36, 1.0) * (conduction * 1.44);
                }
                float focus = max(CrystalFocus(sourceA, kind) * 0.78,
                    max(CrystalFocus(sourceB, kind), CrystalFocus(sourceC, kind) * 0.85));
                float3 focalTint = lerp(energy, float3(1.0, 0.93, 0.80), kind == 3 ? 0.72 : 0.46);
                float3 focalLight = focalTint * (3.75 * pow(focus, 1.75) * (1.0 - exp2(-opticalDepth * 2.9)));
                return energy * 0.025 + colorReflection + facetTint + luminosity * (deepLight + narrowSeams + focalLight);
            }

            float3 FacilityHullColor()
            {
                return lerp(_SpaceAlloy.rgb, _FacilityBodyColor.rgb * 0.57, 0.90 * saturate(_FacilityBodyColor.a));
            }

            float3 ShadeMetal(float3 p, float3 normal, float3 view, float3 energy, float surface, FacilityShape shape, float active, float footprint)
            {
                bool heated = surface == HeatedBrassSurface;
                bool brass = surface == BrassSurface || heated;
                float3 metal = brass ? _SpaceBrass.rgb : FacilityHullColor();
                float facing = saturate(dot(normal, view));
                float fresnel = pow(1.0 - facing, 5.0);
                float seamPosition = frac(dot(p, float3(5.4, 2.1, -3.2)));
                float groove = min(seamPosition, 1.0 - seamPosition);
                float seam = 1.0 - smoothstep(0.012, 0.036 + footprint * 3.0, groove);
                float chamfer = exp2(-abs(groove - 0.065) * 155.0);
                float visibleGrain = 1.0 - smoothstep(0.005, 0.031, footprint);
                float comb = sin(dot(p, float3(22.0, 179.0, -37.0))
                    + 0.68 * sin(dot(p, float3(64.0, 11.0, 27.0))));
                float3 brush = float3(0.84, -0.42, 0.33);
                brush -= normal * dot(normal, brush);
                float3 scratchedNormal = normalize(normal + brush * (visibleGrain * comb * 0.009));
                float3 reflected = reflect(-view, scratchedNormal);
                float occlusion = FacilityOcclusion(p, normal, shape);
                float facet = saturate(dot(normal, float3(-0.51, 0.54, -0.66955)));
                float3 specularTint = brass ? lerp(metal * float3(1, 0.73, 0.49), float3(1.0, 0.56, 0.23), 0.38)
                    : lerp(metal * float3(0.50, 0.84, 1.32), float3(0.23, 0.41, 0.72), 0.22);
                specularTint = lerp(specularTint, specularTint * (brass ? 1.55 : 1.35), fresnel);
                float roughness = (brass ? 0.006 : 0.010) + seam * 0.025;
                float3 reflectedLight = FacilityEnvironment(reflected, roughness) * specularTint * (brass ? 0.83 : 0.51);
                float3 fill = metal * (0.029 + facet * 0.098);
                float facingCore = saturate(dot(normal, normalize(-p + 0.0001)));
                float localBounce = facingCore * saturate(1.03 - length(p)) * (0.20 + active * 0.82);
                float signature = p.x * 0.69 - p.z * 0.62 + p.y * 0.28;
                float warmPin = LightPanel(reflected, float3(0.51, 0.30, -0.80616), 89.0, 0.002);
                float coolPin = LightPanel(reflected, float3(-0.56, 0.75, -0.3520), 72.0, 0.003);
                float3 hardReflection = brass ? float3(2.70, 1.63, 0.63) * warmPin
                    : float3(0.58, 1.18, 1.85) * coolPin;
                float coreGlint = exp2(-abs(signature - 0.06) * 15.0) + exp2(-abs(signature + 0.33) * 23.0);
                float3 hot = float3(1.65, 0.70, 0.15) * (heated ? active * (0.25 + 0.28 * fresnel + 1.32 * coreGlint) : 0.0);
                float3 rimTint = brass ? float3(0.24, 0.10, 0.028) : float3(0.047, 0.11, 0.19);
                return (fill + reflectedLight * (1.0 - seam * 0.62) + rimTint * fresnel * 0.34) * occlusion
                    + energy * localBounce * (0.32 + 0.44 * occlusion) + hot + hardReflection * (0.73 * occlusion)
                    + reflectedLight * (0.28 * chamfer * visibleGrain);
            }

            #include "SpaceFacilityNucleusSurface.hlsl"

            float3 ShadeOtherFacility(float3 p, float3 normal, float3 view, float surface,
                FacilityShape shape, float footprint, float active, float luminosity)
            {
                int kind = shape.kind;
                float3 energy = EnergyColor(kind);
                if (surface == StreamSurface)
                {
                    float filament = pow(saturate(dot(normal, view)), 6.0);
                    const float3 corona = float3(0.36, 0.055, 1.0);
                    const float3 discharge = float3(0.78, 0.52, 1.0);
                    return corona * (0.17 + luminosity * 0.76) + discharge * (luminosity * 1.65 * filament);
                }
                if (surface == CrystalSurface)
                    return ShadeCrystal(p, normal, view, energy, kind, luminosity
                        * (1.0 + 0.55 * saturate(_FacilityActivity.y)), footprint);
                if (surface == InlaySurface)
                {
                    const float3 tint = float3(0.055, 0.80, 1.0);
                    float glint = 0.5 + 0.5 * cos(dot(p, float3(32.0, 5.0, -18.0)) - _FacilitySettings.x * 1.3);
                    return tint * (0.24 + active * (0.56 + 0.82 * pow(glint, 5.0)));
                }
                return ShadeMetal(p, normal, view, energy, surface, shape, active, footprint);
            }

            float3 ShadeFacility(float3 p, float3 normal, float3 view, float surface, FacilityShape shape, float footprint)
            {
                float active = saturate(_FacilityActivity.x);
                float pulse = 0.94 + 0.06 * sin(_FacilitySettings.x * 2.25 + _FacilityCenterRadius.x * 0.071);
                float luminosity = lerp(0.22, _SpaceCoreBoost * pulse, active);
                float3 color;
                [branch] if (shape.kind == 0)
                    color = ShadeNucleusSurface(p, normal, view, surface, shape, luminosity, active, footprint);
                else
                    color = ShadeOtherFacility(p, normal, view, surface, shape, footprint, active, luminosity);
                float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
                return lerp(color, _FacilityPreviewColor.rgb * (0.45 + 0.65 * luminance),
                    0.40 * saturate(_FacilityPreviewColor.a));
            }

            FacilityOutput FacilityFrag(FacilityVaryings input)
            {
                float footprint = max(length(ddx(input.proxy)), length(ddy(input.proxy)));
                float threshold = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
                clip(_FacilitySettings.w - threshold - 0.00001);

                float3 origin, direction;
                FacilityRay(input.proxy, origin, direction);
                float3 inverse = lerp(-1.0, 1.0, step(0.0, direction)) / max(abs(direction), 0.000001);
                float3 boxA = (-FacilityExtents - origin) * inverse;
                float3 boxB = (FacilityExtents - origin) * inverse;
                float3 near = min(boxA, boxB);
                float3 far = max(boxA, boxB);
                float distance = max(0.0, max(near.x, max(near.y, near.z)));
                float exit = min(far.x, min(far.y, far.z));
                clip(exit - distance);
                FacilityShape shape = GetFacilityShape();
                bool shapePreview = _FacilityShapePreview > 0.5;
                float2 spark = float2(exit + 1.0, 0.0);
                if (!shapePreview && shape.kind == 3 && _FacilityActivity.x > 0.5)
                    spark = CollectorSpark(origin, direction, distance, exit, footprint);
                float3 hitPosition = origin + direction * distance;
                float2 hit = float2(4.0, AlloySurface);
                const float epsilon = 0.0035;
                float bodyLimit = min(exit, spark.x);

                // 시설의 경계 안에서만 추적하고 실제 표면이 닿은 픽셀만 색과 깊이를 쓴다.
                [loop] for (int stepIndex = 0; stepIndex < 56; ++stepIndex)
                {
                    hitPosition = origin + direction * distance;
                    hit = FacilityField(hitPosition, shape);
                    if (abs(hit.x) < epsilon) break;
                    distance += max(abs(hit.x) * 0.76, epsilon);
                    if (distance > bodyLimit) break;
                }
                FacilityOutput output;
                if (abs(hit.x) < epsilon && distance <= bodyLimit)
                {
                    output.depth = FacilityDepth(hitPosition);
                    float3 normal = FacilityNormal(hitPosition, shape);
                    if (shapePreview)
                    {
                        // 같은 단색 조명으로 곡면, 접합부와 앞뒤 가림을 비교한다.
                        float key = saturate(dot(normal, float3(-0.45, 0.72, -0.5283)));
                        float fill = saturate(dot(normal, float3(0.48, -0.25, -0.84)));
                        float ambient = FacilityOcclusion(hitPosition, normal, shape);
                        float gray = (0.205 + 0.54 * key + 0.16 * fill) * lerp(0.58, 1.0, ambient);
                        output.color = float4(gray.xxx, 1.0);
                    }
                    else
                    {
                        float3 shaded = ShadeFacility(hitPosition, normal, -direction, hit.y, shape, footprint);
                        float3 normalWS = normalize(RotateVectorByQuat(_FacilityRotation, normal));
                        float3 viewWS = normalize(RotateVectorByQuat(_FacilityRotation, -direction));
                        shaded += LegionBurstBacklight(FacilityLocalToWorld(hitPosition), normalWS, viewWS);
                        shaded += LegionCoreSpill(FacilityLocalToWorld(hitPosition), normalWS);
                        output.color = float4(shaded, 1.0);
                    }
                }
                else
                {
                    clip(exit - spark.x);
                    output.depth = FacilityDepth(origin + direction * spark.x);
                    output.color = float4(float3(2.72, 1.38, 0.48) * spark.y * (1.0 + saturate(_FacilityActivity.y)), 1.0);
                }
                return output;
            }
            ENDHLSL
        }
    }
}
