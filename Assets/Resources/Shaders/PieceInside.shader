// The inside of a chipped piece: only back faces are drawn, flat and dark. Through a hole in the shell they show the
// far inner wall instead of the board behind the piece. Front faces hide them everywhere the shell is whole.
// _EmissionColor is the piece's flash / wind-up glow (set per renderer like the shell's), so a glowing piece glows
// inside its holes too instead of showing a black cut.
Shader "KingLastPiece/PieceInside"
{
    Properties
    {
        _Color ("Inside colour", Color) = (0.02, 0.02, 0.025, 1)
        [HDR] _EmissionColor ("Glow", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Inside"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _EmissionColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(_Color.rgb + _EmissionColor.rgb, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
