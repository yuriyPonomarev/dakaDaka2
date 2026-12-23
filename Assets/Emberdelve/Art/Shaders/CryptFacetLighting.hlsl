#ifndef EMBER_CRYPT_FACET_LIGHTING_INCLUDED
#define EMBER_CRYPT_FACET_LIGHTING_INCLUDED

// Work on the sum of the actual URP lights, before fog. A continuous wash
// across the midtones keeps moving torches from popping between bands.
half3 CryptPaintedLight(half3 lit, half3 faceWS, half3 viewWS, half amount)
{
    half value = dot(max(lit, 0.0h), half3(0.2126h, 0.7152h, 0.0722h));
    half wash = smoothstep(0.002h, 0.085h, value);
    half highlight = smoothstep(0.12h, 0.65h, value);

    // Keep broad planes distinct from the fine detail normal. The slanted
    // faces on mouldings and stair noses pick up a thin, view-dependent accent.
    half plane = dot(faceWS, half3(-0.45h, 0.82h, 0.35h));
    half edge = 1.0h - saturate(dot(faceWS, viewWS));
    half tone = 1.0h + 0.23h * plane + 0.20h * edge * edge;
    half3 tint = lerp(half3(0.96h, 1.04h, 1.15h), half3(1.05h, 1.01h, 0.95h), wash);
    half3 paint = lerp(lit, value.xxx, 0.08h) * tint * tone;
    paint *= lerp(1.80h, 1.10h, wash);
    // Keep specular peaks and true black. No light is added in unlit rooms.
    return lerp(lit, paint, amount * (1.0h - highlight));
}

#endif
