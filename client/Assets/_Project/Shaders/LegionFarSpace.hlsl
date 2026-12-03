#ifndef LEGION_FAR_SPACE_INCLUDED
#define LEGION_FAR_SPACE_INCLUDED

float LegionFieldSkyGain(float elapsed)
{
    float battle = elapsed < 0.0 ? 1.0 : smoothstep(5.95, 9.80, elapsed);
    return exp2(_FieldSkyExposure * battle);
}

float LegionFarVisibility()
{
    float reveal = _SpaceOpening.x < 0.0 ? 1.0 : smoothstep(6.0, 9.6, _SpaceOpening.x);
    return _LegionLayoutWorldSize > 0.0 ? saturate(_LegionFarStrength * reveal) : 0.0;
}

float3 LegionPlanetCenter()
{
    return _LegionFarPlanet.xyz + float3(.5, 0.0, .5) * _LegionLayoutWorldSize;
}

// 행성 앞에서만 빛이 산란한다. 등장하는 동안에는 기존 광선 길이에서 표면까지 부드럽게 옮긴다.
float LegionLimitScatterToPlanet(float3 origin, float3 direction, float end)
{
    float limit = end;
    float visibility = LegionFarVisibility();
    [branch] if (visibility > 0.0)
    {
        float3 toCenter = LegionPlanetCenter() - origin;
        float along = dot(toCenter, direction);
        float3 miss = toCenter - direction * along;
        float chordSq = _LegionFarPlanet.w * _LegionFarPlanet.w - dot(miss, miss);
        if (along > 0.0 && chordSq > 0.0)
            limit = lerp(end, min(end, max(0.0, along - sqrt(max(chordSq, 0.0)))), visibility);
    }
    return limit;
}

// 구와 구름을 맵 중앙에 고정합니다. 구의 반지름과 구름 영역의 가로·세로는 월드 미터입니다.
float3 LegionCompositeFarSpace(float3 space, float3 origin, float3 direction)
{
    float visibility = LegionFarVisibility();
    [branch] if (visibility > 0.0)
    {
        // 카메라 접근 중에도 원경은 제자리에 있다. 전장 밖을 자르는 시점과 무관하게 서서히 나타난다.
        float2 mapCenter = 0.5 * _LegionLayoutWorldSize;
        float3 layer = space;
        float distanceToCloud = PlaneDistance(origin, direction, _LegionFarCloudAnchor.y);
        float2 localCloud = origin.xz + direction.xz * distanceToCloud - mapCenter - _LegionFarCloudAnchor.xz;
        float2 uv = .5 + float2(dot(localCloud, float2(.961, .276)), dot(localCloud, float2(-.276, .961)))
            / max(_LegionFarCloudSize.xy, 1.0);
        float cloudEdge = 1.0 - smoothstep(.31, .5, max(abs(uv.x - .5), abs(uv.y - .5)));
        [branch] if (distanceToCloud > 0.0 && cloudEdge > 0.0)
        {
            float density = SAMPLE_TEXTURE2D_LOD(_LegionFarVeil, sampler_LegionFarVeil, uv, 0).r;
            float crest = smoothstep(.19, .84, density);
            float3 gas = float3(.017, .067, .098) * density + float3(.068, .125, .148) * crest * crest;
            layer += gas * (cloudEdge * _LegionFarCloudAnchor.w);
        }

        float3 center = LegionPlanetCenter();
        float3 toCenter = center - origin;
        float along = dot(toCenter, direction);
        float3 perpendicular = toCenter - direction * along;
        float miss = length(perpendicular);
        float radius = max(.001, _LegionFarPlanet.w);
        float rimDistance = miss - radius;
        float aa = max(fwidth(miss), .015);
        [branch] if (along > 0.0 && rimDistance < max(8.0, aa))
        {
            float3 lightDir = normalize(_LegionFarLight.xyz);
            float3 tangentNormal = -perpendicular / max(miss, .00001);
            float rimLight = .29 + .71 * smoothstep(-.28, .75, dot(tangentNormal, lightDir));
            float rim = exp(-abs(rimDistance) / (.70 + 1.05 * rimLight)) * rimLight;
            [branch] if (rimDistance < aa)
            {
                float3 n = normalize(-perpendicular - direction * sqrt(max(0.0, radius * radius - miss * miss)));
                float2 surfaceUV = float2(frac(.65 + atan2(n.x, n.z) / TWO_PI), .5 + asin(clamp(n.y,-1.0,1.0)) / PI);
                float albedo = SAMPLE_TEXTURE2D_LOD(_LegionFarMoon, sampler_LegionFarMoon, surfaceUV, 1.0).r;
                albedo = smoothstep(.25, .70, albedo);
                float diffuse = saturate(dot(n, lightDir));
                // 차가운 반사광은 폭발의 실제 월드 원점에서 온다. 분화구와 어두운 평원의 명암을 살린다.
                float coreFill = saturate(dot(n, normalize(_BurstLayer.xzy - center)));
                float3 irradiance = float3(.014, .019, .024) + float3(.40, .40, .38) * diffuse;
                irradiance += float3(.085, .15, .195) * coreFill * coreFill;
                float3 surface = (.14 + 1.10 * albedo) * irradiance;
                layer = lerp(layer, surface, 1.0 - smoothstep(-aa*.5, aa*.5, rimDistance));
            }
            layer += float3(.12, .32, .50) * rim;
            #if defined(_LEGION_BURST_CROSS_PARTICLES)
            [branch] if (_BurstMoonRimGain > 0.0 && abs(rimDistance) < max(8.0, aa * 4.0))
            {
                // 원판 안쪽은 유지하고, 외곽의 실제 월드 접점까지 광파가 도달한 부분만 푸르게 비춘다.
                float3 surfacePoint = center + tangentNormal * radius;
                float wave = LegionBurstSurfaceWave(surfacePoint, tangentNormal, _BurstLayer.xzy,
                    _SpaceTime, _BurstCrossLight.w, _BurstParticleSettings.w, _BurstAmbientRim);
                float edge = exp2(-abs(rimDistance) / (.95 + .70 * aa))
                           + .20 * exp2(-abs(rimDistance) / (2.0 + .45 * aa));
                layer += float3(.07, 1.12, 1.88) * (wave * edge * _BurstMoonRimGain / LegionFieldSkyGain(_SpaceOpening.x));
            }
            #endif
        }
        space = lerp(space, layer, visibility);
    }
    return space;
}
#endif
