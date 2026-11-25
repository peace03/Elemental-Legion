#ifndef ELEMENTAL_LEGION_COSMIC_LIGHT_DARK_INCLUDED
#define ELEMENTAL_LEGION_COSMIC_LIGHT_DARK_INCLUDED

// 광선과 먼지에 쓸 고정 난수다. 시간은 좌표에만 적용해 매 프레임 무늬가 바뀌지 않게 한다.
float CosmicPrismHash(float2 cell)
{
    float3 h = frac(cell.xyx * float3(.1031, .11369, .13787));
    h += dot(h, h.yzx + 19.19);
    return frac((h.x + h.y) * h.z);
}

// 픽셀보다 가는 가우스 곡선은 폭을 넓힌 비율만큼 세기를 낮춰 광량을 보존한다.
float CosmicSoftLine(float offset, float width, float pixel)
{
    float filteredWidth = sqrt(width * width + .10 * pixel * pixel);
    float d = offset / filteredWidth;
    return width / filteredWidth * exp2(-d * d);
}

// 극좌표 경계에서 각도가 한 바퀴 뛰므로 각도 자체 대신 접선에 투영한 픽셀 폭을 쓴다.
float CosmicTurnPixel(float2 p, float radius)
{
    float2 tangent = float2(-p.y, p.x) / max(radius * radius, .00001);
    return (abs(dot(ddx(p), tangent)) + abs(dot(ddy(p), tangent))) * .159154943;
}

float3 CosmicPrismFan(float angle, float radius, float turnPixel, float radialPixel,
    float scallop, float sectors, float phase, float t, float seed)
{
    float warped = angle + .064 * sin(3.0 * angle + phase + .24 * sin(.34 * t))
        + .042 * sin(5.0 * angle - phase + .32 * sin(.27 * t + 1.7));
    float slice = (warped * .159154943 + phase) * sectors;
    float sector = floor(slice);
    float id = sector - sectors * floor(sector / sectors);
    float wave = CosmicPrismHash(float2(id + 5.0, seed + phase));
    float height = CosmicPrismHash(float2(id + 43.0, seed + phase));
    float glass = CosmicPrismHash(float2(id + 99.0, seed + phase));
    float drift = sin(.53 * t + 6.2831853 * wave);
    float offset = frac(slice) - .5 - .27 * (height - .5) - (.09 * drift + .13 * (glass - .5)) * radius;
    float width = lerp(.10, .38, wave) * (1.0 + .07 * drift * radius);
    float sectorPixel = max(turnPixel * sectors, .0001);
    float sectorFade = 1.0 - smoothstep(.38, .5, abs(frac(slice) - .5));
    sectorFade = lerp(sectorFade, .88, smoothstep(.12, .7, sectorPixel));
    float sideWidth = width * lerp(.56, 1.35, smoothstep(-.06, .06, offset * (glass * 2.0 - 1.0)));
    float sheet = CosmicSoftLine(offset, sideWidth, sectorPixel) * sectorFade;
    float fold = offset / width;
    // 프리즘 끝이 부채처럼 벌어지며 접힌다. 한쪽 끝이 더 길어져 각 광선의 외곽이 달라진다.
    float tip = scallop + .22 * (height - .5) + .051 * (abs(fold + glass - .5) - abs(fold - wave))
        + .016 * sin(3.4 * fold + height * 5.3) + .033 * drift;
    float endPixel = max(fwidth(tip - radius), radialPixel);
    float reach = 1.0 - smoothstep(tip - .075 - endPixel * .35, tip + .045 + endPixel * .35, radius);
    float brightEdge = CosmicSoftLine(radius - tip + .015, .021, endPixel);
    float innerFold = CosmicSoftLine(radius - tip + .124, .020, endPixel);
    float spine = CosmicSoftLine(offset + width * .37, width * .16, sectorPixel);
    float brushPhase = 6.2831853 * (slice * 6.0 + .35 * sin(fold * 2.7 + radius * 3.1));
    float brush = .84 + .16 * cos(brushPhase) * (1.0 - smoothstep(.035, .13, sectorPixel));
    // 얇은 빛줄기는 넓은 면 속에서 조금씩 갈라지며, 일부만 외곽까지 닿는다.
    float splinters = slice * 4.0 + .24 * sin(3.0 * fold + height * 4.7)
        + radius * (.54 * (wave - .5) + .15 * sin(4.0 * radius + .31 * t));
    float needle = CosmicSoftLine(frac(splinters + .5) - .5, .056, sectorPixel * 4.0);
    needle = lerp(needle, .119, smoothstep(.08, .28, sectorPixel));
    float needleReach = reach * (1.0 - smoothstep(tip - .23 - .08 * cos(fold * 5.0), tip + .02, radius));
    float scatter = .15 + .85 * exp2(-2.0 * radius);
    float caustic = (.14 + 1.28 * glass) * (.84 + .16 * sin(.94 * t + 13.6 * wave));
    float dispersion = sin(fold * 3.3 + 5.5 * height + .55 * drift + (tip - radius) * 9.0);
    float tint = saturate(.50 + .46 * dispersion + .24 * sin(angle + phase * 5.7));
    float3 spectrum = lerp(float3(.29, .59, 1.0), float3(1.0, .55, .22), tint);
    float3 glassColor = lerp(float3(.94, .96, 1.0), spectrum, .32 + .47 * saturate(radius));
    float beams = reach * scatter * (.84 * sheet * brush + 1.33 * spine);
    // 서로 이웃한 몇 다발만 한쪽 면을 넓게 비춰, 가는 줄과 넓은 백색 섬광을 함께 드러낸다.
    float facing = saturate(.23 + .64 * sin(3.0 * angle + phase) + .34 * cos(5.0 * angle - .12 * t));
    float facet = CosmicSoftLine(offset + width * (.48 - .64 * radius), width * (.20 + .67 * radius), sectorPixel);
    float flare = facing * facet * reach * smoothstep(.09, .32, radius) * (.16 + .96 * glass);
    float3 endColor = lerp(spectrum, float3(.89, .96, 1.0), .29 * wave);
    float glint = CosmicSoftLine(offset - .44 * width, .44 * width, sectorPixel) * brightEdge * glass * glass;
    float3 ends = sheet * ((.17 + .58 * wave) * brightEdge * endColor + .18 * innerFold * spectrum)
        + .90 * glint * float3(1.0, .95, .83);
    return (beams * glassColor + ends + flare * lerp(glassColor, float3(1.0, .99, .93), .45)
        + needle * needleReach * sheet * (.30 + 1.26 * height)
        * lerp(spectrum, float3(1.0, .96, .87), .61)) * caustic;
}

float4 CosmicLight(float2 p, float t, float seed, float4 action)
{
    float clock = t + seed * 17.0;
    p /= 1.0 + .075 * action.x + .04 * action.w - .035 * action.y;
    float radius = length(p);
    float angle = atan2(p.y, p.x + 1e-7) + seed * 6.2831853 + .041 * sin(clock * .4);
    float turnPixel = CosmicTurnPixel(p, radius);
    float radialPixel = max(fwidth(radius), .0001);
    float scallop = .62 + .099 * cos(3.0 * angle + .16 * clock)
        + .092 * sin(7.0 * angle + 1.3 * sin(2.0 * angle + .26 * clock))
        + .065 * sin(11.0 * angle - .35 * sin(.34 * clock))
        + .081 * (abs(sin(8.0 * angle + .5 * cos(3.0 * angle))) - .57);
    float3 rays = CosmicPrismFan(angle, radius, turnPixel, radialPixel, scallop, 12.0, .17, clock, seed * 73.0);
    rays += .64 * CosmicPrismFan(angle, radius, turnPixel, radialPixel, scallop, 17.0, .53, -clock * .81, seed * 73.0);
    float core = 3.45 * exp2(-radius * radius / (.0075 + .003 * action.x)) + .84 * exp2(-radius * 10.0);
    float halo = .12 * exp2(-radius * radius * 7.0);
    float3 color = rays + float3(1.0, .97, .91) * core + float3(.83, .88, 1.0) * halo;
    color *= 1.0 + .40 * action.x + .25 * action.y + .16 * action.z + .27 * action.w;
    return float4(color, saturate(max(color.r, max(color.g, color.b)) * 1.3));
}

// 각도 방향으로 길게 이어진 가닥은 원 둘레를 따라 천천히 흐른다.
float CosmicRimStrands(float turn, float count, float turnPixel, float seed)
{
    float cell = floor(turn * count);
    float id = cell - count * floor(cell / count);
    float n = CosmicPrismHash(float2(id + .7, seed));
    float offset = frac(turn * count) - lerp(.21, .79, n);
    float strand = CosmicSoftLine(offset, .082, turnPixel * count) * (.22 + 1.8 * n * n);
    return lerp(strand, .125, smoothstep(.28, .93, turnPixel * count));
}

// 점의 크기가 화면 한 픽셀보다 작아지면 점이 차지하는 평균 면적으로 수렴시킨다.
float CosmicHaloDust(float2 position, float2 pixel, float seed)
{
    float2 cell = floor(position);
    float2 center = .20 + .60 * float2(CosmicPrismHash(cell + seed), CosmicPrismHash(cell.yx + seed + 37.0));
    float2 d = frac(position) - center;
    float width = .123;
    float detail = CosmicSoftLine(d.x, width, pixel.x) * CosmicSoftLine(d.y, width, pixel.y);
    return lerp(detail, .069, smoothstep(.48, 1.25, max(pixel.x, pixel.y)));
}

float4 CosmicDarkMatter(float2 p, float t, float seed, float4 action)
{
    float clock = t + seed * 23.0;
    float radius = length(p);
    float d = radius - (.64 + .016 * action.x - .013 * action.y + .006 * action.w);
    float radialPixel = max(fwidth(radius), .0001);
    float turnPixel = CosmicTurnPixel(p, radius);
    float angle = atan2(p.y, p.x + 1e-7) + seed * 6.2831853;
    float driftAngle = angle - .15 * clock;
    float turn = driftAngle * .159154943;
    float brightSector = .49 + .23 * cos(driftAngle - .4) + .16 * sin(3.0 * driftAngle + 1.1)
        + .10 * cos(7.0 * driftAngle + .073 * clock);
    float activity = 1.0 + .33 * action.x + .17 * action.z + .23 * action.w;
    float outside = max(d, 0.0);
    float inside = max(-d, 0.0);
    float rim = CosmicSoftLine(d, .0057, radialPixel);
    float crest = CosmicSoftLine(d - .004, .017, radialPixel);
    float wind = .50 + .50 * sin(driftAngle + 1.4);
    float spread = (.068 + .090 * wind + .046 * brightSector) * activity;
    float plume = exp2(-outside / spread * 2.25 - inside * 35.0);
    float threads = CosmicRimStrands(turn + .005 * sin(4.0 * driftAngle), 227.0, turnPixel, 29.0 + seed);
    float streak = CosmicRimStrands(turn + .007 * sin(2.0 * driftAngle + .27 * clock), 59.0, turnPixel, 53.0 + seed);
    float burstDistance = outside / (.032 + .066 * wind) + inside / (.025 + .047 * brightSector);
    float shortBursts = (threads * .79 + streak * .42) * (.44 + 1.25 * brightSector)
        * exp2(-burstDistance * burstDistance);
    // 먼지는 고리와 따로 천천히 회전한다. 원판 안쪽으로는 빠르게 감쇠한다.
    float rotation = .071 * clock + seed * 3.0;
    float cosine = cos(rotation);
    float sine = sin(rotation);
    float2 dustPosition = float2(p.x * cosine - p.y * sine, p.x * sine + p.y * cosine);
    float2 dustPixel = fwidth(dustPosition);
    float dust = CosmicHaloDust(dustPosition * 83.0, dustPixel * 83.0, seed * 47.0);
    dust += .56 * CosmicHaloDust(dustPosition * 203.0, dustPixel * 203.0, seed * 47.0 + 9.0);
    float grain = plume * (dust * (1.75 + 1.75 * brightSector) + .026 + .045 * brightSector);
    float light = rim * (1.38 + .91 * brightSector) + crest * (.14 + .25 * brightSector)
        + (shortBursts + grain) * activity;
    float disc = 1.0 - smoothstep(-radialPixel * .5, radialPixel * .5, d);
    float3 color = float3(1.0, .976, .90) * light + float3(.0014, .0021, .0017) * disc;
    color += float3(.21, .24, .28) * action.y * rim;
    return float4(color, saturate(disc + light * 1.24));
}

#endif
