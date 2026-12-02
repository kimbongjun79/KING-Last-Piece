// Ground preview of the King's charged rush, drawn analytically on one flat quad (uv = metres in the rush's frame:
// x to the right, y forward from the King). The lane is the capsule the dash sweeps, the fan at its end the X cut.
// An onyx underlay keeps it readable on light and dark squares; ivory HDR strokes glow through the bloom.
Shader "KingLastPiece/RushPreview"
{
    Properties
    {
        [HDR] _Ivory ("Stroke colour", Color) = (1.6, 1.55, 1.45, 1)
        _Onyx ("Underlay colour", Color) = (0.03, 0.03, 0.04, 1)
        _Dist ("Rush distance (m)", Float) = 4
        _MaxDist ("Full-charge distance (m)", Float) = 8
        _HalfWidth ("Lane half width (m)", Float) = 1.1
        _CutRange ("Cut reach (m)", Float) = 3.2
        _CutHalf ("Cut half angle (rad)", Float) = 1.31
        _Arm ("Progress to the minimum charge", Range(0, 1)) = 1
        _Level ("Charge level", Range(0, 1)) = 0
        _Full ("Fully charged", Range(0, 1)) = 0
        _Fade ("Fade", Range(0, 1)) = 1
        _Phase ("Animation phase (s)", Float) = 0
        _Endless ("Power wave preview", Float) = 0
        _TargetMode ("Landing reticle", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "RushPreview"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Ivory, _Onyx;
                float _Dist, _MaxDist, _HalfWidth, _CutRange, _CutHalf, _Arm, _Level, _Full, _Fade, _Phase;
                float _Endless, _TargetMode;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.p = v.uv;
                return o;
            }

            float Capsule(float2 p, float len, float r)
            {
                p.y -= clamp(p.y, 0.0, len);
                return length(p) - r;
            }

            // Circular sector opening along +y, half angle given by c = (sin, cos).
            float Pie(float2 p, float2 c, float r)
            {
                p.x = abs(p.x);
                float l = length(p) - r;
                float m = length(p - c * clamp(dot(p, c), 0.0, r));
                return max(l, m * sign(c.y * p.x - c.x * p.y));
            }

            // 1 on a line of half width w around d = 0, anti-aliased.
            float Stroke(float d, float w)
            {
                float aa = max(fwidth(d), 0.0001);
                return 1.0 - smoothstep(w - aa, w + aa, abs(d));
            }

            float Inside(float d)
            {
                float aa = max(fwidth(d), 0.0001);
                return 1.0 - smoothstep(-aa, aa, d);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.p;
                if (_TargetMode > 0.5)
                {
                    float radius = max(_CutRange, 0.01);
                    float r = length(p);
                    float angle = atan2(p.x, p.y) / 6.2831853 + 0.5;
                    float phase = _Phase * lerp(0.05, 0.13, _Level);
                    float edgePulse = 0.78 + 0.22 * sin(_Phase * 8.0);
                    float boundary = Stroke(r - radius, 0.035) * edgePulse;
                    float segments = step(0.22, frac(angle * 8.0 + phase));
                    float ring = Stroke(r - radius * 0.91, 0.045) * segments;
                    float counterRing = Stroke(r - radius * 0.77, 0.025) * step(0.45, frac(angle * 12.0 - phase));
                    float ticks = Stroke(frac(angle * 48.0 + 0.5) - 0.5, 0.055)
                        * step(radius * 0.94, r) * step(r, radius);
                    float fillRing = Stroke(r - radius * 0.84, 0.065) * step(angle, _Level);
                    float crosshair = max(Stroke(p.x, 0.025), Stroke(p.y, 0.025))
                        * step(r, radius * 0.22) * step(radius * 0.07, r);
                    float reticle = Stroke(r - radius * 0.12, 0.025);
                    float lines = saturate(max(max(boundary, ticks), max(max(ring, counterRing), max(fillRing, max(crosshair, reticle)))));
                    float glow = exp(-abs(r - radius) * 18.0) * 0.22 * edgePulse;
                    float3 tint = lerp(float3(1.6, 0.78, 0.18), float3(1.4, 0.08, 0.035), _Full);
                    float alpha = max(lines * 0.92, glow);
                    return half4(tint * (0.8 + lines * 0.6), alpha);
                }
                float armed = step(0.999, _Arm);
                float pulse = lerp(1.0, 0.8 + 0.2 * sin(_Phase * 16.0), _Full);

                float lane = Capsule(p, _Dist, _HalfWidth);
                float2 c = float2(sin(_CutHalf), cos(_CutHalf));
                float2 q = p - float2(0.0, _Dist);
                float pie = Pie(q, c, _CutRange);
                float shape = min(lane, pie);
                float inShape = Inside(shape);

                // Lane fill: brighter toward its rim and its end; before the minimum charge it fills from the King up to there.
                float along = saturate(p.y / max(_Dist, 0.01));
                float armMask = armed > 0.5 ? 1.0 : step(p.y, _Arm * _Dist);
                float rim = exp(max(-shape, 0.0) * -5.0);
                float laneFill = Inside(lane) * armMask * (0.10 + 0.25 * rim + 0.12 * along);

                // Chevrons running forward down the lane, faster and brighter with the charge.
                float spacing = 0.9;
                float chev = frac((p.y - abs(p.x) * 0.55) / spacing - _Phase * lerp(1.2, 3.5, _Level));
                float chevron = smoothstep(0.0, 0.08, chev) * (1.0 - smoothstep(0.16, 0.3, chev));
                chevron *= Inside(lane + 0.18) * step(0.6, p.y) * step(p.y, _Dist - 0.6) * armed * (0.35 + 0.45 * _Level);

                // The X cut: fan fill fading outward, two crossing diagonals in it, the reach arc doubled.
                float r = length(q);
                float inPie = Inside(pie);
                float wavePhase = frac(r / max(_CutRange, 0.01) * 3.0 - _Phase * lerp(0.65, 2.8, _Level));
                float wave = smoothstep(0.0, 0.06, wavePhase) * (1.0 - smoothstep(0.12, 0.28, wavePhase));
                float fanFill = inPie * lerp(armed, lerp(0.3, 1.0, armed), _Endless) *
                    lerp(0.12 + 0.3 * smoothstep(_CutRange * 0.35, _CutRange, r),
                    wave * lerp(0.2, 0.75, _Level), _Endless);
                float2 xc = q - float2(0.0, _CutRange * 0.45);
                float xr = _CutRange * 0.32;
                float diag = min(abs(xc.x - xc.y), abs(xc.x + xc.y)) * 0.7071;
                float xmark = Stroke(diag, 0.05) * step(max(abs(xc.x), abs(xc.y)), xr * 0.7071) * inPie * armed;
                float arc2 = Stroke(r - (_CutRange - 0.16), 0.02) * inPie;

                // Outline (dashed and crawling until the minimum charge), the stop ring where the King lands.
                float outline = Stroke(shape, 0.045);
                float perimeter = p.y + atan2(q.x, q.y) * _CutRange;
                float dash = armed > 0.5 ? 1.0 : step(0.45, frac(perimeter * 1.4 - _Phase * 2.0));
                outline *= dash;
                float ring = Stroke(r - 0.5, 0.04) + 0.6 * Stroke(r - 0.25, 0.025);

                // Full-charge distance: a faint bar across the lane and dashed rails toward it.
                float beyond = step(_Dist + 0.05, p.y) * step(p.y, _MaxDist) * step(_Dist + 0.1, _MaxDist);
                float rails = Stroke(abs(p.x) - _HalfWidth, 0.025) * beyond * step(0.5, frac(p.y * 1.6));
                float bar = Stroke(p.y - _MaxDist, 0.03) * step(abs(p.x), _HalfWidth) * step(_Dist + 0.1, _MaxDist);
                float ghost = 0.45 * max(rails, bar);

                float glow = lerp(0.55, 1.0, armed) * (1.0 + 0.8 * _Level) * pulse;
                float lit = saturate(max(max(outline, ring), max(max(chevron, xmark * 0.8), max(arc2 * 0.55, ghost))));
                float fill = saturate(laneFill + fanFill);
                float3 powerTint = _Full > 0.5 ? float3(0.72, 0.018, 0.052) :
                    (_Level >= 0.5 ? float3(1.5, 0.12, 0.06) : float3(1.5, 0.54, 0.09));
                float3 strokeColor = lerp(_Ivory.rgb, powerTint, _Endless);
                float3 col = lerp(_Onyx.rgb, strokeColor * 0.55, fill);
                col = lerp(col, strokeColor * glow, lit);
                float a = max(inShape * lerp(0.22 + 0.45 * fill, 0.035 + 0.6 * fill, _Endless),
                    lit * lerp(0.6, 0.95, armed));
                return half4(col, saturate(a * _Fade));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
