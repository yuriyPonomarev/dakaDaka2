#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

struct SurfaceDepth
{
    float4 positionCS : SV_POSITION;
    float3 normalWS : TEXCOORD0;
};

SurfaceDepth DepthVertex(float3 p:POSITION, float3 n:NORMAL)
{
    SurfaceDepth o;
    o.positionCS = TransformObjectToHClip(p);
    o.normalWS = TransformObjectToWorldNormal(n);
    return o;
}

float3 _LightDirection;
float4 ShadowVertex(float3 p:POSITION, float3 n:NORMAL):SV_POSITION
{
    float3 world = ApplyShadowBias(TransformObjectToWorld(p), TransformObjectToWorldNormal(n), _LightDirection);
    return ApplyShadowClamping(TransformWorldToHClip(world));
}

half4 DepthFragment():SV_Target { return 0; }

half4 NormalFragment(SurfaceDepth i):SV_Target
{
    float3 normal = normalize(i.normalWS);
    #ifdef _GBUFFER_NORMALS_OCT
        float2 oct = PackNormalOctQuadEncode(normal);
        return half4(PackFloat2To888(saturate(oct*.5+.5)),0);
    #else
        return half4(normal,0);
    #endif
}
