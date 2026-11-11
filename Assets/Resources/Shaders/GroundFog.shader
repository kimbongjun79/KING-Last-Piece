// Low mist lying on the hall floor: a horizontal layer of drifting noise, alpha-blended, softened where it meets geometry
// (depth fade), kept off the chess board (a square hole with a feathered edge) and fading out far away.
Shader "KingLastPiece/GroundFog"
{
    Properties
    {
        _Color ("Colour (alpha = density)", Color) = (0.55, 0.6, 0.72, 0.35)
        _Inner ("Board half-width to keep clear", Float) = 9
        _Feather ("Feather from the board edge", Float) = 2.5
        _Outer ("Radius where it fades out", Float) = 45
        _Scale ("Noise scale", Float) = 0.08
        _Drift ("Drift (xy: direction, z: speed)", Vector) = (1, 0.35, 0.25, 0)
        _Seed ("Layer seed", Float) = 0
        _DepthFade ("Soft contact distance", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "GroundFog"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Inner, _Feather, _Outer, _Scale, _Seed, _DepthFade;
                float4 _Drift;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 screen : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screen = ComputeScreenPos(o.positionCS);
                return o;
            }

            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), u.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), u.x), u.y);
            }

            float fbm(float2 p)
            {
                float s = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { s += a * vnoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return s;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz;
                float2 drift = normalize(_Drift.xy + 1e-4) * _Drift.z * _Time.y;
                float density = smoothstep(0.3, 0.85, fbm((xz + drift) * _Scale + _Seed));

                // Clear of the board: a square hole with a soft edge; and gone far away.
                float edge = max(abs(xz.x), abs(xz.y)) - _Inner;
                float outside = smoothstep(0.0, _Feather, edge);
                float distant = 1.0 - smoothstep(_Outer * 0.7, _Outer, length(xz));

                // Soft where it meets the floor, the towers and the pieces.
                float2 uv = i.screen.xy / i.screen.w;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float fogDepth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float soft = saturate((sceneDepth - fogDepth) / max(0.01, _DepthFade));

                return half4(_Color.rgb, saturate(_Color.a * density * outside * distant * soft));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
