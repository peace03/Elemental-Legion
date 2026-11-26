Shader "ElementalLegion/ElementActionVfx"
{
    Properties
    {
        [PerRendererData] _ActionData ("Age, Style, Mode, Strength", Vector) = (0.3, 0, 1, 1)
        [PerRendererData] _ActionColor ("Element Tint", Color) = (1, 1, 1, 1)
        [PerRendererData] _ActionExtra ("Seed, Directionless, Turn or Stop", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "ElementAction"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "MapTestTravelDust.hlsl"

            UNITY_INSTANCING_BUFFER_START(ActionProps)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ActionData)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ActionColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ActionExtra)
            UNITY_INSTANCING_BUFFER_END(ActionProps)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 action : TEXCOORD1;
                nointerpolation float4 tintSeed : TEXCOORD2;
                nointerpolation float2 hints : TEXCOORD3;
                float2 travelDust : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.travelDust = MapTestDustAtSurface(world);
                output.uv = input.uv * 2.0 - 1.0;
                output.action = UNITY_ACCESS_INSTANCED_PROP(ActionProps, _ActionData);
                output.tintSeed.rgb = UNITY_ACCESS_INSTANCED_PROP(ActionProps, _ActionColor).rgb;
                float4 extra = UNITY_ACCESS_INSTANCED_PROP(ActionProps, _ActionExtra);
                output.tintSeed.w = extra.x;
                output.hints = extra.yz;
                return output;
            }

            // 경계에서 한 픽셀 정도만 부드럽게 이어 줘 먼 거리의 가는 선도 끊기지 않게 한다.
            float Coverage(float distanceToEdge, float feather)
            {
                float width = max(fwidth(distanceToEdge) * 0.65, feather);
                return 1.0 - smoothstep(-width, width, distanceToEdge);
            }

            float2 Rotate(float2 p, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return float2(c*p.x - s*p.y, s*p.x + c*p.y);
            }

            float Segment(float2 p, float2 a, float2 b)
            {
                float2 v = b - a;
                return length(p - a - v * saturate(dot(p-a, v) / max(dot(v,v), 0.0001)));
            }

            float Droplet(float2 p, float2 radius)
            {
                return (length(p / radius) - 1.0) * min(radius.x, radius.y);
            }

            // 한 모양 안에서 어두운 면, 본색, 좁은 반사광이 차례로 겹친다. 반환 색은 아직 알파를 곱하지 않았다.
            float4 Surface(float3 shade, float3 glint, float mask, float highlight)
            {
                return float4(lerp(shade, glint, saturate(highlight)), saturate(mask));
            }

            float4 Water(float2 p, float t, float3 tint)
            {
                // 꼬리가 가늘어지는 수막에서 한쪽 입술과 굽은 면만 빛을 받는다.
                float2 q = p-float2(0,0.08);
                q.x += 0.059*sin(9*q.y-3*t) + 0.035*sin(16*q.y+4*t);
                q.x *= 1.0+1.6*saturate(-q.y);
                float2 local = q/float2(0.255,0.39);
                float d = (length(local)-1.0)*0.255;
                float film = Coverage(d,0.014);
                float grazing = saturate(0.11 - local.x*0.61 + local.y*0.37);
                float rim = Coverage(abs(d+0.020)-0.015,0.007)*grazing;
                float curl = abs(q.x+0.105+q.y*0.21-2.0*q.y*q.y);
                float reflection = Coverage(curl-0.021,0.011)*(1-smoothstep(0.075,0.18,abs(q.y-0.12)));
                float2 a = p-float2(-0.235,-0.245-0.11*t);
                float2 b = p-float2(0.17,-0.37-0.13*t);
                float mist = min(Droplet(a,float2(0.056,0.071)),Droplet(b,float2(0.041,0.060)));
                float beads = Coverage(mist,0.010);
                float glints = Coverage(min(length(a-float2(-0.017,0.019))-0.021,
                                            length(b-float2(-0.009,0.019))-0.017),0.008);
                float shine = max(glints,film*max(rim,reflection));
                float depth = saturate(0.46+local.y*0.20-local.x*0.36);
                return Surface(tint*lerp(float3(0.20,0.39,0.69),float3(0.47,0.88,1.17),depth),
                    float3(1.03,1.71,1.90),max(film*(0.18+0.17*depth),max(shine,beads*0.62)),shine);
            }

            float4 Flame(float2 p, float t, float seed)
            {
                float h = saturate((p.y + 0.52) * 0.79);
                float sway = sin(8.0*h - 6.0*t + seed*6.28);
                float width = (0.31 - 0.28*h) * smoothstep(-0.65,-0.32,p.y);
                float root = abs(p.x - h*(0.24 + 0.13*sway)) - width;
                float fork = abs(p.x + h*(0.31 - 0.11*sway)) - width*0.73;
                float d = min(max(root,p.y-0.77), max(fork,p.y-0.49));
                d = max(d,-0.55-p.y);
                float ember = length(p - float2(-0.17-0.13*t,0.57+0.21*t))-0.048;
                float4 fire = Surface(float3(1.48,0.13,0.014),float3(2.6,1.65,0.28),
                    Coverage(min(d,ember),0.057), max(saturate(-d*7.5),Coverage(ember,0.021)));
                return fire;
            }

            float4 Wind(float2 p, float t, float3 tint)
            {
                float bend = 0.42 - p.x*p.x*1.16 + 0.08*sin(4*p.x+5*t);
                float span = saturate(1.0 - abs(p.x)*1.32);
                float outer = max(abs(p.y-bend)-0.081*span, abs(p.x)-0.75);
                float inner = max(abs(p.y-bend+0.25)-0.038*span, abs(p.x+0.12)-0.54);
                return Surface(tint*0.76,float3(1.31,1.40,1.17),Coverage(min(outer,inner),0.025),
                    saturate(0.70 - p.x)*Coverage(abs(p.y-bend)-0.036,0.015));
            }

            float4 Smoke(float2 p, float t, float seed)
            {
                float2 curl = p + 0.096*sin(p.yx*8 + float2(4*t+seed*6, -3*t));
                float d = min(length(curl-float2(-0.17,0.08))-0.30, length(curl-float2(0.15,-0.17))-0.27);
                d = min(d,length(curl-float2(0.08,0.31))-0.22);
                float cavity = length(curl-float2(0.027,-0.037))-0.12;
                d = max(d,-cavity);
                return Surface(float3(0.083,0.096,0.125),float3(0.59,0.66,0.75),
                    Coverage(d,0.115)*0.85, saturate(0.52+curl.y*0.95+curl.x*0.73+d*2.0));
            }

            float4 Ice(float2 p, float t, float3 tint, bool hit)
            {
                float2 q = float2(abs(p.x),p.y);
                float4 ice;
                if (hit)
                {
                    // 맞은 곳에서 시작한 금은 판을 따라 두 번 꺾이고, 끝으로 갈수록 어두워지고 가늘어진다.
                    float2 origin = float2(-0.045,-0.20);
                    float2 fork = float2(0.041,-0.041);
                    float2 bend = float2(-0.042,0.082);
                    float dist = length(p-origin);
                    float taper = saturate(1-dist/0.51);
                    float spine = min(Segment(p,origin,fork),min(Segment(p,fork,bend),
                                      Segment(p,bend,float2(0.022,0.26))));
                    float branch = min(Segment(p,fork,float2(0.13,0.009)),
                                       Segment(p,float2(0.13,0.009),float2(0.18,0.091)));
                    float splinter = Segment(p,bend,float2(-0.145,0.14));
                    float lineWidth = 0.003+0.012*taper;
                    float visibility = smoothstep(dist-0.09,dist+0.05,0.16+1.35*t);
                    float sharp = Coverage(spine-lineWidth,0.004);
                    float hairline = max(Coverage(branch-0.007,0.003)*0.58,Coverage(splinter-0.004,0.003)*0.39);
                    float chip = Coverage(length((p-origin)*float2(1.1,1.7))-0.025,0.006);
                    ice = Surface(tint*0.66,float3(1.05,1.49,1.83),visibility*max(chip,max(sharp,hairline))*(0.40+0.55*taper),
                        max(chip,sharp*(0.22+0.58*taper)));
                }
                else
                {
                    float axis = abs(q.x-(0.12 + (q.y+0.2)*0.22));
                    float d = max(axis+0.17*abs(q.y)-0.126, abs(q.y)-0.66);
                    ice = Surface(tint*0.64,float3(1.26,1.73,2.0),Coverage(d,0.018),
                        saturate(0.28+q.y+0.66*Coverage(axis-0.029,0.01)));
                }
                return ice;
            }

            float Rock(float2 p, float size)
            {
                return max(max(abs(p.x)*0.90+0.35*p.y,abs(p.y)*0.92-0.24*p.x),
                           abs(p.x*0.68-p.y*0.83)) - size;
            }

            float4 Earth(float2 p, float t, float3 tint)
            {
                float2 q = Rotate(p-float2(-0.10,0.10),0.28);
                float d = Rock(q,0.24);
                d = min(d,Rock(Rotate(p-float2(0.31,0.23+0.12*t),-0.6),0.123));
                d = min(d,Rock(p-float2(-0.30,-0.25-0.13*t),0.095));
                float dust = Coverage(Droplet(p-float2(-0.06,-0.18),float2(0.51,0.19)),0.11)*0.29;
                float face = saturate(0.30+q.y*2.6+step(0.07,q.y-q.x)*0.37);
                return Surface(tint*float3(0.35,0.26,0.21), tint*float3(1.33,1.12,0.96),
                    max(dust,Coverage(d,0.025)),face);
            }

            float4 Electricity(float2 p, float t, float seed, float3 tint)
            {
                // 분절 끝점을 고정해 공격자와 표적 사이에 빈틈이 생기지 않게 한다.
                float y = saturate(p.y*0.5+0.5);
                float lane = y*6.0;
                float i = floor(lane);
                float phase = seed*13.0+floor(t*5.0)*0.78;
                float x = lerp(sin(i*2.31+phase),sin((i+1.0)*2.31+phase),frac(lane))
                          * 0.36 * sin(y*3.141593);
                float d = abs(p.x-x);
                float branch = Segment(p,float2(-0.36,-0.40),float2(x+0.012,0.04));
                d = min(d,branch+0.026);
                return Surface(tint*1.03,float3(1.92,1.72,2.73),
                    max(Coverage(d-0.046,0.021),0.40*Coverage(d-0.11,0.070)), Coverage(d-0.034,0.012));
            }

            float4 LightRay(float2 p, float3 tint)
            {
                float d = abs(p.x);
                float star = abs(p.x)*0.62 + abs(p.y-0.21)*2.4;
                float core = max(Coverage(d-0.031,0.013), Coverage(star-0.15,0.025));
                return Surface(tint*1.15,float3(2.37,2.16,1.69),
                    max(core,0.53*Coverage(d-0.077,0.073)),core);
            }

            float4 Crystal(float2 p, float t, float3 tint)
            {
                float d = abs(p.x)*1.34 + abs(p.y-0.05)*0.65-0.36;
                float ridge = abs(p.x+0.11*p.y+0.048);
                float facet = step(-0.04,p.x+p.y*0.25)*0.38 + step(0.02,p.y-0.81*p.x)*0.23;
                float sweep = Coverage(abs(p.y+p.x*0.75-(1.48*t-0.57))-0.075,0.045);
                return Surface(tint*0.43,float3(1.47,1.12,2.04),Coverage(d,0.025),
                    saturate(facet+0.48*sweep+0.32*Coverage(ridge-0.022,0.012)));
            }

            float4 Decay(float2 p, float t, float seed, float3 tint)
            {
                float2 grid = (p+float2(seed,t*0.15))*8.0;
                float2 cell = floor(grid);
                float hash = frac(dot(frac(cell*float2(0.3183,0.3679)+seed),float2(31.73,73.19)));
                float2 grain = frac(grid)-0.5 + 0.25*float2(hash-0.5,frac(hash*17)-0.5);
                float cloud = length(p*float2(1.38,1.0));
                float d = length(grain)-(0.16+hash*0.26)*saturate(1.6-cloud*2.2);
                float alpha = Coverage(d,0.042)*smoothstep(0.18,0.35,hash)*(1.0-smoothstep(0.45,0.72,cloud));
                return Surface(tint*0.30,tint*1.44,alpha,hash*hash);
            }

            float4 DarkMatter(float2 p, float t, float3 tint)
            {
                float2 q = Rotate(p,0.25+0.21*sin(4*t));
                float d = Droplet(q,float2(0.28,0.47));
                float lip = Coverage(abs(d+0.015)-0.033,0.014);
                float fold = Coverage(abs(length((q+float2(0.11,0.05))*float2(1.1,0.79))-0.18)-0.025,0.02);
                return Surface(float3(0.021,0.012,0.041),tint*float3(1.65,1.24,2.16),
                    Coverage(d-0.018,0.035), max(lip,fold*0.67));
            }

            float4 Gravity(float2 p, float t, float3 tint, bool hit)
            {
                float radius = hit ? 0.32+0.23*sin(3.14159*t) : 0.54-0.31*t;
                float2 q = Rotate(p,-0.56);
                q.y *= 1.61;
                float d = abs(length(q)-radius);
                float2 orbit = Rotate(q,-4.5*t);
                float rock = min(length(orbit-float2(radius,0))-0.093,
                                 length(orbit-float2(-radius,0))-0.077);
                float arc = Coverage(d-0.033,0.021)*saturate(0.28+1.7*abs(orbit.x));
                return Surface(tint*0.49,tint*1.59,max(arc,Coverage(rock,0.017)),Coverage(rock,0.023));
            }

            float4 Fields(float2 p, float t, float3 tint)
            {
                float s = saturate((p.y+0.66)/1.32);
                float bow = sin(s*3.14159)*(0.39+0.052*sin(5*t));
                float d = max(abs(abs(p.x)-bow)-0.045,abs(p.y)-0.66);
                float echo = max(abs(abs(p.x)-bow*0.59)-0.022,abs(p.y)-0.54);
                float3 pole = lerp(float3(0.37,0.82,1.82),float3(1.32,0.47,0.88),smoothstep(-0.14,0.14,p.x));
                return Surface(tint*0.78,pole,max(Coverage(d,0.025),0.52*Coverage(echo,0.019)),
                    Coverage(d+0.014,0.016));
            }

            float4 Leaf(float2 p, float3 tint, bool folded)
            {
                if (folded)
                {
                    // 웅크린 잎의 가장자리와 옆잎맥만 잠깐 비쳐 줄기와 몸체가 계속 보인다.
                    p.y = (p.y+0.12)*1.83;
                    p.x = p.x*2.18 + 0.077*p.y*p.y;
                }
                float width = saturate(1.0-abs(p.y)*1.47);
                float d = abs(p.x-0.09*(1-width)) - 0.28*width*(1.35-0.35*width);
                d = max(d,abs(p.y)-0.68);
                float vein = Coverage(abs(p.x-0.042*p.y)-0.024,0.017);
                float glint = saturate(0.21+0.43*step(0,p.x)+0.54*vein);
                if (folded)
                {
                    float ribs = abs(frac((p.y-abs(p.x)*1.87)*4.0)-0.5);
                    float veinLight = Coverage(ribs-0.071,0.037)*saturate(width*1.8);
                    return Surface(tint*float3(0.27,0.44,0.24),tint*float3(1.19,1.47,0.76),
                        Coverage(d,0.019)*(0.32+0.30*vein+0.19*veinLight),0.14+0.49*vein+0.35*veinLight);
                }
                return Surface(tint*float3(0.44,0.65,0.31),tint*float3(1.61,1.73,0.92),
                    Coverage(d,0.025),glint);
            }

            float4 SeedPod(float2 p, float3 tint)
            {
                float2 q = Rotate(p,0.14);
                float d = Droplet(q,float2(0.19,0.35));
                float seam = Coverage(abs(q.x+0.074-0.58*q.y*q.y)-0.026,0.014);
                return Surface(tint*float3(0.61,0.51,0.18),float3(1.36,1.52,0.45),
                    Coverage(d,0.022),saturate(0.31+q.y*0.95+seam*0.63));
            }

            float4 ElementShape(int style, float2 p, float t, float seed, float3 tint, int mode)
            {
                switch (style)
                {
                    case 0: return Water(p,t,tint);
                    case 1: return Flame(p,t,seed);
                    case 2: return Wind(p,t,tint);
                    case 3: return Smoke(p,t,seed);
                    case 4: return Ice(p,t,tint,mode==4);
                    case 5: return Earth(p,t,tint);
                    case 6: return Electricity(p,t,seed,tint);
                    case 7: return LightRay(p,tint);
                    case 8: return Crystal(p,t,tint);
                    case 9: return Decay(p,t,seed,tint);
                    case 10: return DarkMatter(p,t,tint);
                    case 11: return Gravity(p,t,tint,mode==4);
                    case 12: return Fields(p,t,tint);
                    default: return mode>=1 && mode<=3 ? SeedPod(p,tint) : Leaf(p,tint,mode==4);
                }
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float t = saturate(input.action.x);
                int style = (int)round(input.action.y);
                int mode = (int)round(input.action.z);
                float strength = saturate(input.action.w);
                float seed = input.tintSeed.w;
                bool directionless = input.hints.x > 0.5;
                float3 tint = input.tintSeed.rgb;
                float2 p = input.uv;
                float4 layer;
                float fade = (1.0-smoothstep(0.52,1.0,t));
                if (mode == 6)
                {
                    // 방향이 공개된 충돌은 맞은 면에, 공격자가 가려진 충돌은 작은 원 전체에 표시한다.
                    float2 q = p-float2(0,-0.14);
                    float d = abs(length(q)-(0.32+0.41*t));
                    float arc = directionless ? 1.0 : smoothstep(0.12,0.35,q.y-0.43*abs(q.x));
                    float core = Coverage(d-0.032,0.018);
                    layer = Surface(float3(0.25,0.61,1.15),float3(1.14,1.80,2.22),
                        max(core,0.43*Coverage(d-0.098,0.038))*arc,core);
                }
                else if (mode == 5 && directionless)
                {
                    // 회복 주체가 보이지 않을 때는 확인된 회복만 중성색으로 표시한다.
                    float d = abs(length(p)-(0.24+0.35*t));
                    float core = Coverage(d-0.034,0.015);
                    layer = Surface(float3(0.32,0.78,0.62),float3(0.88,1.76,1.34),
                        max(core,0.33*Coverage(d-0.085,0.046)),core);
                }
                else
                {
                    if (mode == 0)
                    {
                        // 이동은 본체 뒤에 붙여 길게 흘리고, 자국의 반대쪽 끝부터 지운다.
                        if (input.hints.y > 1.5)
                        {
                            p.y += 0.24*t;
                            p.x /= 1.0+0.33*t;
                        }
                        else if (input.hints.y > 0.5)
                            p.x += (seed-0.5)*0.71*p.y*p.y;
                        p.y = -(p.y+0.44)/0.71;
                        p.x = p.x/0.78 + 0.11*sin(3*p.y+seed*6.28)*t;
                        fade *= 0.54;
                    }
                    else if (mode == 1)
                    {
                        if (directionless)
                        {
                            // 표적 방향이 관측되지 않은 발원은 중심의 사방에 대칭으로 작게 맺힌다.
                            p = abs(p)*1.60-float2(0.065,0.09);
                        }
                        else
                        {
                            p.y = (p.y-0.33-0.15*t)/(0.64+0.15*t);
                            p.x /= 0.84;
                        }
                    }
                    else if (mode == 3 || mode == 4)
                    {
                        // 착탄은 접점에서 넓어지고, 피격 파편은 충격 방향을 따라 국소적으로 흩어진다.
                        float spread = mode==3 ? 0.62+0.60*t : 0.62+0.37*sin(t*3.14159);
                        p /= spread;
                        if (mode == 4 && directionless)
                        {
                            // 피격 원소의 재질만 남긴다. 좌우와 앞뒤를 대칭으로 만들어 공격 방향을 암시하지 않는다.
                            p = abs(p)-float2(0.16,0.17);
                        }
                        else
                            p.y -= mode==3 ? 0.09 : (0.18+0.22*t);
                        p = Rotate(p,(seed-0.5)*0.64);
                        if (style==0 && mode==3)
                        {
                            // 맞은 자리에서 낮은 물보라 두 갈래가 벌어지고 끝에 방울이 매달린다.
                            p.x = abs(p.x)-(0.13+0.29*t);
                            p = Rotate(p,0.79+0.35*t)*float2(1.56,1.04);
                        }
                        else if (style==1 && mode==4)
                        {
                            p.x = abs(p.x)-0.14-0.17*sin(t*3.14159);
                            p = Rotate(p,0.42)*float2(2.0,1.0);
                        }
                        else if (style==3 && mode==4)
                            p *= float2(0.79,1.24);
                    }
                    else if (mode == 5 && style == 13)
                    {
                        // 두 잎이 같은 줄기에서 벌어진다. 일반 공격에서는 한 알의 씨앗만 보인다.
                        p.x = abs(p.x);
                        p = Rotate(p-float2(0.19+0.09*t,0.10),0.51+0.41*t);
                        p.x *= 1.37;
                    }
                    else if (mode == 5 && style == 10)
                    {
                        p = (p-float2(0,0.21*(1-t)))/(1.0-0.51*t);
                    }
                    layer = ElementShape(style,p,t,seed,tint,mode);
                    if (style==6 || style==7)
                    {
                        // 구간형 전류와 광선의 양 끝은 C#이 정한 두 좌표와 일치한다.
                        float endFade = mode==2 ? 0.035 : 0.24;
                        layer.a *= 1.0-smoothstep(1.0-endFade,1.0,abs(p.y));
                    }
                }

                float border = 1.0-smoothstep(0.95,1.0,max(abs(input.uv.x),abs(input.uv.y)));
                float alpha = saturate(layer.a*strength*fade*border);
                return float4(MapTestDustPremultiplied(layer.rgb * alpha, alpha, input.travelDust), alpha);
            }
            ENDHLSL
        }
    }
}
