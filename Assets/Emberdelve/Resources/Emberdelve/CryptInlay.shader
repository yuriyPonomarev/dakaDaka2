Shader "Emberdelve/Crypt Inlay"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        struct Input { float4 position:POSITION; float3 normal:NORMAL; half4 color:COLOR; };
        struct Output { float4 position:SV_POSITION; float3 normal:TEXCOORD0; half4 color:COLOR; };
        Output Vert(Input i)
        {
            Output o;
            o.position = TransformObjectToHClip(i.position.xyz);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.color = i.color;
            return o;
        }
        half4 Frag(Output i):SV_Target { return half4(i.color.rgb,1); }
        ENDHLSL
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 Depth(Output i, bool front : SV_IsFrontFace):SV_Target
            {
                float3 n = normalize(i.normal) * (front ? 1 : -1);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * .5 + .5)),0);
                #else
                    return half4(n,0);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
