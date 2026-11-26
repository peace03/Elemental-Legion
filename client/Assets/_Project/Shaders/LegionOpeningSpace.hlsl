#ifndef ELEMENTAL_LEGION_OPENING_SPACE_INCLUDED
#define ELEMENTAL_LEGION_OPENING_SPACE_INCLUDED

// 광선이 팽창하는 먼지층을 통과하는 앞뒤 지점에서 같은 입체 무늬를 읽는다.
// 시점이 층 안에 들어가면 이미 지나친 앞쪽 먼지는 화면에서 빠진다.
float OpeningShellFilaments(float3 pointOnShell, float layer)
{
    float3 radial = normalize(pointOnShell);
    float3 field = radial * (.86 + .4 * layer) + float3(.17, .43, .29);
    float grain = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, field, 0).r;
    float thread = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, field * 3.9 + grain * .22, 0).r;
    // 월드 축에 고정한 여러 가닥 사이로 빈 공간을 남겨 뒷면과 원점이 함께 보이게 한다.
    float2 transverse = float2(radial.x, dot(radial.yz, float2(.456, .890)));
    float heading = atan2(transverse.y, transverse.x + 0.00001);
    float streak = cos(5.0 * heading + layer * 2.1 + (grain - .5) * 3.4);
    float gaps = smoothstep(-.08, .84, streak) * smoothstep(.03, .32, length(transverse));
    float clump = smoothstep(.33, .67, grain + (thread - .5) * .34);
    return gaps * clump * (.20 + .80 * smoothstep(.33, .67, thread));
}

float OpeningDustShell(float3 eye, float3 direction, float radius, float layer)
{
    float along = -dot(eye, direction);
    float3 tangent = eye + direction * along;
    float relativeMissSq = dot(tangent, tangent) / (radius * radius);
    if (relativeMissSq >= 1.0) return 0.0;

    float chord = radius * sqrt(1.0 - relativeMissSq);
    float back = along + chord;
    if (back <= 0.0) return 0.0;
    float dust = .49 * OpeningShellFilaments(tangent + direction * chord, layer);
    float front = along - chord;
    if (front > 0.0)
        dust += OpeningShellFilaments(tangent - direction * chord, layer) * smoothstep(0.0, 55.0, front);
    float rim = .33 + .95 * smoothstep(.19, .73, relativeMissSq);
    return dust * rim * (1.0 - smoothstep(.81, 1.0, relativeMissSq));
}

float3 OpeningDustHash(float2 cell)
{
    float3 seed = frac(cell.xyx * float3(.1031, .1030, .0973));
    seed += dot(seed, seed.yxz + 33.33);
    return frac((seed.xxy + seed.yzz) * seed.zyx);
}

// 각 먼지 입자는 원점에서 바깥으로 움직인다. 방향마다 속도를 달리해 퍼지는 테두리가 고리로 보이지 않게 한다.
float OpeningDustGrainLayer(float radius, float heading, float footprint, float age,
                            float sectors, float spacing, float speed, float layer, bool foreground)
{
    float angleCell = heading * sectors + layer;
    float sector = floor(angleCell);
    sector -= sectors * floor(sector / sectors);
    float3 lane = OpeningDustHash(float2(sector + 13.0, layer * 21.3));
    float velocity = speed * lerp(.62, 1.48, lane.x);
    float sweptRadius = radius - age * velocity;
    float row = floor(sweptRadius / spacing);
    float3 grain = OpeningDustHash(float2(row + layer * 31.8, sector + 7.0));
    float launchOffset = (row + lerp(.23, .77, grain.x)) * spacing;
    float emission = smoothstep(-1.24, -.74, launchOffset) * (1.0 - smoothstep(.05, .31, launchOffset));

    float arc = radius * TWO_PI / sectors;
    float across = (frac(angleCell) - lerp(.24, .76, grain.y)) * arc;
    float along = sweptRadius - launchOffset;
    float width = lerp(.0011, .0048, lane.z * lane.z) * sqrt(radius + .25);
    float trail = width * (1.3 + velocity * lerp(3.0, 8.0, grain.z));
    if (foreground)
    {
        width *= lerp(1.16, 1.9, grain.z);
        trail *= lerp(1.18, 1.85, lane.x);
        emission *= smoothstep(.46, .86, grain.z);
    }

    // 한 픽셀보다 가는 입자는 범위를 넓히고 밝기를 낮춰 이동할 때 끊겨 보이는 현상을 줄인다.
    float halfWidth = max(.0001, min(arc * .23, max(width, footprint)));
    float halfLength = min(spacing * .22, max(trail, footprint)) * lerp(1.0, .66, step(0.0, along));
    float2 shape = float2(across / halfWidth, along / halfLength);
    float profile = saturate(1.0 - dot(shape, shape));
    float highlight = .20 + 1.45 * grain.z * grain.z * grain.z;
    return profile * profile * emission * highlight * min(1.0, width / halfWidth);
}

float3 OpeningDustGrains(float3 eye, float3 direction, float age)
{
    // 공통 카메라가 바라보는 원점의 평면에 각 광선을 투영한다.
    const float3 axis = float3(0.0, .890, -.456);
    float distance = -dot(eye, axis) / min(-.001, dot(direction, axis));
    float3 hit = (eye + direction * distance) / _BurstLayer.w;
    float2 offset = float2(hit.x, dot(hit.yz, float2(.456, .890)));
    float footprint = max(length(ddx(offset)), length(ddy(offset))) * .67;
    float radius = length(offset);
    float heading = atan2(offset.y, offset.x + .000001) / TWO_PI;
    float2 radial = offset / max(radius, .001);
    float clumps = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, float3(radial * .37 + .49, .53 - radius * .15), 0).r;
    float gaps = lerp(.19, 1.0, smoothstep(.39, .68, clumps));
    float distant = OpeningDustGrainLayer(radius, heading, footprint, age, 416.0, .062, 1.65, 1.0, false);
    float middle = OpeningDustGrainLayer(radius, heading, footprint, age, 244.0, .118, 2.45, 2.0, false);
    float near = OpeningDustGrainLayer(radius, heading, footprint, age, 88.0, .31, 3.65, 3.0, true);
    float light = smoothstep(.12, .36, radius) * lerp(.54, 1.0, exp2(-radius * .80));
    return (float3(.65, .79, .98) * (.66 * distant) + float3(.78, .87, 1.0) * (.84 * middle)
          + float3(.59, .78, 1.0) * (1.45 * near)) * (light * gaps);
}

float3 OpeningEjecta(float3 eye, float3 direction, float seconds)
{
    float age = seconds - .7;
    if (age <= 0.0 || seconds >= 5.75 || _SpaceOpening.z <= 0.0) return 0.0;
    float radius = _BurstLayer.w * (0.02 + 2.38 * log2(1.0 + age * .66));
    float envelope = smoothstep(0.0, .15, age) * (1.0 - smoothstep(1.15, 3.88, age));
    float outer = OpeningDustShell(eye, direction, radius, .34);
    float inner = OpeningDustShell(eye, direction, radius * .35, 1.19);
    float3 dust = float3(.065, .30, .68) * outer + float3(.28, .55, .82) * (.94 * inner);

    // 섬광이 지난 뒤 입자가 드러나고, 첫 별 구름이 보이는 2.38초까지 잔가루가 기존 먼지층에 섞인다.
    float grainBlend = smoothstep(.81, 1.05, seconds) * (1.0 - smoothstep(1.92, 2.38, seconds));
    [branch] if (grainBlend > 0.0)
        dust = dust * (1.0 - .68 * grainBlend) + OpeningDustGrains(eye, direction, age) * grainBlend;

    return dust * (_SpaceOpening.z * envelope);
}

// 별과 원시핵에 같은 두 가닥의 회오리를 쓴다. 응집할 때 회전시키는 두 항의 방향을 맞춘다.
float OpeningSwirlDust(float3 p, float spin, float seed)
{
    float profile = saturate(1.0 - dot(p, p));
    float swirl = dot(p, p) * 2.2 - spin * 2.9;
    float s, c;
    sincos(swirl, s, c);
    p.xz = float2(c * p.x - s * p.z, s * p.x + c * p.z);
    float grain = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, p * .78 + seed, 0).r;
    float detail = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, p * 3.2 + grain, 0).r;
    float angle = atan2(p.y * .456 + p.z * .890, p.x + .00001);
    float arms = .26 + .74 * smoothstep(-.35, .82, cos(2.0 * angle + 6.2 * length(p) + 3.2 * spin + grain));
    return profile * arms * (.18 + .82 * smoothstep(.25, .72, grain + .46 * (detail - .5)));
}

// 세 별은 공통 카메라가 물러나는 축 뒤쪽의 서로 다른 월드 위치에서 태어나 그대로 남는다.
float3 OpeningStarNursery(float3 eye, float3 direction, float3 center, float radius,
                          float delay, float3 tint, float seconds)
{
    float3 relative = eye - center;
    float along = -dot(relative, direction);
    if (along <= 0.0) return 0.0;
    float3 local = relative + along * direction;
    float distanceSq = dot(local, local);
    float age = seconds - delay;
    float birth = smoothstep(0.0, 2.65, age);
    float cloudRadius = radius * _SpaceOpening.w * lerp(1.0, .09, birth * birth);
    float starRadius = radius * .026;
    if (distanceSq > max(cloudRadius * cloudRadius, 14.0 * starRadius * starRadius)) return 0.0;

    float coreDistance = distanceSq / (starRadius * starRadius);
    float star = exp2(-coreDistance * 1.8) * 2.6 + exp2(-coreDistance * .37) * .32;
    float3 light = tint * (star * smoothstep(.20, .98, birth));
    if (age <= 0.0 || birth >= 1.0) return light;

    float dust = OpeningSwirlDust(local / cloudRadius, birth, delay);
    return light + tint * (dust * smoothstep(0.0, .43, age) * (1.0 - smoothstep(.74, 1.0, birth))
                         * (.70 + .72 * birth) * _SpaceOpening.z);
}

float3 OpeningNewStars(float3 eye, float3 direction, float seconds)
{
    if (seconds <= 2.38) return 0.0;
    // 거리는 빅뱅 텍스처의 반경 단위다. 깊이가 달라 카메라 이동 시 별 사이에도 시차가 생긴다.
    eye /= _BurstLayer.w;
    return OpeningStarNursery(eye, direction, float3(-1.32, -1.23, 1.29), .41, 2.38,
               float3(.57, .81, 1.0), seconds)
         + OpeningStarNursery(eye, direction, float3(.93, -1.56, 1.75), .32, 2.86,
               float3(.96, .82, .66), seconds)
         + OpeningStarNursery(eye, direction, float3(.48, -1.56, .03), .36, 3.35,
               float3(.67, .77, 1.0), seconds);
}

float3 OpeningNucleusAssembly(float3 eye, float3 direction)
{
    float3 relative = eye - _OpeningNucleus.xyz;
    float along = -dot(relative, direction);
    if (along <= 0.0) return 0.0;

    float3 local = (relative + along * direction) / _OpeningNucleus.w;
    float distanceSq = dot(local, local);
    float progress = _OpeningNucleusVortex.x;
    float radius = lerp(1.0, .024, progress * progress);
    float dust = 0.0;
    [branch] if (progress < 1.0 && distanceSq < radius * radius)
    {
        float cloud = OpeningSwirlDust(local / radius, progress * _OpeningNucleusVortex.y, 3.35);
        dust = (.82 + .80 * progress) * cloud * smoothstep(0.0, .11, progress)
             * (1.0 - smoothstep(.96, 1.0, progress));
    }

    // 먼지가 한 점에 모인 뒤 섬광이 밝아질 때까지 그 자리에서 작은 빛을 유지한다.
    float seed = smoothstep(.76, .98, progress) * (1.0 - smoothstep(.015, .10, _OpeningNucleusVortex.w));
    float seedLight = seed * (1.28 * exp2(-distanceSq * 9400.0) + .14 * exp2(-distanceSq * 1200.0));
    float flash = _OpeningNucleusVortex.z * (exp2(-distanceSq * 244.0) + .23 * exp2(-distanceSq * 23.0));
    return float3(.36, .65, 1.0) * dust + float3(.72, .90, 1.0) * seedLight + flash;
}

float3 OpeningSeed(float3 eye, float3 direction, float seconds)
{
    if (seconds >= 1.62) return 0.0;
    float along = -dot(eye, direction);
    if (along <= 0.0) return 0.0;
    float3 miss = eye + direction * along;
    float radius = length(miss) / _BurstLayer.w;
    float gather = smoothstep(0.0, .7, seconds);
    float flash = smoothstep(.7, .81, seconds) * exp2(-max(0.0, seconds - .81) * 8.5);
    float core = exp2(-radius * radius / lerp(.00004, .00028, gather));
    float halo = exp2(-radius * 45.0);
    return float3(.78, .91, 1.0) * ((.6 + gather) * (core * 1.25 + halo * .25) * (1.0 - flash)
        + flash * _SpaceOpening.y * exp2(-radius * radius * 16.0))
        * (1.0 - smoothstep(.81, 1.62, seconds));
}

#endif
