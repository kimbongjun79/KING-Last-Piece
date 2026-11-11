// A fading white afterimage of the King: additive, brightest at the silhouette's edge (fresnel) and faint inside.
Shader "KingLastPiece/Afterimage"
{
    Properties
    {
        [HDR] _Color ("Colour (alpha = fade)", Color) = (1.2, 1.25, 1.4, 0.5)
        _Rim ("Edge power", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Afterimage"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Rim;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float nv = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float edge = pow(1.0 - nv, _Rim);
                return half4(_Color.rgb, saturate((0.18 + 0.82 * edge) * _Color.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
