// Facet speckle (owner, 7-8 Dec 2026): the fine grain the owner liked on the low-poly hands and weapons, made on
// purpose. Each cell of a surface-fixed coordinate tilts the normal at random. The cell is a pixel multiple
// (cellPixels) on screen: powers of two of the coordinate, the two nearest levels blended, so the grain keeps its
// on-screen size at every distance and stays on the surface when the camera or the body moves. Surfaces seen nearly
// edge-on (pixel footprint stretched past 2:1) lose it gradually, gone at 4:1.
// coord must be fixed to the surface: a rest position (LowPolyCharacter TEXCOORD1), the object position of a static
// mesh, or the UV (skinned meshes). Where coord has no screen derivative (no UVs) the normal is left alone.
// Default look: strength 0.45, cellPixels 2 (calibrated against 4000 m float noise, then reduced by the owner).
#ifndef EMBER_FACET_SPECKLE_INCLUDED
#define EMBER_FACET_SPECKLE_INCLUDED

float EmberSpeckleHash(float3 p)
{
    p = frac(p * .1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

// n: unit normal on the side being shaded. Returns the tilted unit normal.
float3 EmberFacetSpeckle(float3 n, float3 coord, float strength, float cellPixels)
{
    // The pixel's footprint on the surface: the screen derivatives of coord span a parallelogram; its square root area
    // sets the cell (so a cell is about cellPixels across on screen in the mean), its elongation (anisotropy) fades the
    // speckle out on surfaces seen edge-on, where any surface-fixed cell is a long streak on screen (floors far ahead).
    float3 a = ddx(coord), b = ddy(coord);
    float e = dot(a, a), g = dot(b, b), f = dot(a, b);
    float area = sqrt(max(e * g - f * f, 0));                     // |a x b|
    float spread = sqrt((e - g) * (e - g) + 4 * f * f);
    float aniso = sqrt((e + g + spread) / max(e + g - spread, 1e-20));
    float footprint = sqrt(area);
    float cellLevel = log2(max(footprint, 1e-7) * cellPixels);
    float level0 = floor(cellLevel), levelBlend = cellLevel - level0;
    float3 cell0 = floor(coord / exp2(level0)), cell1 = floor(coord / exp2(level0 + 1));
    float3 tilt = lerp(float3(EmberSpeckleHash(cell0), EmberSpeckleHash(cell0 + 19.19), EmberSpeckleHash(cell0 + 47.47)),
                       float3(EmberSpeckleHash(cell1), EmberSpeckleHash(cell1 + 19.19), EmberSpeckleHash(cell1 + 47.47)), levelBlend) * 2 - 1;
    tilt /= sqrt(levelBlend * levelBlend + (1 - levelBlend) * (1 - levelBlend));   // the blend keeps the spread
    tilt -= n * dot(tilt, n);
    float weight = strength * (footprint > 1e-7 ? 1.0 : 0.0) * saturate((4 - aniso) * .5);   // full to 2:1, none from 4:1
    return normalize(n + weight * tilt);
}

// The surface coordinate of the Lit Speckle passes: a mesh may carry its own in UV3, a rest position (xyz, w = 2; written by
// Emberdelve.Player.SpeckleSurface), where its texture UV is stretched (the procedural bow wraps the whole texture round a limb a
// few centimetres across, and that stretch fades the speckle out as if the surface were seen edge-on, 8 Dec 2026). Otherwise
// the texture UV. A mesh without UV3 reads w 0 (or 1), so it keeps the UV.
float3 EmberSpeckleCoord(float4 rest, float2 uv)
{
    return rest.w > 1.5 ? rest.xyz : float3(uv, 0);
}

#endif
