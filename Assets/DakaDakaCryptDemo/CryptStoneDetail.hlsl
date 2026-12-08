// Stone detail for the Faceted Surface shader (crypt environment style, owner 1 Dec 2026: "moss in places, cracks,
// wear, more detail, but through materials, a bump map"). Everything is procedural in the mesh's object space on the
// grit's own pixel grid (18 cells per metre), so it keeps the demo's pixel look and needs no texture or UVs:
//  - relief: a height per pixel cell (a slow undulation, shallow pits, grain) turned into a normal per cell, so the
//    lamps and the held torch pick out the stone's surface;
//  - cracks: kinked hairline segments, one or two pixels wide, in some 0.7 m cells only; dark and sunk;
//  - wear: lighter, flatter patches, more on floors;
//  - moss: green pixel patches where noise allows, favouring faces that look up and the cracks.
// Used only when the material's _StoneDetail is on (the masonry crypt and the mini-map); other scenes are unchanged.
#ifndef CRYPT_STONE_DETAIL_INCLUDED
#define CRYPT_STONE_DETAIL_INCLUDED

float sdHash2(float2 p)
{
    p = frac(p * float2(.1031, .1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

float sdNoise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float a = sdHash2(i), b = sdHash2(i + float2(1, 0)), c = sdHash2(i + float2(0, 1)), d = sdHash2(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// The face's dominant plane: its 2D coordinates and the two tangent axes they run along.
void sdPlane(float3 coord, float3 n, out float2 uv, out float3 tu, out float3 tv)
{
    float3 a = abs(n);
    if (a.x >= a.y && a.x >= a.z) { uv = coord.zy; tu = float3(0, 0, 1); tv = float3(0, 1, 0); }
    else if (a.y >= a.z) { uv = coord.xz; tu = float3(1, 0, 0); tv = float3(0, 0, 1); }
    else { uv = coord.xy; tu = float3(1, 0, 0); tv = float3(0, 1, 0); }
}

// Height of one pixel cell, 0..1.
float sdHeight(float2 cell)
{
    return .55 * sdNoise2(cell / 7.0) + .30 * sdNoise2(cell / 2.5 + 17.3) + .15 * sdHash2(cell + 5.1);
}

float sdSegment(float2 p, float2 a, float2 b)
{
    float2 pa = p - a, ba = b - a;
    float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-6));
    return length(pa - ba * h);
}

// Distance in pixels from a pixel centre (metres) to the nearest crack; a share <density> of the 0.7 m cells hold one.
float sdCrack(float2 p, float density)
{
    const float S = 0.7;
    float2 g = floor(p / S);
    float best = 1e3;
    for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            float2 c = g + float2(i, j);
            if (sdHash2(c * 1.7 + 3.1) > density) continue;
            float2 o = (c + float2(sdHash2(c), sdHash2(c + 9.2))) * S;
            float ang = sdHash2(c + 4.4) * 6.2832;
            float len = S * (0.45 + 0.55 * sdHash2(c + 7.7));
            float2 d = float2(cos(ang), sin(ang)) * len * 0.5;
            float2 m = o + float2(-d.y, d.x) * (sdHash2(c + 2.2) - 0.5) * 0.6;   // a kink
            best = min(best, min(sdSegment(p, o - d, m), sdSegment(p, m, o + d)));
        }
    return best * 18.0;
}

// Relief, cracks, wear and moss on dressed stone: changes the shading normal and the albedo (sRGB, as the shader uses it).
void StoneDetail(float3 coord, inout float3 n, inout float3 albedo, float relief, float cracks, float wearAmount, float mossAmount)
{
    float2 uv; float3 tu, tv;
    sdPlane(coord, n, uv, tu, tv);
    float2 cell = floor(uv * 18.0);
    float2 centre = (cell + 0.5) / 18.0;

    float crack = sdCrack(centre, cracks);
    float inCrack = 1 - smoothstep(0.55, 1.25, crack);
    float h = sdHeight(cell) - inCrack * 0.7;
    float hu = sdHeight(cell + float2(1, 0)) - (1 - smoothstep(0.55, 1.25, sdCrack(centre + float2(1.0 / 18.0, 0), cracks))) * 0.7;
    float hv = sdHeight(cell + float2(0, 1)) - (1 - smoothstep(0.55, 1.25, sdCrack(centre + float2(0, 1.0 / 18.0), cracks))) * 0.7;
    n = normalize(n - ((hu - h) * tu + (hv - h) * tv) * relief);

    float floorish = saturate(n.y * 1.5 - 0.5);
    float wear = smoothstep(.55, .82, sdNoise2(uv * 0.9 + 31.7)) * wearAmount * (0.45 + 0.55 * floorish);
    float grey = dot(albedo, float3(.33, .34, .33));
    albedo = lerp(albedo, grey * float3(1.07, 1.04, 0.98) * 1.2, wear * 0.6);

    albedo *= 1 - inCrack * 0.55;

    // moss in patches (about 1-2 m, broken into pixels at the edge), a little more on faces looking up and in cracks
    float up = saturate(n.y);
    float patchNoise = sdNoise2(uv * 0.5 + 71.3) * 0.6 + sdNoise2(uv * 1.7 + 5.9) * 0.4;
    float moss = smoothstep(0.66, 0.8, patchNoise + up * 0.06 + inCrack * 0.3) * mossAmount;
    moss *= step(sdHash2(cell + 13.7), 0.15 + moss * 0.85);
    float3 mossColour = float3(.25, .33, .15) * (0.85 + 0.3 * sdHash2(cell + 2.9));
    albedo = lerp(albedo, mossColour, saturate(moss));
}

#endif
