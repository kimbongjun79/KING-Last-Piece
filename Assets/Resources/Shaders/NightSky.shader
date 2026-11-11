// The normal mode's night sky (a skybox, so fog and distance never touch it): a gradient from the fog colour at the horizon
// to deep navy overhead, procedural twinkling stars that thin out toward the horizon, and a big pale-blue moon. The moon is a
// sphere drawn into its disc — the equirectangular moon map (NASA SVS CGI Moon Kit, public domain) wrapped around it, near
// side facing us, with a soft limb and a wide halo for the bloom.
Shader "KingLastPiece/NightSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.01, 0.015, 0.04, 1)
        _HorizonColor ("Horizon (= fog)", Color) = (0.07, 0.09, 0.14, 1)
        _GroundColor ("Below the horizon", Color) = (0.03, 0.035, 0.05, 1)
        _MoonDir ("Moon direction (world)", Vector) = (0, 0.31, 0.95, 0)
        _MoonSize ("Moon radius (degrees)", Float) = 5.5
        [HDR] _MoonColor ("Moon colour", Color) = (2.3, 2.7, 3.2, 1)
        [NoScaleOffset] _MoonTex ("Moon map (equirectangular)", 2D) = "white" {}
        [HDR] _HaloColor ("Halo colour", Color) = (0.35, 0.5, 0.85, 1)
        _HaloSize ("Halo spread (degrees)", Float) = 9
        _StarDensity ("Star density", Range(0, 1)) = 0.55
        _StarBrightness ("Star brightness", Float) = 2.2
        _Twinkle ("Twinkle speed", Float) = 2.5
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MoonTex);
            SAMPLER(sampler_MoonTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _ZenithColor, _HorizonColor, _GroundColor;
                float4 _MoonDir;
                float _MoonSize;
                float4 _MoonColor, _HaloColor;
                float _HaloSize, _StarDensity, _StarBrightness, _Twinkle;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float3 hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            // One layer of stars: a point in some of the cells of a 3-D grid laid over the sky directions.
            float Stars(float3 d, float scale, float threshold)
            {
                float3 p = d * scale;
                float3 cell = floor(p);
                float3 h = hash33(cell);
                if (h.x > _StarDensity * threshold) return 0.0;
                float3 star = cell + 0.2 + 0.6 * hash33(cell + 7.7);
                float dist = length(p - star);
                float size = lerp(0.05, 0.13, h.y * h.y);
                float glow = saturate(1.0 - dist / size);
                float twinkle = 0.65 + 0.35 * sin(_Time.y * _Twinkle * (0.6 + h.z) + h.y * 6.2831);
                return glow * glow * (0.35 + 0.65 * h.z * h.z) * twinkle;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = d.y;

                // Sky gradient: fog colour at the horizon (it meets the fogged hall seamlessly), navy overhead.
                float3 sky = up >= 0.0
                    ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(up), 0.45))
                    : lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-up * 4.0));

                // Moon: the disc is a sphere facing us; its map is wrapped around it.
                float3 m = normalize(_MoonDir.xyz);
                float3 right = normalize(cross(float3(0, 1, 0), m));
                float3 mup = cross(m, right);
                float radius = radians(_MoonSize);
                float cosAngle = dot(d, m);
                float angle = acos(clamp(cosAngle, -1.0, 1.0));
                float2 q = float2(dot(d, right), dot(d, mup)) / sin(radius);
                float r2 = dot(q, q);
                float disc = cosAngle > 0.0 ? smoothstep(1.0, 0.97, sqrt(r2)) : 0.0;
                float3 moon = 0;
                if (disc > 0.0)
                {
                    float3 n = float3(q.x, q.y, sqrt(saturate(1.0 - r2)));
                    float lon = atan2(n.x, n.z), lat = asin(clamp(n.y, -1.0, 1.0));
                    float2 uv = float2(lon / 6.2831853 + 0.5, lat / 3.1415926 + 0.5);
                    float3 surface = SAMPLE_TEXTURE2D_LOD(_MoonTex, sampler_MoonTex, uv, 0).rgb;
                    float limb = 0.45 + 0.55 * pow(n.z, 0.6);
                    moon = surface * limb * _MoonColor.rgb;
                }
                float halo = cosAngle > 0.0 ? exp(-max(0.0, angle - radius) / max(0.001, radians(_HaloSize))) : 0.0;

                // Stars: two layers, fewer near the horizon, hidden by the moon and its brightest glow.
                float starMask = smoothstep(0.03, 0.3, up) * (1.0 - disc) * (1.0 - saturate(halo * 1.5));
                float stars = (Stars(d, 90.0, 0.35) + 0.6 * Stars(d, 210.0, 0.6)) * starMask * _StarBrightness;

                float3 col = sky + stars * float3(0.85, 0.9, 1.0) + _HaloColor.rgb * halo * 0.6;
                col = lerp(col, moon, disc);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
