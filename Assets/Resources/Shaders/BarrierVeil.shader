// The board's barrier, shown only where something strikes it: a soft additive sheet with ripples running out from the
// impact (uv 0.5, _ImpactV), like the rings a piece sends across the board when it lands. _Fade (0-1) and _Ring (how far
// the ripple has run, 0-1) are animated by BarrierFx.
Shader "KingLastPiece/BarrierVeil"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1.4, 1.45, 1.6, 1)
        _Fade ("Fade", Range(0, 1)) = 1
        _Ring ("Ripple reach", Range(0, 1)) = 0
        _ImpactV ("Impact height (uv)", Range(0, 1)) = 0.35
        _Aspect ("Width / height", Float) = 1.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Veil"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Fade, _Ring, _ImpactV, _Aspect;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 d = float2((i.uv.x - 0.5) * _Aspect, i.uv.y - _ImpactV);
                float r = length(d);
                float reach = _Ring * 1.1;
                // A bright front where the ripple has got to, two fainter echoes behind it, a soft glow at the impact.
                float front = exp(-pow((r - reach) * 14.0, 2.0));
                float echo = 0.45 * exp(-pow((r - reach * 0.72) * 16.0, 2.0)) + 0.25 * exp(-pow((r - reach * 0.48) * 18.0, 2.0));
                float core = exp(-r * r * 18.0) * (1.0 - _Ring);
                float inside = step(r, reach + 0.08);
                // Fades toward the sheet's edges and its top; sits on the board at the bottom.
                float frame = smoothstep(0.0, 0.18, i.uv.x) * smoothstep(1.0, 0.82, i.uv.x) * smoothstep(1.0, 0.55, i.uv.y);
                float a = (front + echo * inside + core) * frame * _Fade;
                return half4(_Color.rgb, saturate(a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
