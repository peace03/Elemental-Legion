Shader "Elemental Legion/UI/Solar Flare"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        [NoScaleOffset] _FilamentTex ("빛줄기 질감", 2D) = "white" {}
        [NoScaleOffset] _CurlTex ("모서리에서 말리는 빛줄기", 2D) = "black" {}
        _GlowColor ("빛 색상", Color) = (0.015, 0.96, 0.86, 1)
        _FillColor ("창 바탕 색상", Color) = (0.009, 0.072, 0.082, 0.997)
        _Brightness ("빛 밝기", Float) = 1
        _BranchStrength ("모서리 잔가지 세기", Float) = 1
        _SpreadWidth ("빛이 퍼지는 폭 (UI 단위)", Float) = 32
        [HideInInspector] _HaloStrength ("가닥 주변의 번짐 세기", Float) = 1

        [HideInInspector] _Layer ("Layer", Float) = 0
        [HideInInspector] _Perimeter ("Perimeter", Float) = 1
        [HideInInspector] _StartDistance ("Start Distance", Float) = 0
        [HideInInspector] _FlowHead ("Flow Head", Float) = 0
        [HideInInspector] _Reveal ("Reveal", Float) = 1
        [HideInInspector] _FillOrigin ("Fill Origin", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FillRadius ("Fill Radius", Float) = 4096
        [HideInInspector] _FillFeather ("Fill Feather", Float) = 48
        [HideInInspector] _Opening ("Opening", Float) = 0
        [HideInInspector] _Motion ("Motion", Float) = 0
        [HideInInspector] _Elapsed ("Elapsed", Float) = 0
        [HideInInspector] _RectSize ("Quad Size", Vector) = (1, 1, 0, 0)
        [HideInInspector] _Origin ("Burst Origin", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Destination ("Connection End", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Burst ("Burst", Float) = 0
        [HideInInspector] _Anchor ("Burst Anchor", Float) = 0
        [HideInInspector] _Connect ("Connection Progress", Float) = 0
        [HideInInspector] _BendSign ("Connection Bend Sign", Float) = 1

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 strip : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 strip : TEXCOORD1;
                float4 mask : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _FilamentTex, _CurlTex;
            half4 _GlowColor, _FillColor;
            float _Layer, _Perimeter, _StartDistance, _FlowHead, _Reveal, _Opening, _Motion, _Elapsed;
            float _Brightness, _BranchStrength, _SpreadWidth, _HaloStrength, _Burst, _Anchor, _Connect, _BendSign, _FillRadius, _FillFeather;
            float4 _RectSize, _Origin, _Destination, _ClipRect;
            float4 _FillOrigin;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;
            static const float Tau = 6.2831853;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    output.color.rgb = UIGammaToLinear(output.color.rgb);
                output.uv = input.uv;
                output.strip = input.strip;
                float2 pixelSize = output.position.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = float4(input.position.xy * 2 - rect.xy - rect.zw,
                    0.25 / (0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return output;
            }

            float Profile(float delta, float width)
            {
                return exp2(-abs(delta) / width);
            }

            float RevealMask(float distance, float perimeter, float feather)
            {
                float traveled = frac((distance - _StartDistance) / perimeter) * perimeter;
                float amount = smoothstep(0, feather, _Reveal * perimeter - traveled);
                return lerp(amount, 1, smoothstep(0.98, 1, _Reveal));
            }

            float FlowHead(float distance, float perimeter, float tail, float lead)
            {
                float delta = (frac((distance - _FlowHead) / perimeter + 0.5) - 0.5) * perimeter;
                return Profile(delta, delta < 0 ? tail : lead);
            }

            float Filaments(float u, float v)
            {
                // 두 위상을 반 주기만큼 엇갈리게 섞어 질감의 재시작을 가린다.
                float phase = _Elapsed * _Motion * 0.74 + sin(u * Tau) * 0.13;
                float a = frac(phase);
                float b = frac(phase + 0.5);
                float first = tex2D(_FilamentTex, float2(u - 0.36 * a, v)).a;
                float second = tex2D(_FilamentTex, float2(u + 0.42 - 0.36 * b, v)).a;
                return lerp(second, first, 1 - abs(2 * a - 1));
            }

            half4 Glow(float strength, float core)
            {
                half3 tint = lerp(_GlowColor.rgb, half3(0.79, 1, 0.98), saturate(core));
                return half4(tint, saturate(strength * _Brightness * _GlowColor.a));
            }

            half4 Border(Varyings input)
            {
                float perimeter = max(1, _Perimeter);
                float distance = input.uv.x;
                float spread = max(1, _SpreadWidth);
                float lap = distance / perimeter;
                float angle = lap * Tau;
                float u = lap * max(1, round(perimeter / 211)) +
                    sin(angle * 7 + 0.9) * 0.19 + sin(angle * 11) * 0.11;
                float grain = sin(angle * 7 + sin(angle * 4) * 0.77);
                float density = 0.42 + 0.32 * grain + 0.24 * sin(angle * 13 + 0.73);
                float roll = u * Tau;
                float wave = sin(roll) * 0.10 + sin(roll * 2 + 1.2) * 0.033;
                float crossSection = input.uv.y - wave * spread;
                float head = FlowHead(distance + 5 * _Opening, perimeter,
                    min(149, perimeter * 0.18), min(22, perimeter * 0.08));
                float surge = head * _Motion * (0.77 + 0.92 * _Opening);
                float forkOffset = spread * (0.06 + 0.19 * pow(saturate(density), 2));
                float track = Profile(crossSection, 0.85 + 0.45 * density);
                float fork = Profile(crossSection - forkOffset, 0.83) * (0.16 + 0.84 * density);
                float threads = Filaments(u, 0.5 + crossSection / (spread * (0.75 + 0.65 * density)));
                float halo = Profile(crossSection - forkOffset * 0.22, spread * (0.060 + 0.04 * density));
                float fringe = 1 - smoothstep(0.68, 1, abs(input.strip.y));
                float strength = fringe * (track * (0.08 + density * 0.17 + surge * 0.67) +
                    fork * (0.09 + surge * 0.34) + halo * _HaloStrength * (0.042 + surge * 0.19) +
                    threads * (0.19 + density * 0.53 + surge * 0.36));
                float reveal = RevealMask(distance, perimeter, 8);
                if (_Reveal > 0 && _Reveal < 1)
                {
                    // 바탕이 가까워지는 쪽에는 약한 윤곽을 먼저 드러내고 밝은 머리는 시계 방향으로 보낸다.
                    float front = _FillRadius + _FillFeather * 0.30;
                    float localDistance = length(input.strip.xw - _FillOrigin.xy);
                    float backingEdge = 1 - smoothstep(front - _FillFeather, front, localDistance);
                    reveal = max(reveal, backingEdge * 0.74);
                }
                return Glow(strength * reveal, surge * (track * 0.8 + threads * 0.35));
            }

            half4 CornerCurl(Varyings input)
            {
                float perimeter = max(1, _Perimeter);
                float apexDistance = input.strip.x;
                float direction = input.strip.y;
                float seed = input.strip.w;
                float head = FlowHead(apexDistance, perimeter, min(125, perimeter * 0.14), min(45, perimeter * 0.09));
                float flare = head * _Motion;
                float2 uv = input.uv;
                float sway = sin(_Elapsed * 2.3 + seed * 2.2);
                uv.x += (uv.y - 0.15) * (sway * _Motion * 0.027 + (seed - 1.5) * 0.036);
                uv.y += sin(uv.x * Tau + seed) * _Motion * 0.018;
                half4 fibers = tex2D(_CurlTex, uv);
                float distance = apexDistance + (input.uv.x - 0.5) * direction * _SpreadWidth;
                float reveal = RevealMask(distance, perimeter, 10);
                float quiet = 0.46 + 0.15 * sin(seed * 2.2 + 0.55);
                float strength = _BranchStrength * reveal * (quiet + flare * (0.84 + _Opening * 0.59));
                return Glow(fibers.a * strength, fibers.r * (0.29 + flare * 0.57) * saturate(_BranchStrength));
            }

            half4 Fill(Varyings input)
            {
                // 콘텐츠의 표시 시점을 맞추는 C#도 같은 원과 부드러운 경계 폭을 사용한다.
                float localDistance = distance(input.uv, _FillOrigin.xy);
                float reveal = 1 - smoothstep(_FillRadius - _FillFeather, _FillRadius, localDistance);
                float rim = 1 - abs(reveal * 2 - 1);
                half3 tint = lerp(_FillColor.rgb, _GlowColor.rgb * 0.095, rim * rim * _Opening * 0.45);
                return half4(tint, _FillColor.a * reveal);
            }

            half4 Launch(float2 position)
            {
                float2 delta = position - _Origin.xy;
                float radius = length(delta);
                float angle = atan2(delta.y, delta.x + 0.0001);
                float spokes = pow(saturate(0.5 + 0.5 * cos(angle * 7 + 1.7 * sin(angle * 3) - radius * 0.15)), 5);
                float ringRadius = lerp(17, 2, _Burst);
                float burst = _Burst * (0.92 * Profile(radius, 2.6) +
                    0.33 * Profile(radius - ringRadius, 1.6) +
                    (0.17 + spokes * 0.52) * Profile(radius, 8.5));
                float anchor = _Anchor * (0.53 * Profile(radius, 1.55) + 0.24 * Profile(radius, 4.8) +
                    0.3 * spokes * Profile(radius, 6.6));

                float2 segment = _Destination.xy - _Origin.xy;
                float lengthToWindow = length(segment);
                float2 axis = segment / max(1, lengthToWindow);
                float t = dot(delta, axis) / max(1, lengthToWindow);
                float bend = sin(saturate(t) * 3.14159265) * min(33, lengthToWindow * 0.21) * _BendSign;
                float side = dot(delta, float2(-axis.y, axis.x)) - bend;
                float tipDistance = (_Connect - t) * lengthToWindow;
                float tip = Profile(tipDistance, 4);
                float extent = step(0, t) * step(t, 1) * smoothstep(-4, 1, tipDistance);
                float thread = Profile(side, 1.15) * (0.69 + 0.31 * tip) +
                    Profile(side - bend * 0.22, 0.8) * 0.36 + Profile(side, 4.2) * 0.25;
                float connection = step(1, lengthToWindow) * step(0.001, _Connect) * extent * thread * _Opening;
                return Glow(burst + anchor + connection, burst * 0.86 + anchor * 0.65 + tip * connection * 0.75);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 result;
                if (_Layer < 0.5)
                {
                    if (input.strip.z > 0.5)
                        result = CornerCurl(input);
                    else
                        result = Border(input);
                }
                else if (_Layer < 1.5)
                    result = Fill(input);
                else
                    result = Launch(input.uv * _RectSize.xy);

                result *= input.color;
                #ifdef UNITY_UI_CLIP_RECT
                float2 clipMask = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                result.a *= clipMask.x * clipMask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(result.a - 0.001);
                #endif
                result.rgb *= result.a;
                return result;
            }
            ENDHLSL
        }
    }
}
