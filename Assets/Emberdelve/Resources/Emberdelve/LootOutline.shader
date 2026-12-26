Shader "Hidden/Emberdelve/LootOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float4 MaskVertex(float3 positionOS : POSITION) : SV_POSITION
        {
            return TransformObjectToHClip(positionOS);
        }

        half2 MaskFragment() : SV_Target { return half2(1, 1); }
        ENDHLSL

        Pass
        {
            Name "Visible silhouette"
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            ENDHLSL
        }

        // Fill only the exclusion channel behind the bow, hands or other foreground geometry.
        // Hidden surfaces must never contribute light to the red channel.
        Pass
        {
            Name "Occluded interior"
            ZTest Greater
            ColorMask G
            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            ENDHLSL
        }

        Pass
        {
            Name "Outer edge"
            Cull Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Edge
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half Coverage(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).r;
            }

            half4 Edge(Varyings input) : SV_Target
            {
                // Screen coordinates keep the mask aligned even for offscreen camera targets.
                float2 pixel = _BlitTexture_TexelSize.xy;
                float2 uv = input.positionCS.xy * pixel;
                float2 r = pixel * clamp(_ScaledScreenParams.y / 540.0, 1.5, 2.5);
                half rim = max(max(Coverage(uv + float2(r.x, 0)), Coverage(uv - float2(r.x, 0))),
                               max(Coverage(uv + float2(0, r.y)), Coverage(uv - float2(0, r.y))));
                r *= 0.7071;
                rim = max(rim, max(max(Coverage(uv + r), Coverage(uv - r)),
                                   max(Coverage(uv + float2(r.x, -r.y)), Coverage(uv - float2(r.x, -r.y)))));
                half interior = LOAD_TEXTURE2D_X(_BlitTexture, int2(input.positionCS.xy)).g;
                return half4(1.0, 0.64, 0.20, rim * (1.0 - interior) * 0.94);
            }
            ENDHLSL
        }
    }
}
