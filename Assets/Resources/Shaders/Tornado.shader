// 폭풍의 왕관's tornado (무쌍): a funnel of dusty storm wind. Seamless 3D noise is swept round the funnel and up it,
// the wall billows in and out with the same noise, the silhouette edges dissolve (so the open, double-sided funnel
// reads as a volume, far wall behind near wall), one side catches the window light and the column sways with height.
// Alpha-blended, unlit: it should sit in the room, not glow.
Shader "KingLastPiece/Tornado"
{
    Properties
    {
        _Color ("Lit dust (alpha = density)", Color) = (0.8, 0.78, 0.74, 0.7)
        _Dark ("Shadowed dust", Color) = (0.25, 0.24, 0.25, 1)
        _Spin ("Spin (rad/s)", Float) = 2.4
        _Twist ("Twist with height", Float) = 3.5
        _Rise ("Rise speed", Float) = 0.9
        _Sway ("Sway", Float) = 0.12
        _Billow ("Wall billow", Float) = 0.18
        _Cover ("Cover (0 wisps .. 1 solid)", Range(0, 1)) = 0.6
        _Fade ("Presence", Range(0, 1)) = 1
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Tornado"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _Dark;
            float _Spin, _Twist, _Rise, _Sway, _Billow, _Cover, _Fade, _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 os : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
            };

            float hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float noise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(hash(i), hash(i + float3(1, 0, 0)), f.x),
                         lerp(hash(i + float3(0, 1, 0)), hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(hash(i + float3(0, 0, 1)), hash(i + float3(1, 0, 1)), f.x),
                         lerp(hash(i + float3(0, 1, 1)), hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            // The spinning, twisting angle round the funnel as a point on a circle (no seam) plus the rising height.
            float3 Swept(float3 os, float t)
            {
                float h = saturate(os.y);
                float ang = atan2(os.z, os.x) + t * _Spin + h * _Twist;
                return float3(cos(ang) * 1.6, sin(ang) * 1.6, h * 3.0 - t * _Rise + _Seed);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS.xyz;
                float h = p.y;   // the funnel mesh: height 0..1 along +Y
                float t = _Time.y;
                // The wall billows with the same clouds that colour it, more toward the top.
                float bulge = (noise(Swept(v.positionOS.xyz, t) * 1.3) - 0.5) * _Billow * (0.35 + h);
                p.xz *= 1.0 + bulge;
                p.x += sin(t * 2.7 + h * 4.0 + _Seed) * _Sway * h;
                p.z += cos(t * 2.1 + h * 3.3 + _Seed) * _Sway * h;
                float3 ws = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(ws);
                o.os = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(normalize(float3(v.positionOS.x, 0.35, v.positionOS.z)));
                o.viewWS = GetWorldSpaceViewDir(ws);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float h = saturate(i.os.y);
                float t = _Time.y;
                float3 q = Swept(i.os, t);
                float cloud = noise(q * 1.7) * 0.5 + noise(q * 3.9 + 11.0) * 0.28 + noise(q * 8.3 + 5.0) * 0.14
                    + noise(q * 17.0 + 3.0) * 0.08;
                // Thin bands wound round the column: the wind's streaks.
                float streak = noise(float3(q.xy * 0.56, h * 9.0 - t * _Rise * 2.0 + _Seed * 1.7) * 2.3);
                float density = saturate(cloud * 0.7 + streak * 0.45);
                float3 n = normalize(i.normalWS);
                // Edge-on faces dissolve: the open funnel reads as a volume rather than a painted surface.
                float facing = abs(dot(n, normalize(i.viewWS)));
                float edge = smoothstep(0.0, 0.5, facing);
                // Ragged at the top, gathered to the ground at the foot.
                float ends = smoothstep(0.0, 0.05, h) * (1.0 - smoothstep(0.62 + cloud * 0.3, 1.0, h));
                float threshold = lerp(0.5, 0.12, _Cover);
                float alpha = saturate((density - threshold) * 2.2) * edge * ends * _Color.a * _Fade;
                // The window side is lit, the far side and the thin places fall into shadow.
                float lit = saturate(dot(n, normalize(float3(0.35, 0.55, 0.75))) * 0.5 + 0.5);
                float shade = saturate(lit * 0.75 + density * 0.55 - 0.1);
                half3 c = lerp(_Dark.rgb, _Color.rgb, shade);
                return half4(c, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
