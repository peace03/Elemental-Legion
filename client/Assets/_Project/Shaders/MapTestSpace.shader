Shader "Elemental Legion/MapTest Space"
{
    Properties
    {
        [NoScaleOffset] _StarTex ("별밭", 2D) = "black" {}
        [ToggleUI] _DistantStars ("먼 하늘에 별 고정", Float) = 0
        [ToggleUI] _ClipSpaceToWorld ("전장 경계 밖 배경을 어둡게 표시", Float) = 0
        _OutsideWorldDim ("전장 경계 밖 배경의 밝기 비율", Range(0, 1)) = 0.35
        _OutsideWorldFade ("경계에서 바깥 밝기까지 어두워지는 거리 (m)", Range(1, 300)) = 60
        _StarTint ("별빛 색", Color) = (1, 1, 1, 1)
        _StarIntensity ("별빛 밝기", Range(0, 4)) = 1
        _FarGroupIntensity ("먼 별무리의 밝기", Range(0, 3)) = 0
        _FarGroupBounds ("먼 별무리 중심 X·Z와 반폭 X·Z (m)", Vector) = (-1500, 3300, 1150, 690)
        _FarGroupTint ("먼 별무리의 색", Color) = (0.79, 0.85, 0.94, 1)
        _TwinkleStrength ("별빛이 반짝이는 강도", Range(0, 1)) = 0.32
        _TwinkleSpeed ("별빛이 반짝이는 속도", Range(0, 3)) = 1
        _SpaceColor ("우주 바탕색", Color) = (0.005, 0.012, 0.022, 1)
        _LegionFarStrength ("원경 행성과 성운의 선명도", Range(0, 1)) = 0
        _FieldSkyExposure ("전투 배경 노출 보정 (EV)", Range(-2, 1)) = 0
        _LegionFarPlanet ("맵 중심 기준 행성 중심 XYZ와 반지름 (m)", Vector) = (430, -326, 468, 139.5)
        _LegionFarCloudAnchor ("맵 중심 기준 성운 중심 XYZ와 밝기", Vector) = (-440, -376, -9, 1)
        _LegionFarCloudSize ("성운의 가로와 세로 크기 (m)", Vector) = (414, 404, 0, 0)
        _LegionFarLight ("시설 주광을 향한 월드 방향", Vector) = (0.355, 0.743, -0.567, 0)
        [NoScaleOffset] _LegionFarMoon ("행성 표면", 2D) = "gray" {}
        [NoScaleOffset] _LegionFarVeil ("성운의 가스 밀도", 2D) = "black" {}
        [NoScaleOffset] _BurstTex ("빅뱅 발광", 2D) = "black" {}
        [NoScaleOffset] _BurstFlowTex ("빅뱅의 가는 가스 결", 2D) = "black" {}
        [Toggle(_LEGION_BURST_CROSS_PARTICLES)] _BurstCrossParticles ("빅뱅에 흰 십자와 푸른 입자 표시", Float) = 0
        _BurstCrossLight ("십자의 기본 밝기·최대 밝기·크기·맥동 속도", Vector) = (1, 3.8, 1, 1)
        _BurstBattleCross ("전투 중 십자의 밝기·크기 배율 (섬광 순간에는 기본값으로 커짐)", Vector) = (0.35, 0.5, 0, 0)
        _BurstCameraStream ("카메라로 날아오는 입자의 밝기·속도 배율·스치는 최소·최대 반경 (m)", Vector) = (1, 1, 4, 32)
        _BurstParticleSettings ("입자의 밝기·크기·이동 속도·광파 속도", Vector) = (1, 1, 1, 1)
        _BurstRockRimGain ("광파가 암석의 가장자리를 비추는 밝기", Range(0, 4)) = 1
        _BurstMoonRimGain ("광파가 달의 가장자리를 비추는 밝기", Range(0, 4)) = 1
        _BurstBacklightGain ("빅뱅이 원소·시설의 외곽을 뒤에서 비추는 역광 밝기", Range(0, 4)) = 1
        _BurstDustGain ("광파가 카메라 근처 먼지를 비추는 밝기", Range(0, 4)) = 1
        _BurstAmbientRim ("섬광이 없을 때도 빅뱅이 암석·달의 가장자리를 은은하게 비추는 비율", Range(0, 1)) = 0.2
        _BurstFlowStrength ("빅뱅 가스의 밀도와 발광", Range(0, 2)) = 0
        _BattlefieldBurstGasGain ("전장 빅뱅 가스의 발광 보정", Range(1, 2)) = 1
        _BurstFlowSpeed ("빅뱅 가스가 흐르는 속도", Range(0, 2)) = 1
        _BurstIntensity ("빅뱅 밝기", Range(0, 8)) = 1.45
        _BurstPulseStrength ("빅뱅 빛결의 강도", Range(0, 0.95)) = 0.52
        _BurstPulseSpeed ("빅뱅 빛결이 퍼지는 속도", Range(0, 3)) = 1
        _BurstPulseOffset ("빅뱅 빛결의 시작 위상 (한 주기)", Range(0, 1)) = 0
        _BurstPropagationStrength ("빅뱅 핵에서 전장까지 이어지는 산란광의 강도", Range(0, 4)) = 0
        _BurstFogColor ("빅뱅이 비추는 성운의 색", Color) = (0.38, 0.60, 0.86, 1)
        _BurstScatter ("성운에 번지는 빅뱅 빛의 강도", Range(0, 2)) = 0.68
        _BurstScatterReach ("빅뱅 빛이 닿는 거리 (발광 반폭 배수)", Range(0.2, 2)) = 0.9
        _HaloStrength ("중간 깊이 성운에 번지는 빅뱅 후광", Range(0, 2)) = 0.65
        [NoScaleOffset] _NoiseTex ("성운 입체 노이즈", 3D) = "" {}
        _FogShadow ("성운의 그늘진 색", Color) = (0.09, 0.24, 0.31, 1)
        _FogLight ("성운의 밝은 색", Color) = (0.28, 0.46, 0.49, 1)
        _FogDensity ("성운 밀도", Range(0, 4)) = 0.78
        _VolumeFill ("성운 사이에 넓게 깔리는 안개의 밀도", Range(0, 1)) = 0.22
        _DeepDustBase ("빅뱅과 전장 사이를 채우는 기본 먼지 밀도", Range(0, 0.5)) = 0
        _DeepDustLayers ("중간중간 뭉친 먼지층의 추가 밀도", Range(0, 1)) = 0
        _VeilCenter ("전경 안개 중심 (XYZ, 구 반지름 단위)", Vector) = (0.087, 0.45, -0.211, 0)
        _VeilRadii ("전경 안개 반폭·반높이·반길이 (구 반지름 단위)", Vector) = (0.047, 0.22, 0.19, 0)
        _VeilDensity ("빅뱅 앞을 지나는 안개의 밀도", Range(0, 7)) = 5.6
        _DustIntensity ("중간 깊이 먼지의 밝기", Range(0, 3)) = 1
        _DustSize ("중간 깊이 먼지의 크기 배율", Range(0.5, 2)) = 1
        _DustTint ("중간 깊이 먼지의 색", Color) = (0.56, 0.68, 0.67, 1)
        _WispScale ("성운 무늬 배율", Range(0.3, 3)) = 1
        _DriftSpeed ("성운이 흐르는 속도", Range(0, 3)) = 0.4
        [Header(Traveling battlefield dust)]
        _NearDustStrength ("가까운 광물 먼지의 선명도", Range(0, 1)) = 0
        _NearDustSpacing ("가까운 먼지 무리의 간격 (m)", Range(5, 24)) = 11
        _NearDustTint ("가까운 광물 먼지의 색", Color) = (0.54, 0.64, 0.65, 1)
        _TravelDustBase ("전장에 고르게 깔리는 먼지 밀도", Range(0, 0.02)) = 0
        _TravelDustPatches ("이동하는 구역의 추가 먼지 밀도", Range(0, 0.03)) = 0
        _TravelDustWidth ("이동하는 먼지층의 간격 (m)", Range(24, 320)) = 126
        _TravelDustHalfHeight ("이동 평면 위아래의 먼지 높이 (m)", Range(12, 160)) = 92
        _TravelDustSpeed ("바람 속도 (m/s)", Range(0, 20)) = 5.3
        _TravelDustAngle ("바람 방향 (도, +X에서 +Z로)", Range(-180, 180)) = 23
        _TravelDustMaxOpacity ("전장 먼지의 최대 불투명도", Range(0, 1)) = 0.76
        _TravelDustColor ("빛이 닿지 않는 전장 먼지의 색", Color) = (0.19, 0.32, 0.35, 1)
        _TravelDustBurstStrength ("전장 먼지에 번지는 빅뱅 빛의 세기", Range(0, 3)) = 0
        _TravelDustBurstReach ("전장 먼지에 빅뱅 빛이 퍼지는 수평 반경 (m)", Range(100, 1500)) = 275
        [Header(URP Volumetric Lighting)]
        [ToggleUI] _VolumetricLighting ("깊이를 사용해 빅뱅 산란광 합성", Float) = 0
        _VolumetricLightStrength ("화면에 합성하는 산란광 세기", Range(0, 4)) = 1
        [IntRange] _VolumetricLightSteps ("시선의 산란 표본 수", Range(12, 32)) = 20
        [IntRange] _VolumetricLightDownsample ("산란 해상도 축소 배수", Range(2, 4)) = 3
        _VolumetricLightAnisotropy ("빛이 진행 방향으로 더 강하게 보이는 정도", Range(0, 0.65)) = 0.26
        _VolumetricLightDustShadows ("광원 앞의 먼지가 빛을 약하게 만드는 정도", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "MapTestTravelDust.hlsl"

        TEXTURE2D(_StarTex); SAMPLER(sampler_StarTex);
        TEXTURE2D(_BurstTex); SAMPLER(sampler_BurstTex);
        TEXTURE2D(_BurstFlowTex); SAMPLER(sampler_BurstFlowTex);
        TEXTURE2D(_LegionFarMoon); SAMPLER(sampler_LegionFarMoon);
        TEXTURE2D(_LegionFarVeil); SAMPLER(sampler_LegionFarVeil);
        TEXTURE3D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_MapTestFog);
        TEXTURE2D_X_FLOAT(_MapTestDustDepth);
        TEXTURE2D(_MapTestVolumetricLight);

        CBUFFER_START(UnityPerMaterial)
            float4 _StarTint, _SpaceColor, _FogShadow, _FogLight, _BurstFogColor;
            float4 _VeilCenter, _VeilRadii, _DustTint;
            float4 _FarGroupBounds, _FarGroupTint;
            float4 _NearDustTint;
            float4 _BurstCrossLight, _BurstParticleSettings, _BurstBattleCross, _BurstCameraStream;
            float _BurstRockRimGain, _BurstMoonRimGain, _BurstAmbientRim, _BurstDustGain, _BurstBacklightGain;
            float4 _LegionFarPlanet, _LegionFarCloudAnchor, _LegionFarCloudSize, _LegionFarLight;
            float _LegionFarStrength;
            float _FieldSkyExposure;
            float _BurstFlowStrength, _BurstFlowSpeed, _BattlefieldBurstGasGain;
            float _NearDustStrength, _NearDustSpacing;
            float _StarIntensity, _BurstIntensity, _FogDensity, _WispScale, _DriftSpeed;
            float _TwinkleStrength, _TwinkleSpeed, _BurstPulseStrength, _BurstPulseSpeed;
            float _VolumeFill, _BurstScatter, _BurstScatterReach, _VeilDensity;
            float _HaloStrength, _DustIntensity, _DustSize, _FarGroupIntensity;
            float _DistantStars, _ClipSpaceToWorld, _OutsideWorldDim, _OutsideWorldFade;
            float _DeepDustBase, _DeepDustLayers, _TravelDustHalfHeight;
            float _VolumetricLightStrength, _VolumetricLightSteps, _VolumetricLightAnisotropy, _VolumetricLightDustShadows;
        CBUFFER_END
        float4 _MapSphere, _StarLayer, _BurstLayer;
        float4 _BurstImageOffset;
        // 경과 시간(-1이면 평소 우주), 원점 밝기, 먼지 양, 별 구름의 초기 반경 배율입니다.
        float4 _SpaceOpening;
        // 원시핵의 월드 중심과 먼지 반경, 응집 진행률·회전량·흰 섬광의 밝기·출현 진행률입니다.
        float4 _OpeningNucleus, _OpeningNucleusVortex;
        float _FogSteps, _SpaceTime, _MapTestSpaceWorldSize;
        float _LegionLayoutWorldSize;
        float _MapTestVolumetricActive;
        float4 _MapTestVolumetricDepthScale, _MapTestVolumetricSize;
        #include "LegionOpeningSpace.hlsl"
        #include "LegionBurstFlow.hlsl"
        #include "LegionBurstParticles.hlsl"

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(uint vertexID : SV_VertexID)
        {
            Varyings result;
            result.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            result.uv = GetFullScreenTriangleTexCoord(vertexID);
            return result;
        }

        void WorldRay(float2 uv, out float3 origin, out float3 direction)
        {
            origin = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
            #if UNITY_REVERSED_Z
            const float farDepth = 0.0;
            #else
            const float farDepth = 1.0;
            #endif
            float3 farPoint = ComputeWorldSpacePosition(uv, farDepth, UNITY_MATRIX_I_VP);
            direction = normalize(farPoint - origin);
        }

        // 평행하거나 카메라 뒤에 있는 평면은 광선에 보이지 않는다.
        float PlaneDistance(float3 origin, float3 direction, float height)
        {
            return abs(direction.y) > 0.00001 ? (height - origin.y) / direction.y : -1.0;
        }

        bool HasSpaceWorldBounds()
        {
            return _ClipSpaceToWorld > 0.5 && _MapTestSpaceWorldSize > 0.0;
        }

        #include "LegionNearDust.hlsl"
        #include "LegionFarSpace.hlsl"

        // 시선이 이동면에 닿은 점이 맵 밖으로 나간 거리(m)입니다. 위를 보는 시선은 무한히 먼 바깥으로 봅니다.
        float OutsideSpaceWorldDistance(float3 origin, float3 direction)
        {
            float distance = PlaneDistance(origin, direction, 0.0);
            if (distance < 0.0) return 1e6;
            float2 ground = origin.xz + distance * direction.xz;
            float2 beyond = max(-ground, ground - _MapTestSpaceWorldSize);
            return max(beyond.x, beyond.y);
        }

        // 맵 밖 배경을 끊지 않고 경계부터 서서히 어둡게 합니다.
        float OutsideSpaceWorldDim(float3 origin, float3 direction)
        {
            [branch] if (!HasSpaceWorldBounds()) return 1.0;
            float beyond = OutsideSpaceWorldDistance(origin, direction);
            return lerp(1.0, saturate(_OutsideWorldDim), smoothstep(0.0, max(1.0, _OutsideWorldFade), beyond));
        }

        bool IsOutsideSpaceWorld(float3 origin, float3 direction)
        {
            // 먼 별의 깊이와 무관하게 유닛 이동면의 실제 전장 모서리에 맞춥니다.
            float distance = PlaneDistance(origin, direction, 0.0);
            float2 ground = origin.xz + distance * direction.xz;
            return distance < 0.0 || any(ground < 0.0) || any(ground > _MapTestSpaceWorldSize);
        }

        float2 NebulaRayRange(float3 toCenter, float3 direction, float radius)
        {
            float along = dot(toCenter, direction);
            float3 perpendicular = toCenter - along * direction;
            float halfChordSquared = radius * radius - dot(perpendicular, perpendicular);
            if (halfChordSquared <= 0.0)
                return 0.0;

            float halfChord = sqrt(halfChordSquared);
            return float2(max(0.0, along - halfChord), along + halfChord);
        }

        struct NebulaField
        {
            float3 bendDrift, broadDrift, detailDrift, inverseVeilRadii;
            float nearBlendWidth;
        };

        NebulaField CaptureNebulaField(float coreDepth)
        {
            // 큰 안개와 가는 결은 서로 다른 속도로 움직입니다.
            float flowTime = _SpaceTime * _DriftSpeed;
            NebulaField field;
            field.bendDrift = float3(0.011, -0.003, 0.007) * flowTime;
            field.broadDrift = float3(0.020, 0.004, -0.014) * flowTime;
            field.detailDrift = float3(-0.031, 0.009, 0.042) * flowTime;
            field.inverseVeilRadii = rcp(max(_VeilRadii.xyz, 0.001));
            field.nearBlendWidth = saturate(max(1.0, _TravelDustHalfHeight) / coreDepth);
            return field;
        }

        // 구 중심 기준 좌표를 반지름 단위로 받아 크기를 조절해도 같은 무늬를 유지한다.
        float4 SampleWisp(float3 local, float3 bendDrift, float3 broadDrift, float3 detailDrift, float3 inverseVeilRadii)
        {
            float2 flow = float2(dot(local.xz, float2(0.84, 0.54)),
                                 dot(local.xz, float2(-0.54, 0.84)));
            float3 field = float3(flow.x, local.y, flow.y) * _WispScale;
            float bend = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                field * float3(0.32, 0.35, 0.21) + bendDrift + float3(0.27, 0.38, 0.71), 0).r;
            // 높이에 따라 결의 기울기가 달라져, 사선으로 보면 앞뒤의 안개 가닥이 서로 비껴간다.
            field.z += (bend - 0.42) * 0.85 + field.y * (0.31 + field.x * 0.26);
            float3 broadUV = field * float3(0.23, 0.34, 0.51) + broadDrift + float3(0.37, 0.52, 0.19);
            float broad = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, broadUV, 0).r;
            float3 detailUV = field * float3(0.92, 0.42, 1.85) + detailDrift + float3(0.11, 0.49, 0.73);
            float detail = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                detailUV, 0).r;
            float ridge = smoothstep(0.35, 0.75, broad + (detail - 0.42) * 0.43);
            float filament = smoothstep(0.3, 0.7, detail);

            // 성운 가닥 사이에도 옅은 입자가 있고, 구의 바깥으로 갈수록 두 밀도가 함께 줄어든다.
            float edge = 1.0 - smoothstep(0.3, 1.0, dot(local, local));
            float haze = _VolumeFill * lerp(0.3, 1.0, smoothstep(0.23, 0.72, bend));
            float strands = ridge * ridge * lerp(0.38, 1.18, filament);
            float lit = smoothstep(0.39, 0.75, broad + (detail - 0.42) * 0.6);

            // 전경의 가는 안개 한 줄기가 바깥쪽 섬광과 비스듬히 겹친다. 주변 성운의 결을 따라 휘어진다.
            float3 veil = local - _VeilCenter.xyz;
            veil.x += 0.28 * veil.z + 2.4 * veil.z * veil.z + (broad - 0.42) * 0.08;
            veil *= inverseVeilRadii;
            // 한쪽은 얇게 말리고 반대쪽은 풀어지도록, 중심선 양옆의 폭과 산란광을 다르게 준다.
            veil.x *= lerp(0.8, 1.45, smoothstep(-0.3, 0.5, veil.x));
            float envelope = saturate(1.0 - dot(veil, veil));
            float veilDensity = _VeilDensity * envelope * envelope * lerp(0.64, 1.25, filament);
            float density = haze + strands + veilDensity;
            float veilLight = 0.05 + 0.58 * smoothstep(-0.3, 0.68, veil.x) + 0.22 * filament;
            return float4(density * edge, lerp(lit, veilLight, veilDensity / max(density, 0.0001)),
                lerp(bend, detail, 0.38), edge);
        }

        float DeepDustDensity(float rise, float grain, float edge, float nearBlendWidth)
        {
            // 옅은 먼지는 높이 전체에 남고, 기존 성운 노이즈로 두 짙은 층의 높이와 밀도를 흔듭니다.
            float filledDepth = smoothstep(-0.08, 0.0, rise) * (1.0 - smoothstep(1.0 - nearBlendWidth, 1.0, rise));
            float unevenHeight = rise + (grain - 0.5) * 0.22;
            float farLayer = 1.0 - smoothstep(0.03, 0.18, abs(unevenHeight - 0.31));
            float nearLayer = 1.0 - smoothstep(0.035, 0.20, abs(unevenHeight - 0.72));
            float clumps = smoothstep(0.30, 0.72, grain);
            float layers = (0.72 * farLayer + nearLayer) * lerp(0.20, 1.0, clumps);
            return filledDepth * edge * (_DeepDustBase + layers * _DeepDustLayers);
        }

        float2 SampleNebula(float3 local, float rise, NebulaField field)
        {
            float4 wisp = SampleWisp(local, field.bendDrift, field.broadDrift, field.detailDrift, field.inverseVeilRadii);
            // 광원이 어두워지거나 꺼져도 먼지 밀도는 그대로입니다.
            [branch] if (_DeepDustBase + _DeepDustLayers > 0.0)
                wisp.x += DeepDustDensity(rise, wisp.z, wisp.w, field.nearBlendWidth);
            return wisp.xy;
        }

        float4 IntegrateFog(Varyings input) : SV_Target
        {
            float3 origin, direction;
            WorldRay(input.uv, origin, direction);
            float radius = _MapSphere.w;
            if (radius <= 0.0 || _FogDensity <= 0.0)
                return 0.0;

            float3 toCenter = _MapSphere.xyz - origin;
            float2 range = NebulaRayRange(toCenter, direction, radius);
            float start = range.x;
            float end = range.y;
            float starDistance = PlaneDistance(origin, direction, _StarLayer.z);
            if (starDistance >= 0.0)
                end = min(end, starDistance);
            if (end <= start)
                return 0;

            float burstDistance = PlaneDistance(origin, direction, _BurstLayer.z);
            int count = clamp((int)_FogSteps, 1, 96);
            float stepSize = (end - start) / count;
            float stepDensity = stepSize / radius * _FogDensity;
            float3 burstCenter = (_BurstLayer.xzy - _MapSphere.xyz) / radius;
            float coreDepth = max(abs(_BurstLayer.z), 1.0);
            float riseScale = radius / coreDepth;
            NebulaField field = CaptureNebulaField(coreDepth);
            float scatterRadius = max(_BurstLayer.w * _BurstScatterReach / radius, 0.001);
            float inverseScatterRadiusSq = rcp(scatterRadius * scatterRadius);
            float depth = 0.0;
            float frontDepth = 0.0;
            float litScatter = 0.0;
            float burstScatter = 0.0;
            float transmission = 1.0;
            [loop] for (int i = 0; i < count; i++)
            {
                float sampleStart = start + i * stepSize;
                float3 local = (direction * (sampleStart + stepSize * 0.5) - toCenter) / radius;
                float3 fromBurst = local - burstCenter;
                float2 wisp = SampleNebula(local, fromBurst.y * riseScale, field);
                float sampleDepth = wisp.x * stepDensity;
                float stepTransmission = exp(-sampleDepth);
                float visibleScatter = transmission * (1.0 - stepTransmission);
                litScatter += visibleScatter * wisp.y;
                #if !defined(_LEGION_BURST_CROSS_PARTICLES)
                [branch] if (_MapTestVolumetricActive < 0.5)
                {
                    float distanceFactor = dot(fromBurst, fromBurst) * inverseScatterRadiusSq;
                    float proximity = saturate(1.0 - distanceFactor);
                    float3 haloOffset = float3(fromBurst.x - 0.24 * fromBurst.y, fromBurst.y, fromBurst.z)
                                      * float3(0.69, 0.48, 0.77);
                    float halo = saturate(1.0 - dot(haloOffset, haloOffset) * inverseScatterRadiusSq);
                    float illumination = proximity * proximity + _HaloStrength * halo * halo * lerp(0.19, 0.8, wisp.y);
                    if (_MapTestBurstPropagation.x > 0.0)
                    {
                        float3 fromCore = fromBurst * radius;
                        float distanceSquared = dot(fromCore, fromCore);
                        float nearCore = saturate(1.0 - distanceSquared * _MapTestDustLight.w * 2.4);
                        float spread = rcp(1.0 + 4.0 * distanceFactor);
                        float light = nearCore * nearCore * 1.8 + spread * lerp(0.44, 0.92, wisp.y);
                        float wave = MapTestBurstLightWave(sqrt(distanceSquared), coreDepth);
                        illumination = illumination * 0.5 + light * wave * _MapTestBurstPropagation.x;
                    }
                    burstScatter += visibleScatter * illumination;
                }
                #endif
                transmission *= stepTransmission;
                depth += sampleDepth;
                // 빅뱅 평면을 가로지르는 구간은 앞쪽 길이만 감쇠에 포함한다.
                frontDepth += sampleDepth * saturate((burstDistance - sampleStart) / stepSize);
            }
            return float4(depth, frontDepth, litScatter, burstScatter);
        }

        float StarTwinkle(float2 starUV)
        {
            // 두 무늬 모두 한 타일에 정수 주기가 들어가므로 가장자리의 별도 부드럽게 반짝인다.
            float2 tile = frac(starUV);
            float time = _SpaceTime * _TwinkleSpeed;
            float2 phases = TWO_PI * float2(dot(tile, float2(23.0, 17.0)), dot(tile, float2(-11.0, 31.0)));
            float2 waves = sin(phases + time * float2(1.53, -2.17));
            return 1.0 + _TwinkleStrength * smoothstep(0.0, 1.0, time) * dot(waves, float2(0.63, 0.37));
        }

        float3 DistantStarfield(float3 direction, bool maintainBrightness)
        {
            // 각 축에 수직인 면에 시선을 투영하고, 정면에 가까운 면의 비중을 높인다.
            float3 weights = direction * direction;
            weights *= weights;
            weights /= weights.x + weights.y + weights.z;
            // 시선이 거의 스치는 면은 가중치가 낮으므로 투영 분모를 제한한다.
            float3 planeDistance = max(abs(direction), 0.15);
            float3 sky = direction * 0.62;
            float2 uvX = sky.zy / planeDistance.x + float2(0.21, 0.43) * sign(direction.x);
            float2 uvY = sky.xz / planeDistance.y + float2(0.37, 0.59) * sign(direction.y);
            float2 uvZ = sky.xy / planeDistance.z + float2(0.73, 0.18) * sign(direction.z);
            float3 alongX = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, uvX).rgb;
            float3 alongY = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, uvY).rgb;
            float3 alongZ = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, uvZ).rgb;
            float3 stars = alongX * weights.x + alongY * weights.y + alongZ * weights.z;
            // 여러 방향의 별밭이 섞여도 가장 비중이 큰 면의 별점은 밝기를 유지한다.
            float dominantWeight = max(weights.x, max(weights.y, weights.z));
            stars /= maintainBrightness ? dominantWeight : 1.0;

            // 필터링을 거친 별 가운데 밝은 별의 중심을 더 또렷하게 보인다.
            float peak = max(stars.r, max(stars.g, stars.b));
            float contrast = lerp(0.70, 1.75, smoothstep(0.03, 0.32, peak));
            return stars * (contrast * StarTwinkle(sky.xz));
        }

        // 기존 별밭과 같은 월드 평면에서 밝은 점만 골라, 가장자리로 갈수록 드문 별무리를 만든다.
        float3 FarStarGroup(float2 starPosition)
        {
            if (_FarGroupIntensity <= 0.0)
                return 0;
            float2 local = (starPosition - _FarGroupBounds.xy) / max(_FarGroupBounds.zw, 1.0);
            local.y -= local.x * (0.20 + 0.16 * local.x);
            local.x *= lerp(0.82, 1.16, smoothstep(-1.0, 0.9, local.x));
            float mask = 1.0 - smoothstep(0.035, 1.0, dot(local, local));
            float2 uv = (starPosition - _MapSphere.xz) * (1.3 / max(_StarLayer.w, 1.0)) + float2(0.37, 0.61);
            // 별무리의 경계에서도 같은 밉을 고르도록 분기 전에 화면 미분을 계산한다.
            float2 uvDx = ddx(uv);
            float2 uvDy = ddy(uv);
            [branch] if (mask <= 0.0)
                return 0;
            float3 sampleColor = SAMPLE_TEXTURE2D_GRAD(_StarTex, sampler_StarTex, uv, uvDx, uvDy).rgb;
            float brightness = dot(sampleColor, float3(0.2126, 0.7152, 0.0722));
            float selected = brightness * smoothstep(0.004, 0.048, brightness);
            return _FarGroupTint.rgb * (_FarGroupIntensity * selected * mask * lerp(1.0, StarTwinkle(uv), 0.5));
        }

        float BurstPulse(float2 burstLocal)
        {
            float radius = length(burstLocal);
            if (_MapTestBurstPropagation.x > 0.0)
                return MapTestBurstLightWave(radius * _BurstLayer.w, abs(_BurstLayer.z));

            float time = _SpaceTime * _BurstPulseSpeed;
            float core = 1.0 - smoothstep(0.055, 0.27, radius);
            // 중심을 고정하고 가닥의 방향에 따라 빛이 도착하는 시점을 조금씩 달리한다.
            float2 heading = burstLocal * rsqrt(dot(burstLocal, burstLocal) + 0.012);
            float bend = heading.x * heading.y * 3.6 + dot(heading, float2(0.57, -0.83));
            float ribbons = 0.66 * sin(radius * 13.0 + bend - time * 1.75)
                          + 0.34 * sin(radius * 24.0 - bend * 1.8 - time * 2.45);
            float breath = 0.47 * sin(time * 1.36);
            return 1.0 + _BurstPulseStrength * smoothstep(0.0, 1.0, time) * lerp(ribbons, breath, core);
        }

        // 광선에서 작은 입체 먼지까지의 최단 거리로 밝기를 구한다. 두 번째 값은 밝기로 가중한 깊이다.
        float2 DustMote(float3 toMote, float3 direction, float radius, float brightness)
        {
            float distanceAlong = max(0.0, dot(toMote, direction));
            float3 miss = toMote - direction * distanceAlong;
            float slant = dot(miss, float3(0.8, 0.36, -0.48));
            float distanceSquared = dot(miss, miss) - 0.67 * slant * slant;
            float profile = saturate(1.0 - distanceSquared / (radius * radius));
            float light = brightness * profile * profile;
            return float2(light, light * distanceAlong);
        }

        float3 MidDepthDust(float3 origin, float3 direction, float burstDistance, float frontDepth)
        {
            if (_DustIntensity <= 0.0 || _MapSphere.w <= 0.0)
                return 0;
            float3 eye = (origin - _MapSphere.xyz) / _MapSphere.w;
            float drift = sin(_SpaceTime * _DriftSpeed * 0.23);
            float3 toGroup = float3(0.004 * drift, 0.24, -0.02 - 0.003 * drift) - eye;
            float groupDistance = max(0.0, dot(toGroup, direction));
            float3 separation = toGroup - direction * groupDistance;
            if (dot(separation, separation) > 0.10)
                return 0;

            // 두 묶음의 입자를 서로 다른 높이와 간격에 두어 카메라 이동 시 별밭과 분리되어 보인다.
            float size = max(_DustSize, 0.01);
            float2 dust = DustMote(toGroup + float3(-0.220, -0.011,  0.028), direction, 0.0072 * size, 0.92);
            dust += DustMote(toGroup + float3(-0.196,  0.004,  0.016), direction, 0.0048 * size, 0.73);
            dust += DustMote(toGroup + float3(-0.231, -0.026,  0.002), direction, 0.0039 * size, 0.68);
            dust += DustMote(toGroup + float3(-0.175,  0.020, -0.004), direction, 0.0032 * size, 0.48);
            dust += DustMote(toGroup + float3( 0.201,  0.042, -0.140), direction, 0.0061 * size, 0.80);
            dust += DustMote(toGroup + float3( 0.235,  0.018, -0.110), direction, 0.0041 * size, 0.60);
            if (dust.x <= 0.0)
                return 0;

            // 빅뱅 앞의 광학 깊이 중, 구에 진입해 먼지까지 지난 거리의 비율만큼 감쇠한다.
            float along = dot(-eye, direction);
            float3 closest = eye + direction * along;
            float entry = max(0.0, along - sqrt(saturate(1.0 - dot(closest, closest))));
            float fraction = saturate((dust.y / dust.x - entry) / max(0.001, burstDistance / _MapSphere.w - entry));
            return _DustTint.rgb * (_DustIntensity * dust.x * exp(-frontDepth * fraction));
        }

        float4 NearDustBurstLight()
        {
            #if defined(_LEGION_BURST_CROSS_PARTICLES)
            return float4(_BurstCrossLight.w, _BurstParticleSettings.w, _BurstAmbientRim, _BurstDustGain);
            #else
            return 0.0;
            #endif
        }

        float3 BurstCross(float3 eye, float3 ray)
        {
            float3 center = _BurstLayer.xzy + float3(_BurstImageOffset.x, 0.0, _BurstImageOffset.y);
            float3 forward = -UNITY_MATRIX_V[2].xyz;
            float distanceAlong = dot(center - eye, forward) / max(.001, dot(ray, forward));
            float3 onPlane = eye + ray * distanceAlong - center;
            float2 delta = float2(dot(onPlane, UNITY_MATRIX_V[0].xyz), dot(onPlane, UNITY_MATRIX_V[1].xyz));
            // 발광점과 같은 깊이에서 픽셀 단위로 폭을 정해, 기울어진 화면에서도 두 축의 두께를 유지한다.
            float2 pixels = abs(delta) / max(fwidth(delta), .00001);
            float displayScale = max(.4, _ScaledScreenParams.y / 940.0);
            float pulse = LegionBurstPulse(_SpaceTime, 0.0);
            // 전투 중에는 역광을 받은 원소가 주인공이 되도록 십자를 작고 어둡게 두고, 섬광 순간에만 키운다.
            float battle = _SpaceOpening.x < 0.0 ? 1.0 : smoothstep(8.5, 10.0, _SpaceOpening.x);
            float2 battleCross = lerp(1.0, lerp(saturate(_BurstBattleCross.xy), 1.0, pulse * pulse), battle);
            pixels /= displayScale * max(.01, _BurstCrossLight.z * battleCross.y);
            float gain = lerp(_BurstCrossLight.x, _BurstCrossLight.y, pulse) * battleCross.x;
            float armScale = lerp(21.0, 34.0, pulse);
            float2 arms = exp2(-pixels.xy / (armScale * float2(1.12, .92)))
                        * exp2(-pixels.yx * pixels.yx / .68);
            float radius = length(pixels);
            float core = exp2(-.38 * radius * radius) + .42 * exp2(-radius * .44);
            float halo = .23 * exp2(-radius / 6.5) + .035 * exp2(-radius / 24.0);
            float3 light = (core + .75 * (arms.x + arms.y)) * float3(.91, .96, 1.0)
                         + halo * float3(.14, .54, 1.0);
            return distanceAlong > 0.0 && _BurstCrossLight.z > 0.0
                ? light * (max(0.0, gain) * LegionBurstReveal(_SpaceOpening.x)) : 0.0;
        }

        float4 CompositeSpace(Varyings input) : SV_Target
        {
            float3 origin, direction;
            WorldRay(input.uv, origin, direction);
            float outsideDim = OutsideSpaceWorldDim(origin, direction);

            float4 fog = SAMPLE_TEXTURE2D_LOD(_MapTestFog, sampler_LinearClamp, input.uv, 0);

            float elapsed = _SpaceOpening.x;
            float3 stars;
            [branch] if (_DistantStars > 0.5)
            {
                bool battlefield = _MapTestSpaceWorldSize > 0.0 && (elapsed < 0.0 || elapsed >= 10.0);
                stars = DistantStarfield(direction, battlefield);
            }
            else
            {
                float starDistance = PlaneDistance(origin, direction, _StarLayer.z);
                float2 starPosition = origin.xz + max(0.0, starDistance) * direction.xz;
                float2 starUV = (starPosition - _MapSphere.xz - _StarLayer.xy) / max(_StarLayer.w, 0.001) + 0.5;
                stars = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, starUV).rgb * StarTwinkle(starUV);
                stars = (stars + FarStarGroup(starPosition)) * step(0.0, starDistance);
            }
            float3 eyeFromBurst = origin - _BurstLayer.xzy;
            [branch] if (elapsed >= 0.0)
                stars = stars * smoothstep(2.9, 5.95, elapsed) + OpeningNewStars(eyeFromBurst, direction, elapsed);
            float3 background = _SpaceColor.rgb + stars * _StarTint.rgb * _StarIntensity;

            float burstDistance = PlaneDistance(origin, direction, _BurstLayer.z);
            #if defined(_LEGION_BURST_CROSS_PARTICLES)
            float3 burst = BurstCross(origin, direction);
            #else
            float2 burstPosition = origin.xz + max(0.0, burstDistance) * direction.xz;
            float2 burstLocal = (burstPosition - _BurstLayer.xy - _BurstImageOffset.xy) / max(_BurstLayer.w, 0.001);
            float2 burstUV = burstLocal * 0.5 + 0.5;
            float3 burst = SAMPLE_TEXTURE2D(_BurstTex, sampler_BurstTex, burstUV).rgb;
            float borderFade = 1.0 - smoothstep(0.86, 1.0, max(abs(burstLocal.x), abs(burstLocal.y)));
            burst *= borderFade * _BurstIntensity * step(0.0, burstDistance) * BurstPulse(burstLocal) * _SpaceOpening.y;
            LegionCompositeBurstFlow(burst, background, eyeFromBurst, direction, burstLocal,
                max(length(ddx(burstLocal)), length(ddy(burstLocal))));
            #endif

            // 전장 배경의 노출 보정이 빅뱅 발광과 산란광을 낮추지 않도록 분리한다.
            float skyGain = LegionFieldSkyGain(elapsed);
            burst *= rcp(skyGain);
            float transmission = exp(-fog.x);
            float3 scatter = _FogShadow.rgb * (1.0 - transmission) + (_FogLight.rgb - _FogShadow.rgb) * fog.z;
            float3 midDust = MidDepthDust(origin, direction, burstDistance, fog.y);
            [branch] if (elapsed >= 0.0 && elapsed < 6.0)
            {
                float ambient = lerp(.015, 1.0, smoothstep(.7, 3.9, elapsed));
                scatter *= ambient;
                #if defined(_LEGION_BURST_CROSS_PARTICLES)
                midDust *= ambient;
                #else
                midDust = midDust * ambient + OpeningEjecta(eyeFromBurst, direction, elapsed);
                burst += OpeningSeed(eyeFromBurst, direction, elapsed);
                #endif
            }
            scatter += _BurstFogColor.rgb * (_BurstIntensity * _BurstScatter * fog.w * _MapTestBurstPropagation.w / skyGain);
            float3 space = background * transmission + burst * exp(-fog.y) + scatter;
            space = LegionCompositeFarSpace(space, origin, direction) + midDust;
            float2 travelDust = MapTestDustAlongRay(origin, direction, 1e6);
            space = MapTestDustPremultiplied(space, 1.0, travelDust);
            space *= skyGain;
            space = LegionCompositeNearDust(space, origin, direction, _MapTestSpaceWorldSize,
                elapsed, _NearDustStrength, _NearDustSpacing, _NearDustTint.rgb, _MapTestDustFlow,
                _BurstLayer.xzy, _SpaceTime, NearDustBurstLight());
            [branch] if (_OpeningNucleus.w > 0.0)
                space += OpeningNucleusAssembly(origin, direction);
            return float4(space * outsideDim, 1.0);
        }

        float4 CompositeDustGeometry(Varyings input) : SV_Target
        {
            float rawDepth = SAMPLE_TEXTURE2D_X_LOD(_MapTestDustDepth, sampler_PointClamp, input.uv, 0).r;
            #if UNITY_REVERSED_Z
            if (rawDepth <= 0.0)
                return 0.0;
            float clipDepth = rawDepth;
            #else
            if (rawDepth >= 1.0)
                return 0.0;
            float clipDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
            #endif
            float3 positionWS = ComputeWorldSpacePosition(input.uv, clipDepth, UNITY_MATRIX_I_VP);
            float2 dust = MapTestDustAtSurface(positionWS);
            return float4(MapTestDustScatter(dust), dust.x);
        }

        float VolumetricSceneDepth(float2 uv)
        {
            float2 depthUV = uv * _MapTestVolumetricDepthScale.xy + _MapTestVolumetricDepthScale.zw;
            float raw = SAMPLE_TEXTURE2D_X_LOD(_MapTestDustDepth, sampler_PointClamp, depthUV, 0).r;
            // 깊이 버퍼가 비어 있으면 별밭까지 볼 수 있는 픽셀입니다.
            #if UNITY_REVERSED_Z
            if (raw <= 0.0)
                return 0.0;
            #else
            if (raw >= 1.0)
                return 0.0;
            #endif
            return IsPerspectiveProjection() ? LinearEyeDepth(raw, _ZBufferParams) : LinearDepthToEyeDepth(raw);
        }

        float VolumetricLightTransmission(float3 burstCenter, float3 fromBurst, float lightDistance,
            float rise, NebulaField field)
        {
            // 시선에서 보이는 밀도와 같은 성운을 두 번 표본화해 광원 쪽에서 가려지는 빛을 근사합니다.
            float nearDensity = SampleNebula(burstCenter + fromBurst * 0.25, rise * 0.25, field).x;
            float farDensity = SampleNebula(burstCenter + fromBurst * 0.75, rise * 0.75, field).x;
            float opticalDepth = (nearDensity + farDensity) * (0.5 * lightDistance * _FogDensity);
            return exp(-opticalDepth * _VolumetricLightDustShadows);
        }

        float4 IntegrateVolumetricLighting(Varyings input) : SV_Target
        {
            float sceneDepth = VolumetricSceneDepth(input.uv);
            float radius = _MapSphere.w;
            if (radius <= 0.0 || _FogDensity <= 0.0)
                return float4(0.0, 0.0, 0.0, sceneDepth);

            float3 origin, direction;
            WorldRay(input.uv, origin, direction);
            float3 toCenter = _MapSphere.xyz - origin;
            float2 range = NebulaRayRange(toCenter, direction, radius);
            if (sceneDepth > 0.0)
            {
                float originDepth = -TransformWorldToView(origin).z;
                float forward = max(dot(direction, GetViewForwardDir()), 0.0001);
                range.y = min(range.y, (sceneDepth - originDepth) / forward);
            }
            else range.y = LegionLimitScatterToPlanet(origin, direction, range.y);
            if (range.y <= range.x)
                return float4(0.0, 0.0, 0.0, sceneDepth);

            float3 burstCenter = (_BurstLayer.xzy - _MapSphere.xyz) / radius;
            float coreDepth = max(abs(_BurstLayer.z), 1.0);
            float riseScale = radius / coreDepth;
            float scatterRadius = max(_BurstLayer.w * _BurstScatterReach / radius, 0.001);
            float inverseScatterRadiusSq = rcp(scatterRadius * scatterRadius);
            NebulaField field = CaptureNebulaField(coreDepth);
            int count = clamp((int)_VolumetricLightSteps, 12, 32);
            float stepSize = (range.y - range.x) / count;
            float stepDensity = stepSize / radius * _FogDensity;
            float g = clamp(_VolumetricLightAnisotropy, 0.0, 0.65);
            float scatter = 0.0;
            float transmission = 1.0;
            [loop] for (int i = 0; i < count; i++)
            {
                float distance = range.x + (i + 0.5) * stepSize;
                float3 local = (direction * distance - toCenter) / radius;
                float3 fromBurst = local - burstCenter;
                float rise = fromBurst.y * riseScale;
                float density = SampleNebula(local, rise, field).x;
                float nextTransmission = transmission * exp(-density * stepDensity);
                float visible = transmission - nextTransmission;
                transmission = nextTransmission;

                float lightDistanceSq = max(dot(fromBurst, fromBurst), 0.000001);
                float distanceFactor = lightDistanceSq * inverseScatterRadiusSq;
                if (visible > 0.00001 && distanceFactor < 4.0)
                {
                    float lightDistance = sqrt(lightDistanceSq);
                    float core = saturate(1.0 - lightDistanceSq * radius * radius * _MapTestDustLight.w * 2.4);
                    float edge = 1.0 - smoothstep(1.1, 4.0, distanceFactor);
                    float strength = (1.45 * core * core + rcp(1.0 + 4.0 * distanceFactor)) * edge;
                    // 빛과 카메라가 같은 방향에 가까울수록 산란광이 더 또렷하게 보입니다.
                    float angleCosine = dot(fromBurst, -direction) / lightDistance;
                    float phaseDenominator = 1.0 + g * g - 2.0 * g * angleCosine;
                    float phase = (1.0 - g * g) * rsqrt(phaseDenominator) / phaseDenominator;
                    float incoming = 1.0;
                    [branch] if (_VolumetricLightDustShadows > 0.0)
                        incoming = VolumetricLightTransmission(burstCenter, fromBurst, lightDistance, rise, field);
                    float wave = MapTestBurstLightWave(lightDistance * radius, coreDepth);
                    scatter += visible * strength * phase * incoming * wave;
                }
            }

            // 배경에 이미 합성된 가까운 먼지를 반영합니다. 불투명 표면의 먼지는 이후 패스에서 그립니다.
            float travelTransmission = sceneDepth == 0.0 ? 1.0 - MapTestDustAlongRay(origin, direction, range.y).x : 1.0;
            float3 light = scatter * travelTransmission * _BurstFogColor.rgb
                         * (_BurstIntensity * _BurstScatter * _VolumetricLightStrength * _MapTestBurstPropagation.w);
            return float4(light, sceneDepth);
        }

        float4 CompositeVolumetricLighting(Varyings input) : SV_Target
        {
            float depth = VolumetricSceneDepth(input.uv);
            [branch] if (depth == 0.0 && HasSpaceWorldBounds())
            {
                float3 origin, direction;
                WorldRay(input.uv, origin, direction);
                if (IsOutsideSpaceWorld(origin, direction))
                    return 0.0;
            }

            float2 texel = input.uv * _MapTestVolumetricSize.xy - 0.5;
            int2 first = int2(floor(texel));
            int2 last = int2(_MapTestVolumetricSize.xy) - 1;
            float2 fraction = frac(texel);
            float3 light = 0.0;
            float weights = 0.0;
            [unroll] for (int y = 0; y < 2; y++)
            {
                [unroll] for (int x = 0; x < 2; x++)
                {
                    float4 tap = LOAD_TEXTURE2D(_MapTestVolumetricLight, clamp(first + int2(x, y), int2(0, 0), last));
                    float bilinear = (x == 0 ? 1.0 - fraction.x : fraction.x)
                                   * (y == 0 ? 1.0 - fraction.y : fraction.y);
                    // 먼 배경의 산란이 가까운 물체 윤곽 안으로 번지지 않게 같은 깊이의 표본만 씁니다.
                    float delta = abs(tap.a - depth);
                    float depthWeight = depth == 0.0 ? (tap.a == 0.0 ? 1.0 : 0.0)
                        : (tap.a > 0.0 ? saturate(1.0 - delta / (0.35 + 0.025 * depth)) : 0.0);
                    float weight = bilinear * depthWeight;
                    light += tap.rgb * weight;
                    weights += weight;
                }
            }
            return float4(light / max(weights, 0.0001), 0.0);
        }
        ENDHLSL

        Pass
        {
            Name "IntegrateFog"
            HLSLPROGRAM
            #pragma shader_feature_local_fragment _LEGION_BURST_CROSS_PARTICLES
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment IntegrateFog
            ENDHLSL
        }
        Pass
        {
            Name "CompositeSpace"
            HLSLPROGRAM
            #pragma shader_feature_local_fragment _LEGION_BURST_CROSS_PARTICLES
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment CompositeSpace
            ENDHLSL
        }

        Pass
        {
            Name "TravelDustGeometry"
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment CompositeDustGeometry
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricLightingScatter"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment IntegrateVolumetricLighting
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricLightingComposite"
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment CompositeVolumetricLighting
            ENDHLSL
        }

        Pass
        {
            Name "LegionBurstParticles"
            Blend One One
            ColorMask RGB
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex BurstParticleVertex
            #pragma fragment BurstParticleFragment
            #include "LegionBurstParticleDraw.hlsl"
            ENDHLSL
        }
    }
}
