#ifndef ELEMENTAL_LEGION_SPACE_FACILITY_NUCLEUS_SURFACE
#define ELEMENTAL_LEGION_SPACE_FACILITY_NUCLEUS_SURFACE

float3 NucleusGlassNormal(float3 p)
{
    const float3 a = float3(1.0, -1.0, -1.0);
    const float3 b = float3(-1.0, -1.0, 1.0);
    const float3 c = float3(-1.0, 1.0, -1.0);
    const float3 d = float3(1.0, 1.0, 1.0);
    return normalize(a * NucleusCrystal(p + 0.002 * a) + b * NucleusCrystal(p + 0.002 * b)
        + c * NucleusCrystal(p + 0.002 * c) + d * NucleusCrystal(p + 0.002 * d));
}

float3 ShadeNucleusGlass(float3 p, float3 normal, float3 view, float luminosity, float footprint)
{
    float active = saturate(_FacilityActivity.x);
    float seconds = _FacilitySettings.x * active + _FacilityCenterRadius.x * .071;
    float cycle = .5 + .5 * sin(seconds * 1.12);
    float3 turquoise = lerp(float3(0.008, 0.62, 1.0), float3(0.015, 0.96, 0.84), cycle * .62);
    const float3 paleCyan = float3(0.66, 0.96, 1.0);
    float3 art = NucleusArtSpace(p);
    float3 facet = NucleusArtSpace(normal);
    float3 reflected = NucleusArtSpace(reflect(-view, normal));
    float facing = saturate(dot(normal, view));
    float fresnel = 0.046 + 0.954 * pow(1.0 - facing, 5.0);

    // 결정 안에 들어온 광선의 이동 거리만큼 빨강을 먼저 흡수해 청록색 깊이를 만든다.
    float3 transmitted = refract(-view, normal, 0.66);
    float3 entry = p - normal * 0.005;
    float chord = CrystalChord(entry, transmitted, 0);
    float3 absorption = exp2(-chord * float3(6.5, 1.40, 0.78));
    float3 inside = NucleusArtSpace(entry + transmitted * (chord * 0.57));
    float3 lowerFocus = inside - float3(0.04, -0.144, -0.025);
    float3 upperFocus = inside - float3(-0.20, 0.19, 0.18);
    float caustic = exp2(-dot(lowerFocus * lowerFocus, float3(57.0, 49.0, 55.0)));
    float scatter = exp2(-dot(upperFocus * upperFocus, float3(23.0, 21.0, 26.0)));
    float pool = exp2(-dot(lowerFocus * lowerFocus, float3(14.0, 20.0, 14.0)));
    float lowerGlass = smoothstep(0.15, 0.40, chord) * saturate(0.5 - 1.6 * inside.y);
    // 뒤쪽 결정 면의 모서리도 굴절된 위치에서 읽어 안쪽에 비치는 가는 선을 만든다.
    float3 exitPoint = entry + transmitted * (chord + 0.008);
    float backEdge = CrystalEdge(exitPoint, NucleusGlassNormal(exitPoint), 0, footprint);
    float backLight = backEdge * smoothstep(0.20, 0.61, chord) * (0.16 + 0.61 * pool);
    // 반대쪽 삼각면까지 굴절된 좌표에 흐르는 빛을 그려 결정 안쪽에 깊이를 더한다.
    float3 back = NucleusArtSpace(exitPoint);
    float swirl = atan2(inside.z + 0.00001, inside.x) * 2.0 - 7.5 * inside.y - seconds * 1.64;
    float wave = sin(swirl + 1.23 * sin(back.x * 8.5 + back.y * 4.2));
    float vein = exp2(-wave * wave * 38.0) * smoothstep(.19, .52, chord);
    float band = .32 + .68 * pow(.5 + .5 * sin(swirl * .5 + .9 + seconds * .91), 2.0);
    float cyanRibbon = vein * band * (.19 + pool * .59) * active;
    float3 innerLight = absorption * (turquoise * (0.36 * scatter + 1.25 * pool + 1.55 * caustic)
        + paleCyan * (1.52 * caustic * caustic + backLight + cyanRibbon))
        + turquoise * (0.38 * lowerGlass);

    // 넓은 반사광과 좁은 반사광을 서로 다른 삼각 면에 걸친다.
    float sky = max(saturate(dot(facet, float3(-0.62, 0.73, -0.2876))),
        0.85 * saturate(dot(facet, float3(0.39, 0.79, 0.4722))));
    float3 eye = NucleusArtSpace(view);
    float3 right = cross(float3(0.0, 1.0, 0.0), eye);
    float3 upperLight = normalize(eye + float3(0.0, 0.63, 0.0) - right * 0.31);
    float brightFacet = pow(saturate(dot(facet, upperLight)), 57.0);
    float studio = LightPanel(reflected, float3(-0.38, 0.62, -0.6867), 42.0, 0.002);
    float pin = LightPanel(reflected, float3(0.70, 0.50, -0.5099), 126.0, 0.001);
    float facetColor = 0.13 + 0.18 * sky + 0.16 * sky * sky;
    float edge = CrystalEdge(p, normal, 0, footprint);
    float edgeLight = edge * (0.14 + 0.34 * sky + 0.53 * pool + 0.23 * brightFacet)
        * (0.79 + 0.21 * fresnel);
    float innerRim = 0.09 * fresnel + 0.065 * saturate(-art.y * 3.7);
    float3 surfaceLight = turquoise * (facetColor + innerRim)
        + paleCyan * (edgeLight + 1.55 * brightFacet + studio * (0.29 + 0.43 * fresnel) + 0.95 * pin);
    return surfaceLight * (0.36 + 0.62 * luminosity) + innerLight * luminosity;
}

float3 SampleNucleusMetal(TEXTURE2D_PARAM(map, mapSampler), float3 p, float3 weights, float footprint)
{
    // 광선이 닿은 점을 세 축에 투영하고 면의 방향에 따라 섞는다.
    uint width, height;
    map.GetDimensions(width, height);
    float mip = log2(max(1.0, footprint * max(width, height)));
    return SAMPLE_TEXTURE2D_LOD(map, mapSampler, p.zy, mip).rgb * weights.x
        + SAMPLE_TEXTURE2D_LOD(map, mapSampler, p.xz, mip).rgb * weights.y
        + SAMPLE_TEXTURE2D_LOD(map, mapSampler, p.xy, mip).rgb * weights.z;
}

float3 ShadeNucleusExterior(float3 p, float3 normal, float3 view, float surface,
    FacilityShape shape, float luminosity, float active, float footprint)
{
    float3 art = NucleusArtSpace(p);
    float3 face = NucleusArtSpace(normal);
    float facing = saturate(dot(normal, view));
    if (surface == InlaySurface)
    {
        // 핵을 향하는 홈과 상하 보석은 폭을 공유하되 밝기를 따로 잡는다.
        float jewel = smoothstep(0.59, 0.75, abs(art.y)) * (1.0 - smoothstep(0.07, 0.16, abs(art.x)));
        float edge = pow(1.0 - facing, 2.0);
        float coreBand = (abs(art.y) - 0.75) * 26.0;
        float hotspot = exp2(-coreBand * coreBand) * jewel;
        const float3 teal = float3(0.006, 0.58, 0.80);
        return teal * (0.15 + active * (0.49 + 0.19 * edge + 0.12 * jewel))
            + float3(0.29, 0.88, 0.94) * (active * 0.63 * hotspot);
    }

    bool heated = surface == HeatedBrassSurface;
    bool brass = surface == BrassSurface || surface == NucleusPlateBrass || heated;
    bool plate = surface == NucleusPlateBrass || surface == NucleusPlateAlloy;
    float strength = plate ? saturate(_NucleusTextureStrength) : 0.0;
    float3 metalTint = 1.0;
    float polish = 0.0;
    [branch] if (strength > 0.0)
    {
        float3 weights = face * face;
        weights *= weights;
        weights /= weights.x + weights.y + weights.z;
        float scale = brass ? 1.78 : 1.32;
        float spread = scale * footprint / max(facing, 0.34);
        float3 coordinate = art * scale;
        float3 sampleColor;
        float3 middleColor;
        [branch] if (brass)
        {
            sampleColor = SampleNucleusMetal(TEXTURE2D_ARGS(_NucleusBrassMap, sampler_NucleusBrassMap),
                coordinate, weights, spread);
            middleColor = float3(0.320, 0.118, 0.012);
        }
        else
        {
            sampleColor = SampleNucleusMetal(TEXTURE2D_ARGS(_NucleusSteelMap, sampler_NucleusSteelMap),
                coordinate, weights, spread);
            middleColor = float3(0.082, 0.103, 0.130);
        }
        // 이미지의 중간색을 기준으로 색을 보정하고 마모로 밝아진 곳의 반사 폭을 좁힌다.
        float contrast = brass ? 1.48 : 1.23;
        float3 relativeColor = 1.0 + (sampleColor / middleColor - 1.0) * contrast;
        float value = dot(relativeColor, float3(0.2126, 0.7152, 0.0722));
        metalTint = lerp(1.0, clamp(lerp(value.xxx, relativeColor, 0.52), 0.49, 1.55), strength);
        polish = clamp(value - 1.0, -0.43, 0.43) * strength;
    }

    float sharpness = 1.0 + 0.91 * polish;
    float3 reflected = NucleusArtSpace(reflect(-view, normal));
    const float3 key = float3(-0.50, 0.76, -0.4152);
    float keyFace = saturate(dot(face, key));
    float backFace = saturate(dot(face, float3(0.39, 0.77, 0.5050)));
    float skyFace = max(keyFace, backFace * 0.94);
    float rim = pow(1.0 - facing, 4.0);
    float fill = LightPanel(reflected, float3(0.76, 0.28, 0.5865), 9.0, 0.029);
    float keyReflection = LightPanel(reflected, key, (brass ? 36.0 : 17.0) * sharpness, brass ? 0.008 : 0.022);
    float backReflection = LightPanel(reflected, float3(0.39, 0.77, 0.5050), (brass ? 44.0 : 15.0) * sharpness, 0.013);
    float slit = dot(reflected, float3(0.63, -0.24, -0.7386)) - 0.11;
    float streak = exp2(-slit * slit * (brass ? 290.0 : 99.0))
        * smoothstep(0.18, 0.78, dot(reflected, float3(-0.36, 0.69, -0.6273)));
    float facingCore = saturate(dot(normal, -p * rsqrt(max(dot(p, p), 0.005))));
    float innerLight = facingCore * (1.0 - smoothstep(0.47, 0.99, length(p))) * luminosity;
    float occlusion = FacilityOcclusion(p, normal, shape);

    if (brass)
    {
        const float3 champagne = float3(1.0, 0.82, 0.57);
        float3 brassTone = _SpaceBrass.rgb * (0.16 + 0.70 * skyFace + 0.30 * fill);
        float keyPin = LightPanel(reflected, float3(0.26, 0.31, -0.9145), 91.0, 0.001);
        float backPin = LightPanel(reflected, float3(-0.66, 0.45, 0.6016), 86.0, 0.001);
        float3 polished = champagne * (1.24 * keyReflection + 1.02 * backReflection
            + 0.72 * streak + 0.24 * rim * (0.38 + skyFace) + 0.18 * skyFace * skyFace
            + 1.25 * keyPin + 1.07 * backPin);
        float3 capLight = float3(1.0, 0.49, 0.13) * (heated ? 0.29 * active * (0.42 + 0.58 * skyFace) : 0.0);
        return (brassTone * metalTint + polished * lerp(1.0, metalTint, 0.74)) * occlusion
            + capLight + float3(0.012, 0.22, 0.28) * innerLight;
    }

    float grainVisibility = 1.0 - smoothstep(0.001, 0.010, footprint);
    float grain = sin(dot(art, float3(208.0, -113.0, 128.0))) * sin(dot(art, float3(103.0, 141.0, -157.0)));
    float3 darkPanel = FacilityHullColor() * float3(0.57, 0.69, 0.84);
    float3 matte = darkPanel * (0.30 + 1.10 * skyFace + 0.40 * fill + 0.045 * grain * grainVisibility * (1.0 - strength));
    float3 reflection = float3(0.47, 0.53, 0.61) * (0.80 * keyReflection + 0.61 * backReflection
        + 0.39 * streak + 0.11 * rim + 0.22 * fill + 0.19 * skyFace * skyFace);
    return (matte * metalTint + reflection * lerp(1.0, metalTint, 0.80)) * occlusion
        + float3(0.008, 0.36, 0.43) * innerLight;
}

float3 ShadeNucleusSurface(float3 p, float3 normal, float3 view, float surface,
    FacilityShape shape, float luminosity, float active, float footprint)
{
    float3 light;
    [branch] if (surface == CrystalSurface)
        light = ShadeNucleusGlass(p, normal, view, luminosity, footprint);
    else
        light = ShadeNucleusExterior(p, normal, view, surface, shape, luminosity, active, footprint);
    return light;
}

#endif
