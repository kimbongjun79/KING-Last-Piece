// 무쌍 ground markers drawn analytically on one flat quad (uv = metres from the marker's centre, scaled by _Extent),
// replacing the plain single-colour discs. Three looks (_Mode):
//   0 aim    - crisp rim at the true radius over a dark underlay, a dashed ring, a turning rune band (procedural glyphs
//              plus the Hovl "Magic circle 2" artwork when _Rune > 0), ripples running out (or in, _Flow < 0) and a
//              fill that rises from a clear centre toward the rim.
//   1 burst  - an expanding shock ring with a crisp leading edge and a soft trailing gradient, debris streaks thrown
//              ahead of it, an optional ragged scorch with speckled debris, and a thin outline at the true radius.
//   2 shadow - a soft dark pool with a lit rim (optionally two sweeping arms for a spin).
// Layers are composited front-to-back in premultiplied form, then alpha-blended onto the board.
Shader "KingLastPiece/GroundMarker"
{
    Properties
    {
        [HDR] _Color ("Tint (shadow: alpha = darkness)", Color) = (1, 1, 1, 1)
        _Onyx ("Underlay colour", Color) = (0.02, 0.02, 0.03, 1)
        _RuneTex ("Rune circle (alpha)", 2D) = "black" {}
        _Radius ("Radius (m)", Float) = 2
        _Extent ("Quad half size (m)", Float) = 2.5
        _Mode ("Look: 0 aim, 1 burst, 2 shadow", Float) = 0
        _Phase ("Animation phase (s)", Float) = 0
        _Progress ("Burst wave progress", Range(0, 1)) = 0
        _Linger ("Burst afterglow progress", Range(0, 1)) = 0
        _Seed ("Random seed", Float) = 0
        _Rune ("Rune artwork strength", Range(0, 1)) = 0
        _Flow ("Ripple direction (+1 out, -1 in)", Float) = 1
        _Scorch ("Scorch strength", Range(0, 1)) = 0
        _Spin ("Shadow sweep", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "GroundMarker"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define TAU 6.2831853

            TEXTURE2D(_RuneTex);
            SAMPLER(sampler_RuneTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _Onyx, _RuneTex_ST;
                float _Radius, _Extent, _Mode, _Phase, _Progress, _Linger, _Seed, _Rune, _Flow, _Scorch, _Spin;
            CBUFFER_END

            // Screen-space derivatives of the position, taken in frag outside any branch (for the rune texture's mip).
            static float2 gPosDx, gPosDy;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.p = v.uv * _Extent;
                return o;
            }

            float Hash(float n)
            {
                return frac(sin(n * 127.1 + _Seed * 311.7) * 43758.5453);
            }

            // 1 on a line of half width w (m) around d = 0, anti-aliased over px (one pixel, m).
            float Stroke(float d, float w, float px)
            {
                return 1.0 - smoothstep(w - px, w + px, abs(d));
            }

            // Puts a layer of colour c and coverage a over what is already there (premultiplied).
            void Over(inout float4 acc, float3 c, float a)
            {
                a = saturate(a);
                acc.rgb = c * a + acc.rgb * (1.0 - a);
                acc.a = a + acc.a * (1.0 - a);
            }

            float4 Aim(float2 p, float r, float a01, float px)
            {
                float R = max(_Radius, 0.05);
                float u = r / R;
                float inside = 1.0 - smoothstep(R - px, R + px, r);
                float3 tint = _Color.rgb;
                float4 acc = 0;

                // A dark band under the outer half keeps the marker readable on the light squares; the centre stays clear.
                Over(acc, _Onyx.rgb, smoothstep(0.4, 1.0, u) * inside * 0.4);
                // Fill: transparent at the centre, rising toward the rim.
                Over(acc, tint * 0.7, pow(saturate(u), 3.0) * inside * 0.3);

                // Ripples running out from the centre (or in, toward it) inside the rune band.
                float w = frac(u * 3.0 - _Phase * 0.55 * _Flow);
                float ripple = smoothstep(0.0, 0.06, w) * (1.0 - smoothstep(0.1, 0.32, w));
                ripple *= smoothstep(0.1, 0.3, u) * (1.0 - smoothstep(0.6, 0.68, u));
                Over(acc, tint, ripple * 0.4);

                // The magic-circle artwork, turning slowly (alpha only, tinted).
                if (_Rune > 0.001)
                {
                    float ang = _Phase * 0.35 * _Flow;
                    float s = sin(ang), c = cos(ang);
                    float2 q = float2(c * p.x - s * p.y, s * p.x + c * p.y) / R;
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_RuneTex, sampler_RuneTex, q * 0.5 + 0.5, gPosDx * (0.5 / R), gPosDy * (0.5 / R));
                    float mask = t.a * saturate(0.3 + 1.6 * max(t.r, t.b)) * inside;
                    Over(acc, tint * 1.3, mask * _Rune * 0.75);
                }

                // Rune band: a ring of small procedural glyphs between two thin rings, turning against the ripples.
                float mid = 0.78 * R, halfBand = 0.065 * R;
                float n = max(12.0, floor(TAU * mid / 0.55));
                float ga = frac(a01 - _Phase * 0.025 * _Flow) * n;
                float id = floor(ga);
                float cx = (frac(ga) - 0.5) * TAU * r / n;
                float cy = r - mid;
                float h = Hash(id);
                float gh = halfBand * 0.62;
                float gw = min(TAU * mid / n * 0.28, gh * 0.85);
                float sw = clamp(0.012 * R, 0.014, 0.03);
                float inBox = step(abs(cx), gw + sw) * step(abs(cy), gh + sw);
                float g = Stroke(cx, sw, px) * step(abs(cy), gh) * step(0.25, h);
                g = max(g, Stroke(cy - gh, sw, px) * step(abs(cx), gw) * step(0.5, frac(h * 7.3)));
                g = max(g, Stroke(cy + gh, sw, px) * step(abs(cx), gw) * step(0.5, frac(h * 13.7)));
                g = max(g, Stroke((cy * gw - cx * gh) * rsqrt(gw * gw + gh * gh), sw, px) * step(abs(cx), gw) * step(0.6, frac(h * 3.1)));
                g = max(g, Stroke(length(float2(cx, cy)) - gh * 0.45, sw * 0.8, px) * step(frac(h * 5.7), 0.3));
                Over(acc, tint * 1.5, saturate(g * inBox) * 0.85);
                float bandEdges = max(Stroke(r - (mid + halfBand), sw * 0.7, px), Stroke(r - (mid - halfBand), sw * 0.7, px));
                Over(acc, tint * 1.2, bandEdges * 0.6);

                // A dashed ring just inside the rim, turning the other way, and fine ticks along the rim.
                float dash = step(0.4, frac(a01 * 48.0 + _Phase * 0.08 * _Flow));
                Over(acc, tint * 1.4, Stroke(r - 0.92 * R, sw * 0.8, px) * dash * 0.75);
                float tick = Stroke((frac(a01 * 72.0) - 0.5) * TAU * r / 72.0, sw * 0.5, px) * step(0.955 * R, r) * step(r, R);
                Over(acc, tint * 1.3, tick * 0.6);

                // Centre reticle.
                float crossMark = max(Stroke(p.x, sw * 0.6, px) * step(abs(p.y), 0.15 * R) * step(0.09 * R, abs(p.y)),
                                  Stroke(p.y, sw * 0.6, px) * step(abs(p.x), 0.15 * R) * step(0.09 * R, abs(p.x)));
                Over(acc, tint * 1.3, max(Stroke(r - 0.06 * R, sw * 0.6, px), crossMark) * 0.7);

                // The rim: exactly the true radius, a soft glow, a dark outline under a bright HDR line.
                float pulse = 0.85 + 0.15 * sin(_Phase * 6.0);
                Over(acc, tint, exp(-abs(r - R) * 10.0) * 0.3 * pulse);
                Over(acc, _Onyx.rgb, Stroke(r - R, 0.065, px) * 0.5);
                Over(acc, tint * 1.8, Stroke(r - R, 0.03, px) * pulse);
                return acc;
            }

            float4 Burst(float2 p, float r, float a01, float px)
            {
                float R = max(_Radius, 0.05);
                float pr = saturate(_Progress), lg = saturate(_Linger);
                float e = 1.0 - pow(1.0 - pr, 3.0);
                float front = R * lerp(0.15, 1.0, e);
                // Never a filled disc: the wave fades in over its first frames and fades out as it widens.
                float fade = smoothstep(0.0, 0.1, pr) * pow(1.0 - pr, 1.3);
                float3 tint = _Color.rgb;
                float4 acc = 0;

                // Scorch: a charred patch with a ragged edge and speckled debris, cooling off after the wave.
                if (_Scorch > 0.001)
                {
                    float k = a01 * 18.0;
                    float i0 = floor(k), f = frac(k);
                    f = f * f * (3.0 - 2.0 * f);
                    float nz = lerp(Hash(i0), Hash(fmod(i0 + 1.0, 18.0)), f);
                    float edge = R * (0.5 + 0.28 * nz) * lerp(0.6, 1.0, e);
                    float scorch = 1.0 - smoothstep(edge * 0.5, edge, r);
                    float2 cell = floor(p / 0.16);
                    float speck = step(0.86, Hash(cell.x * 17.0 + cell.y * 131.0)) * step(r, front) * smoothstep(0.2 * R, 0.5 * R, r);
                    Over(acc, _Onyx.rgb, (scorch * 0.55 + speck * 0.4) * _Scorch * (1.0 - lg));
                }

                // The shock band: only a thin bright front, with a short gradient trailing inward (15-25 % of the radius,
                // never more than half the front's own radius) that reaches zero well before the centre.
                float d = r - front;
                float width = max(0.04, min(R * lerp(0.25, 0.15, pr), front * 0.5));
                float trail = saturate(1.0 + d / width);
                float band = d > 0.0 ? exp(-d * 30.0) : trail * trail;
                Over(acc, tint, band * 0.45 * fade);
                Over(acc, tint * 1.3, Stroke(d, 0.03, px) * 0.85 * fade);

                // Debris streaks: short radial dashes thrown out with the front.
                float n = 40.0;
                float k2 = a01 * n;
                float id = floor(k2);
                float h = Hash(id + 7.0);
                float across = (frac(k2) - 0.5) * TAU * r / n;
                // Never longer than half the front's radius, so they never reach the centre.
                float len = min(lerp(0.15, 0.4, frac(h * 9.1)) * R, front * 0.5);
                float head = front * lerp(0.75, 1.05, frac(h * 3.7));
                float streak = Stroke(across, 0.025, px) * step(head - len, r) * step(r, head) * step(0.5, h);
                streak *= smoothstep(head - len, head, r);
                Over(acc, tint * 1.2, streak * 0.6 * fade);

                // The true radius: a thin outline that lights as the wave reaches it and fades with the scorch.
                Over(acc, tint * 1.2, Stroke(r - R, 0.02, px) * smoothstep(0.3, 0.9, e) * (1.0 - lg) * 0.6);
                return acc;
            }

            float4 Shadow(float2 p, float r, float a01, float px)
            {
                float R = max(_Radius, 0.05);
                float u = r / R;
                float inside = 1.0 - smoothstep(R - px, R + px, r);
                float dark = _Color.a;
                float4 acc = 0;

                // Darkest under the centre, easing off toward the rim.
                Over(acc, _Onyx.rgb, (0.3 + 0.7 * (1.0 - smoothstep(0.0, 1.0, u * u))) * inside * dark);
                if (_Spin > 0.001)
                {
                    // Two arms sweeping round, each led by a faint lit edge.
                    float sweep = frac(a01 * 2.0 - _Phase * 0.9);
                    float arms = smoothstep(0.25, 0.7, u) * inside;
                    Over(acc, _Onyx.rgb, pow(1.0 - sweep, 6.0) * arms * 0.45 * _Spin * dark);
                    Over(acc, _Color.rgb, (1.0 - smoothstep(0.0, 0.03, sweep)) * arms * 0.35 * _Spin);
                }
                // A faint inner ring and the rim at the true radius (dark outline under a lit line).
                Over(acc, _Color.rgb, Stroke(r - 0.55 * R, 0.012, px) * 0.3);
                Over(acc, _Onyx.rgb, Stroke(r - R, 0.06, px) * 0.6 * dark);
                Over(acc, _Color.rgb, Stroke(r - R, 0.022, px) * 0.8);
                return acc;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.p;
                float r = length(p);
                float a01 = atan2(p.x, p.y) / TAU + 0.5;
                // One pixel in metres, from the continuous position (angular cells wrap, so never from them).
                gPosDx = ddx(p);
                gPosDy = ddy(p);
                float px = max(length(abs(gPosDx) + abs(gPosDy)) * 0.7071, 0.0001);
                float4 acc;
                if (_Mode < 0.5) acc = Aim(p, r, a01, px);
                else if (_Mode < 1.5) acc = Burst(p, r, a01, px);
                else acc = Shadow(p, r, a01, px);
                return half4(acc.rgb / max(acc.a, 0.0001), saturate(acc.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
