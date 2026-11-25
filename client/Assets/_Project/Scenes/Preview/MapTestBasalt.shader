Shader "ElementalLegion/Preview/MapTestBasalt"
{
    Properties
    {
        [NoScaleOffset] _HeightMap("지면 높이 (−4~5 m)", 2D) = "gray" {}
        [NoScaleOffset] _StrataMap("주름·화산재·잔열·균열 거리", 2D) = "black" {}
        [NoScaleOffset] _PlateMap("굳은 현무암 표면", 2D) = "gray" {}
        [NoScaleOffset] _FoldMap("파호이호이 용암 주름", 2D) = "gray" {}
        [NoScaleOffset] _FanCrust("부채꼴 용암류의 고유 암판 표면", 2D) = "gray" {}
        [NoScaleOffset] _FlowField("흐름 방향·열린 용암 바닥·지층", 2D) = "black" {}
        [NoScaleOffset] _FlowCrust("암판·주름·파단면·재 표면", 2D) = "gray" {}
        [NoScaleOffset] _MeltSurface("굳은 껍질 아래의 용암", 2D) = "gray" {}
        [NoScaleOffset] _RockMap("깨진 단면의 색", 2D) = "gray" {}
        [Normal][NoScaleOffset] _RockNormal("깨진 단면의 노멀", 2D) = "bump" {}
        [NoScaleOffset] _RockRoughness("깨진 단면의 거칠기", 2D) = "white" {}
        _PlateTint("현무암 색", Color) = (.435,.455,.49,1)
        _AshTint("화산재 색", Color) = (.47,.475,.485,1)
        _SurfaceMeters("암판 질감의 크기 (m)", Range(4,45)) = 26
        _FanMeters("지역 암판 사진의 크기 (m)", Range(20,60)) = 38
        _PhotoSaturation("암판 사진의 원래 색 비율", Range(0,1)) = .35
        _AmbientFill("환경 보조광 (시설과 같은 식)", Range(0,.5)) = .14
        _DetailStrength("돌결의 강도", Range(0,2)) = 1
        _EmissionStrength("균열 안쪽의 잔열", Range(0,3)) = 1
        _CloudStrength("구름 그림자의 농도", Range(0,.6)) = .13
        _FlowSpeed("열린 용암의 흐름 (m/s)", Range(0,2)) = .72
        [HideInInspector] _PreviewTimeSeconds("미리보기 시각 (초)", Float) = -1
        [ToggleUI] _GreyMode("무광 회색으로 지형 보기", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_HeightMap);     SAMPLER(sampler_HeightMap);
        TEXTURE2D(_StrataMap);     SAMPLER(sampler_StrataMap);
        TEXTURE2D(_PlateMap);      SAMPLER(sampler_PlateMap);
        TEXTURE2D(_FoldMap);       SAMPLER(sampler_FoldMap);
        TEXTURE2D(_FanCrust);      SAMPLER(sampler_FanCrust);
        TEXTURE2D(_FlowField);     SAMPLER(sampler_FlowField);
        TEXTURE2D(_FlowCrust);     SAMPLER(sampler_FlowCrust);
        TEXTURE2D(_MeltSurface);   SAMPLER(sampler_MeltSurface);
        TEXTURE2D(_RockMap);       SAMPLER(sampler_RockMap);
        TEXTURE2D(_RockNormal);    SAMPLER(sampler_RockNormal);
        TEXTURE2D(_RockRoughness); SAMPLER(sampler_RockRoughness);
        CBUFFER_START(UnityPerMaterial)
            float4 _HeightMap_TexelSize;
            half4 _PlateTint, _AshTint;
            float _SurfaceMeters, _FanMeters, _PhotoSaturation, _AmbientFill, _DetailStrength, _EmissionStrength, _CloudStrength, _GreyMode;
            float _FlowSpeed, _PreviewTimeSeconds;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 groundNormal : TEXCOORD1;
            half fog : TEXCOORD2;
        };

        float2 TerrainUV(float2 xz)
        {
            // 양 끝의 지형 정점이 각각 첫 픽셀과 마지막 픽셀의 중심에 있어야 한다.
            return (saturate(xz / 1680.0) * (_HeightMap_TexelSize.zw - 1) + .5) * _HeightMap_TexelSize.xy;
        }

        float HeightAt(float2 xz)
        {
            return SAMPLE_TEXTURE2D_LOD(_HeightMap, sampler_HeightMap, TerrainUV(xz), 0).r * 9.0 - 4.0;
        }

        float3 GroundPosition(Attributes input)
        {
            float3 world = TransformObjectToWorld(input.positionOS.xyz);
            world.y = HeightAt(world.xz);
            return world;
        }

        float3 GroundNormal(float2 p)
        {
            float2 lo = max(0, p - 1);
            float2 hi = min(1680, p + 1);
            float dx = (HeightAt(float2(hi.x, p.y)) - HeightAt(float2(lo.x, p.y))) / max(1, hi.x - lo.x);
            float dz = (HeightAt(float2(p.x, hi.y)) - HeightAt(float2(p.x, lo.y))) / max(1, hi.y - lo.y);
            return normalize(float3(-dx, 1, -dz));
        }

        Varyings GroundVert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output;
            output.positionWS = GroundPosition(input);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.groundNormal = GroundNormal(output.positionWS.xz);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        float2 HashPair(float2 cell)
        {
            float3 p = frac(cell.xyx * float3(.1031,.1030,.0973));
            p += dot(p, p.yzx + 33.33);
            return frac((p.xx + p.yz) * p.zy);
        }

        float Field(float2 p)
        {
            float2 i = floor(p), t = frac(p);
            t = t * t * (3 - 2 * t);
            return lerp(lerp(HashPair(i).x, HashPair(i + float2(1,0)).x, t.x),
                        lerp(HashPair(i + float2(0,1)).x, HashPair(i + 1).x, t.x), t.y);
        }

        // 삼각형 꼭짓점마다 사진의 안쪽에서 다른 부분을 골라 원본 이미지의 외곽선이 반복되지 않게 한다.
        float2 PatchUV(float2 grid, float2 corner)
        {
            float2 delta = grid - corner;
            return .5 + (HashPair(corner) - .5) * .25 + delta * .315;
        }

        half3 StoneSample(float2 uv, float2 uvDx, float2 uvDy, half fold)
        {
            half3 plate = SAMPLE_TEXTURE2D_GRAD(_PlateMap, sampler_PlateMap, uv, uvDx, uvDy).rgb;
            half3 rope = SAMPLE_TEXTURE2D_GRAD(_FoldMap, sampler_FoldMap, uv, uvDx, uvDy).rgb;
            // 주름 사진의 주황빛 잔열을 알베도로 남겨 굳어 가는 용암의 온기를 보존한다.
            return lerp(plate, rope, fold);
        }

        half3 StoneSurface(float2 grid, half fold)
        {
            float2 cell = floor(grid), f = frac(grid);
            float2 middle = f.x > f.y ? float2(1,0) : float2(0,1);
            float3 weights = float3(1 - max(f.x,f.y), abs(f.x-f.y), min(f.x,f.y));
            weights *= weights;
            weights /= dot(weights, float3(1,1,1));
            float2 dx = ddx(grid) * .315, dy = ddy(grid) * .315;
            return StoneSample(PatchUV(grid, cell), dx, dy, fold) * weights.x
                 + StoneSample(PatchUV(grid, cell + middle), dx, dy, fold) * weights.y
                 + StoneSample(PatchUV(grid, cell + 1), dx, dy, fold) * weights.z;
        }

        half3 FoldSurface(float2 anchor, float2 uv, float2 inside, float2 dx, float2 dy, float compression)
        {
            if (compression <= 0)
                return SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,inside+float2(.5,.5),dx,dy).rgb;

            // 압축 주름은 흐르는 쪽(+U)을 유지하고 옆축·채취 지점·확대율만 바꾼다.
            float2 center = .5 + .70*(HashPair(anchor+float2(41.2,87.8))-.5);
            float2 seed = HashPair(anchor+float2(23.6,17.3));
            float2 scale = lerp(float2(.82,.76),float2(1.23,1.29),seed);
            scale.y *= HashPair(anchor+59).x < .5 ? -1 : 1;
            float2 cut = center + uv*scale;
            // 옆축은 거울처럼 이어 붙이고, 가로축은 원화 안쪽 두 구간을 겹쳐 +U 방향을 보존한다.
            float u = .14 + .72*frac((cut.x-.14)/.72);
            float across = frac(cut.y*.5);
            float v = .018 + .964*(1-abs(across*2-1));
            scale.y *= across < .5 ? .964 : -.964;
            float2 shifted = .5 + .5*float2(u,v);
            half3 folded = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,shifted,dx*scale,dy*scale).rgb;
            if (u < .24)
            {
                half3 overlap = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,
                    shifted+float2(.36,0),dx*scale,dy*scale).rgb;
                folded = lerp(overlap,folded,smoothstep(.14,.24,u));
            }
            if (compression >= 1) return folded;
            half3 plain = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,inside+float2(.5,.5),dx,dy).rgb;
            return lerp(plain,folded,compression);
        }

        half3 RegionalRock(float2 grid, float2 anchor, float2 tangent, float4 weights, float compression)
        {
            float2 crossFlow = float2(-tangent.y,tangent.x);
            float2 offset = grid - anchor;
            float2 uv = float2(dot(offset,tangent),dot(offset,crossFlow)) * float2(.43,.54);
            // 정수 격자·사진 원점은 미분하지 않고 지역 접선의 곡률만 반영한다.
            float2 dx = .5 * float2(dot(ddx(grid),tangent) + dot(offset,ddx(tangent)),
                                    dot(ddx(grid),crossFlow) + dot(offset,ddx(crossFlow))) * float2(.43,.54);
            float2 dy = .5 * float2(dot(ddy(grid),tangent) + dot(offset,ddy(tangent)),
                                    dot(ddy(grid),crossFlow) + dot(offset,ddy(crossFlow))) * float2(.43,.54);
            float2 inside = clamp(.50 + .16 * (HashPair(anchor)-.5) + uv,.018,.982) * .5;
            half3 plates = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,inside+float2(0,.5),dx,dy).rgb;
            half3 folds  = FoldSurface(anchor,uv,inside,dx,dy,compression);
            half3 faces  = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,inside,dx,dy).rgb;
            half3 ash    = SAMPLE_TEXTURE2D_GRAD(_FlowCrust,sampler_FlowCrust,inside+float2(.5,0),dx,dy).rgb;
            return plates*weights.x + folds*(1.20*weights.y) + faces*(1.10*weights.z) + ash*(.91*weights.w);
        }

        half3 FanSurface(float2 p, float2 warp, float2 tangent, float4 weights, float compression, out float hero, out float polishedEdge)
        {
            // 출발 지점의 고유 암판은 월드의 북쪽과 이미지 위쪽을 맞춰 한 번만 놓는다.
            float2 heroUV = (p - float2(656,355.5)) / float2(110,73) + .5;
            float2 border = min(heroUV,1-heroUV);
            hero = smoothstep(0,.085,min(border.x,border.y));
            float2 grid = (p + warp * 2.8) / _FanMeters;
            half4 photo;
            photo.rgb = SAMPLE_TEXTURE2D(_FanCrust,sampler_FanCrust,saturate(heroUV)).rgb;
            photo.a = Luminance(SAMPLE_TEXTURE2D_LOD(_FanCrust,sampler_FanCrust,saturate(heroUV),4).rgb);
            if (hero < 1)
            {
                // 세 기준점 모두 같은 지층의 흐름을 따른다. 축소·회전한 사진이 곡면에서 뒤틀리지 않게 기준점만 옮긴다.
                float2 corner = floor(grid), f = frac(grid);
                float2 mid = f.x > f.y ? float2(1,0) : float2(0,1);
                float3 w = float3(1-max(f.x,f.y),abs(f.x-f.y),min(f.x,f.y));
                w *= w*w;
                w /= dot(w,float3(1,1,1));
                half3 regional = RegionalRock(grid,corner,tangent,weights,compression) * w.x
                               + RegionalRock(grid,corner+mid,tangent,weights,compression) * w.y
                               + RegionalRock(grid,corner+1,tangent,weights,compression) * w.z;
                half4 outer = half4(regional,lerp(.073,.092,weights.w));
                photo = lerp(outer,photo,hero);
            }
            float luminance = Luminance(photo.rgb);
            polishedEdge = smoothstep(.002,.036,luminance-photo.a);
            // 사진의 청회색을 덜어 내고 _PlateTint의 색이 지면 전체의 색을 정하게 한다.
            half3 photoColor = lerp(luminance.xxx, photo.rgb, _PhotoSaturation);
            return _PlateTint.rgb * (photoColor / .083) * pow(clamp(luminance / .083,.20,3.4),.30);
        }

        half4 MeltPatch(float2 p, float2 anchor, float2 tangent, float2 gradX, float2 gradY, float phase)
        {
            float2 local = p - anchor*7;
            float2 across = float2(-tangent.y,tangent.x);
            float2 meters = float2(dot(local,tangent),dot(local,across));
            float2 uv = .50 + (HashPair(anchor+31)-.5)*.22 + meters/float2(19,12);
            half3 fixedSkin = SAMPLE_TEXTURE2D_GRAD(_MeltSurface,sampler_MeltSurface,uv,gradX,gradY).rgb;
            // 원화의 가로축을 접선에 맞춰 속면만 밀고, 그 위의 조각은 같은 암상에 고정한다.
            float stepU = 3.0/19;
            float2 u0 = uv-float2((phase-.5)*stepU,0);
            float2 u1 = uv-float2((frac(phase+.5)-.5)*stepU,0);
            half3 first = SAMPLE_TEXTURE2D_GRAD(_MeltSurface,sampler_MeltSurface,u0,gradX,gradY).rgb;
            half3 other = SAMPLE_TEXTURE2D_GRAD(_MeltSurface,sampler_MeltSurface,u1,gradX,gradY).rgb;
            half3 liquid = lerp(first,other,smoothstep(.12,.88,abs(phase*2-1)));
            float cool = 1-smoothstep(.009,.057,fixedSkin.r-1.56*fixedSkin.g);
            float heat = max(0,liquid.r-1.37*liquid.g);
            float brightest = smoothstep(.14,.50,heat) * (1-.72*cool);
            return half4(heat*(1-.72*cool),brightest,cool,Luminance(fixedSkin));
        }

        half3 LavaFloor(float2 p, float2 tangent, float bed, float roughness, float time, float bankLight, out float crustReflectance)
        {
            float2 grid = p/7;
            float2 corner = floor(grid), f=frac(grid);
            float2 mid = f.x>f.y ? float2(1,0) : float2(0,1);
            float3 weights = float3(1-max(f.x,f.y),abs(f.x-f.y),min(f.x,f.y));
            weights *= weights;
            weights *= weights;
            weights /= dot(weights,float3(1,1,1));
            float2 across=float2(-tangent.y,tangent.x);
            float2 dx=float2(dot(ddx(p),tangent),dot(ddx(p),across))/float2(19,12);
            float2 dy=float2(dot(ddy(p),tangent),dot(ddy(p),across))/float2(19,12);
            float phase=frac(time*_FlowSpeed/3);
            half4 film=MeltPatch(p,corner,tangent,dx,dy,phase)*weights.x
                      +MeltPatch(p,corner+mid,tangent,dx,dy,phase)*weights.y
                      +MeltPatch(p,corner+1,tangent,dx,dy,phase)*weights.z;
            float inner=smoothstep(.10,.71,bed + (roughness-.50)*.10);
            float red=smoothstep(.008,.24,film.x);
            half3 melt=half3(.030,.002,.001)*(1-.75*film.z)
                     + half3(.40,.021,.003)*red + half3(1.65,.32,.025)*film.y;
            float bank=smoothstep(.04,.31,bed)*(1-smoothstep(.32,.73,bed));
            crustReflectance=film.z * clamp(film.w*5,.04,.46);
            return (melt*inner + half3(.11,.014,.002)*bank*(.20+.8*red)*(.37+.63*bankLight));
        }

        half4 ForwardFrag(Varyings input) : SV_Target
        {
            float2 p = input.positionWS.xz;
            half3 geom = normalize(input.groundNormal);
            Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            // 시설(Facility)과 같은 환경광 식을 써서 지면과 건물이 같은 빛을 받게 한다.
            half3 ambient = SampleSH(geom) + _AmbientFill * lerp(half3(.42,.52,.68), half3(.95,.92,.8), saturate(geom.y*.5+.5));
            half daylight = sun.distanceAttenuation * sun.shadowAttenuation;
            if (_GreyMode > .5)
            {
                half clay = .24 * Luminance(ambient + saturate(dot(geom, sun.direction)) * daylight * sun.color);
                return half4(clay,clay,clay,1);
            }

            float4 strata = SAMPLE_TEXTURE2D_LOD(_StrataMap, sampler_StrataMap, TerrainUV(p), 0);
            float4 geology = SAMPLE_TEXTURE2D_LOD(_FlowField,sampler_FlowField,TerrainUV(p),0);
            float2 localTangent = geology.rg*2-1;
            localTangent *= rsqrt(max(dot(localTangent,localTangent),1e-5));
            float time = _PreviewTimeSeconds < 0 ? _Time.y : _PreviewTimeSeconds;
            float coarse = Field(p * .038 + float2(2.1,19.8));
            float stoneBed = Field(p * .109 + float2(5.3,8.1));
            float fold = saturate(strata.r * (1.12 - strata.g * .3));
            float ash = smoothstep(.1,.96,strata.g);
            float compression = smoothstep(.62,.96,geology.a);
            float pileup = smoothstep(.45,.66,geology.a)*(1-smoothstep(.78,.99,geology.a));
            float faceMix = saturate(smoothstep(.10,.44,length(geom.xz)) * (.40+.75*pileup) + pileup * .26);
            float foldMix = saturate(fold*.49 + compression*.91);
            float ashMix = smoothstep(.09,.76,strata.g) * (1-.69*geology.b);
            float4 weights = float4((1-foldMix)*(1-faceMix),foldMix*(1-faceMix),faceMix,0)*(1-ashMix);
            weights.w = ashMix;
            float2 flow = float2(dot(p, float2(.82,-.572)), dot(p, float2(.572,.82)));
            float2 warp = float2(coarse, Field(p * .053 + 81)) - .5;
            float2 grid = (flow + warp * lerp(3.2,6.5,fold)) / max(1,_SurfaceMeters);
            grid.y = grid.y * lerp(1,1.72,fold) + grid.x * .24;
            half3 stone = StoneSurface(grid, fold);
            float stoneLuma = Luminance(stone);
            float stoneGrain = clamp(log2(max(.003,stoneLuma) / .027), -2.7, 3.1);
            float across = (strata.a - .5) * 12;
            float hero, polishedEdge;
            half3 photo = FanSurface(p,warp,localTangent,weights,smoothstep(.69,.83,geology.a),hero,polishedEdge);
            float pocket = smoothstep(.18,.65,Field(flow * float2(.49,.21) + 18.7));
            float burial = .58 * Field(p * .25 + 32) + .42 * stoneBed + .12 * ash + .14 * polishedEdge;
            float exposed = lerp(1-smoothstep(.40,.68,burial),1,hero);
            float activeCut = lerp(strata.b * strata.b * exposed,saturate(strata.b * 3.2),hero);
            float jagged = (stoneBed-.5) * .36 + (Field(p*.86)-.5) * .19;
            float signedCut = across + jagged * (1-hero);
            float distanceToCut = abs(signedCut);
            float breadth = lerp(.11 + .46 * activeCut,.92,hero);
            float opening = 1-smoothstep(.15*breadth,breadth,distanceToCut + hero*(stoneBed-.5)*.36);
            float rim = 1-smoothstep(.16*breadth,1.79*breadth,distanceToCut);
            float slopingFace = smoothstep(.055,.38,length(geom.xz));
            float broken = saturate(slopingFace * (.62 + stoneBed * .50)
                                 + rim * activeCut * .72) * (1 - .66 * ash);
            float2 rockUV = (flow + warp * 1.5) / 6.4;
            half3 rock = SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,rockUV).rgb;
            half2 chisel = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_RockNormal,rockUV)).xy;
            half rough = SAMPLE_TEXTURE2D(_RockRoughness,sampler_RockRoughness,rockUV).r;
            float2 faceTilt = chisel.x * float2(.82,-.572) + chisel.y * float2(.572,.82);
            float foldPhase = flow.y * 1.37 + warp.y * 7.3 + stoneBed * 1.9;
            float foldTilt = cos(foldPhase) * fold * (.055 + .14 * stoneBed);
            float2 ridgeSlope = lerp(float2(-localTangent.y,localTangent.x) * ((polishedEdge-.30)*foldMix*.19),
                                     float2(.572,.82) * foldTilt,hero);
            float2 tilt = (faceTilt * (.028 + broken * .49) + ridgeSlope)
                        * (1 - .80 * ash) * _DetailStrength;
            half3 normalWS = normalize(geom + float3(tilt.x,0,tilt.y) * geom.y);

            half3 basalt = _PlateTint.rgb * exp2(stoneGrain * lerp(.18,.28,fold));
            basalt *= lerp(half3(.90,.86,.84),half3(1.16,1.03,.92),coarse);
            half3 freshRock = _PlateTint.rgb * (.56 + rock / half3(.105,.080,.064)) * .82;
            half3 albedo = lerp(basalt, freshRock, broken * .83);
            albedo = lerp(albedo, _AshTint.rgb * (.83 + stoneBed * .27), ash * .84);
            float photoWeight = lerp(.83 - .18*ash,1,hero);
            albedo = lerp(albedo,photo,photoWeight * (.94 - .12*ash - .14*broken));
            float exposedStone = (1-hero)*(1-.65*ash);
            float relativeStone = Luminance(photo)/max(.014,Luminance(_PlateTint.rgb));
            float darkFace = (1-smoothstep(.31,.86,relativeStone))*(.46+.54*max(faceMix,foldMix));
            float facingSun = dot(geom.xz,sun.direction.xz);
            float underLip = slopingFace*smoothstep(.025,.39,-facingSun);
            albedo *= 1-exposedStone*(.31*darkFace+.12*underLip);
            float innerFace = smoothstep(-breadth,breadth,signedCut);
            float narrowShadow = opening * activeCut * lerp(.16 + .26*innerFace,.77,hero);
            float lip = rim * (1 - opening) * activeCut * innerFace;
            albedo *= (1 - narrowShadow) * (1 + .16 * lip);

            float2 drift = float2(-.91,.36) * time;
            float cover = .74 * Field((p + drift) * .020) + .26 * Field((p + drift) * .044 + 13);
            float cloud = 1 - _CloudStrength * smoothstep(.18,.78,cover);
            float ndl = saturate(dot(normalWS,sun.direction));
            half3 direct = sun.color * (daylight * cloud);
            float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float ndh = saturate(dot(normalWS, SafeNormalize(sun.direction + viewDir)));
            float spec = pow(ndh,lerp(18,46,fold)) * (.008 + .035 * fold + broken * .045 * (1-rough))
                       + pow(ndh,16) * polishedEdge * .065;
            float grazingLip = polishedEdge*exposedStone*(.12+.88*smoothstep(.02,.30,facingSun));
            half3 shade = albedo * (ambient * (1 - .45 * narrowShadow) + ndl * direct)
                        + direct * ndl * (spec * (1 - ash) * (1 - narrowShadow)
                                       + half3(.028,.022,.017)*grazingLip);

            // 잔열의 위치와 폭은 고정하고 균열을 따라 이동하는 열 덩어리의 밝기만 바꾼다.
            float emberExposure = lerp(strata.b * exposed,strata.b,hero);
            float width = (.018 + (.04 + .068 * pocket) * strata.b + .024 * stoneBed) * lerp(.26,1,lerp(emberExposure,1,hero));
            float aa = clamp(fwidth(across) * .55,.015,.35);
            float filament = abs(signedCut + (stoneBed-.5)*.13);
            float hotCore = 1 - smoothstep(max(0,width-aa),width+aa,filament);
            float heat = Field(float2(flow.x * .67 - time * .51, flow.y * .13));
            half3 ember = lerp(half3(.26,.020,.003),half3(1.48,.245,.029),heat * heat);
            float bed = geology.b * (1-hero);
            half3 fissure = emberExposure * hotCore * ember * (.19 + .81 * pocket);
            if (bed > .008)
            {
                float crustReflectance;
                half3 molten = LavaFloor(p,localTangent,bed,rough,time,ndl,crustReflectance);
                shade *= 1 - (.60-crustReflectance) * smoothstep(.08,.70,bed);
                fissure = max(fissure * (1-smoothstep(.09,.40,bed)),molten);
            }
            float homePocket = hero * smoothstep(.63,.91,strata.b) * smoothstep(.31,.82,pocket);
            if (homePocket > .008)
            {
                // 본진에서는 기존에 열이 드러난 암판 밑만 넓어지고, 빛은 맞은편 한쪽 단면에서 사라진다.
                float offsetCut = across + (stoneBed-.5)*.23;
                float homeWidth = .10 + .34 * homePocket;
                float homeBed = homePocket * (1-smoothstep(homeWidth*.22,homeWidth+aa,abs(offsetCut)));
                float wall = smoothstep(.04,homeWidth,offsetCut)
                           * (1-smoothstep(homeWidth,homeWidth+.37,offsetCut));
                half3 homeHeat=lerp(half3(.075,.004,.001),half3(.64,.064,.004),heat*heat);
                fissure = max(fissure,homeBed*homeHeat*(.65+.35*pocket));
                fissure += half3(.135,.023,.004) * homePocket * wall * (.48+.52*ndl);
            }
            shade += _EmissionStrength * fissure;
            return half4(MixFog(shade,input.fog),1);
        }
        ENDHLSL

        Pass
        {
            Name "GroundForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVert
            #pragma fragment ForwardFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            float4 DepthVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformWorldToHClip(GroundPosition(input));
            }
            half DepthFrag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 pos = GroundPosition(input);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirection = normalize(_LightPosition - pos);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(pos, GroundNormal(pos.xz), lightDirection)));
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            void NormalFrag(Varyings input, out half4 normalOut : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint layersOut : SV_Target1
                #endif
            )
            {
                float3 normalWS = normalize(input.groundNormal);
                #if defined(_GBUFFER_NORMALS_OCT)
                    normalOut = half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(normalWS) * .5 + .5)),0);
                #else
                    normalOut = half4(normalWS,0);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                    layersOut = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
