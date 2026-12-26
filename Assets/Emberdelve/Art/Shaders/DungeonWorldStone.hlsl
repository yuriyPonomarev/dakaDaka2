#ifndef EMBER_DUNGEON_WORLD_STONE_INCLUDED
#define EMBER_DUNGEON_WORLD_STONE_INCLUDED

// Triplanar stone shared by the crypt floors. Relief may offset the projection
// before sampling, but the maps, normal basis and base PBR response stay identical.
struct StoneProjection
{
    float2 uvX, uvY, uvZ;
    float3 weight, axisSign;
};
StoneProjection StoneProject(float3 positionWS, float3 normalWS)
{
    StoneProjection p;
    float3 world = GetAbsolutePositionWS(positionWS) * max(_WorldTiling, 0.0001);
    p.axisSign = step(0.0, normalWS) * 2.0 - 1.0;
    // Right-handed bases, including negative faces. U cross V is the signed projection axis.
    p.uvX = float2(-p.axisSign.x * world.z, world.y);
    p.uvY = float2(world.x, -p.axisSign.y * world.z);
    p.uvZ = float2(p.axisSign.z * world.x, world.y);
    p.weight = normalWS * normalWS;
    p.weight *= p.weight;
    p.weight /= max(dot(p.weight, float3(1,1,1)), 0.0001);
    return p;
}
half3 StoneNormal(StoneProjection p, float3 geometricNormal, float bumpScale, float amount)
{
    float3 nx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, p.uvX), bumpScale);
    float3 ny = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, p.uvY), bumpScale);
    float3 nz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, p.uvZ), bumpScale);
    // Blend surface slopes rather than projection-axis normals. A flat normal texture returns
    // the exact geometric normal even on bevels; projecting slopes onto its tangent plane
    // also prevents a blended perturbation from flipping into the back-facing hemisphere.
    float3 slopeX = float3(0, nx.y, -p.axisSign.x * nx.x) / max(nx.z, 0.2);
    float3 slopeY = float3(ny.x, 0, -p.axisSign.y * ny.y) / max(ny.z, 0.2);
    float3 slopeZ = float3(p.axisSign.z * nz.x, nz.y, 0) / max(nz.z, 0.2);
    float3 slope = slopeX * p.weight.x + slopeY * p.weight.y + slopeZ * p.weight.z;
    slope -= geometricNormal * dot(geometricNormal, slope);
    return normalize(geometricNormal + slope * amount);
}
void SampleWorldStone(StoneProjection p, float3 world, float noise, out SurfaceData surface,
                      out half3 albedo, out half occlusion)
{
    albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uvX).rgb * p.weight.x
                 + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uvY).rgb * p.weight.y
                 + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uvZ).rgb * p.weight.z;
    half4 metal = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, p.uvX) * p.weight.x
                + SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, p.uvY) * p.weight.y
                + SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, p.uvZ) * p.weight.z;
    occlusion = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, p.uvX).g * p.weight.x
                   + SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, p.uvY).g * p.weight.y
                   + SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, p.uvZ).g * p.weight.z;
    float broad = sin(dot(world, float3(0.17, 0.11, 0.13)))
                * sin(dot(world, float3(-0.07, 0.19, 0.09)) + 1.37);
    surface = (SurfaceData)0;
    surface.albedo = albedo * _BaseColor.rgb * (1.0 + broad * saturate(_MacroVariation) * noise);
    surface.metallic = saturate(metal.r);
    surface.smoothness = saturate(metal.a * _Smoothness);
}

#endif
