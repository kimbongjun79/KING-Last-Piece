// A few hairline silver cracks over a piece (an extra renderer sharing the piece's mesh). The cracks are short polylines
// laid on the surface by PieceDamageFx and passed in as segments (_SegA/_SegB: xyz = point in normalised mesh space,
// w = 0..1 along the crack). _Crack (0-1) grows every crack from its start to its tip, _Fade fades them away,
// _PulseSpeed makes them breathe, _Width is their thickness in normalised mesh space.
Shader "KingLastPiece/PieceCrack"
{
    Properties
    {
        [HDR] _Color ("Silver", Color) = (1.7, 1.9, 2.2, 1)
        _Crack ("Crack growth", Range(0, 1)) = 0
        _Fade ("Fade", Range(0, 1)) = 1
        _PulseSpeed ("Pulse speed", Float) = 5.2
        _Width ("Crack width", Float) = 0.0055
        _BoundsCenter ("Mesh bounds centre", Vector) = (0, 0, 0, 0)
        _BoundsScale ("1 / longest mesh bound", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Cracks"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define MAX_SEGS 160

            float4 _Color;
            float _Crack;
            float _Fade;
            float _PulseSpeed;
            float _Width;
            float4 _BoundsCenter;
            float _BoundsScale;
            float _SegCount;
            float4 _SegA[MAX_SEGS];
            float4 _SegB[MAX_SEGS];

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.p = (input.positionOS.xyz - _BoundsCenter.xyz) * _BoundsScale;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.p;
                float alpha = 0.0;
                int n = (int)_SegCount;
                [loop]
                for (int k = 0; k < MAX_SEGS; k++)
                {
                    if (k >= n) break;
                    float4 a = _SegA[k];
                    float4 b = _SegB[k];
                    float3 ab = b.xyz - a.xyz;
                    float h = saturate(dot(p - a.xyz, ab) / max(dot(ab, ab), 1e-8));
                    float t = lerp(a.w, b.w, h);
                    float reveal = saturate((_Crack - t) * 25.0);   // the crack has grown this far
                    if (reveal <= 0.0) continue;
                    float d = length(p - a.xyz - ab * h);
                    float w = _Width * (1.0 - 0.5 * t);              // thinner toward the tip
                    float hair = 1.0 - smoothstep(w * 0.35, w, d);
                    float tip = 1.0 + 1.4 * saturate(1.0 - (_Crack - t) * 8.0);   // the growing tip glows
                    alpha = max(alpha, hair * reveal * tip);
                }
                float pulse = 0.8 + 0.2 * sin(_Time.y * _PulseSpeed);
                return half4(_Color.rgb, saturate(alpha * _Fade * pulse));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
