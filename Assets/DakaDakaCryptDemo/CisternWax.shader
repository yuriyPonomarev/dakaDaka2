Shader "DakaDaka/Cistern/Wax"
{
    Properties
    {
        _ScatterAmount ("Subsurface", Range(0,1)) = 1
        _RimAmount ("Fresnel", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _ScatterAmount, _RimAmount;
            struct V { float4 clip:SV_POSITION; float3 p:TEXCOORD0; float3 normal:TEXCOORD1; };
            V Vert(float3 p:POSITION,float3 n:NORMAL)
            {
                V o;
                o.p=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.p);
                o.normal=TransformObjectToWorldNormal(n);
                return o;
            }
            float4 Frag(V i):SV_Target
            {
                float3 n=normalize(i.normal),v=GetWorldSpaceNormalizeViewDir(i.p);
                float3 top=TransformObjectToWorld(float3(0,1,0));
                // Approximate diffusion from the wick through wax. Two exponential lobes
                // represent shallow and deep scatter with different RGB mean free paths.
                float r=distance(i.p,top);
                float3 d=r/float3(.062,.035,.021);
                float3 scatter=.25*exp(-d)+.75*exp(-d/3);
                float rim=pow(1-saturate(dot(n,v)),4);
                float3 wax=float3(.23,.135,.062)*(.55+.45*n.y);
                return float4(wax+_ScatterAmount*scatter*float3(2.4,1.05,.32)+_RimAmount*rim*float3(.4,.23,.09),1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment DepthFragment
            #include "CisternDepth.hlsl"
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #include "CisternDepth.hlsl"
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment NormalFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "CisternDepth.hlsl"
            ENDHLSL
        }
    }
}
