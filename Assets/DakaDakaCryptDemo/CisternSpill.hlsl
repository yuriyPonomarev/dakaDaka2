// The same shoreline bounds both the transparent surface and the caustics on the floor.
// Zero radii keep the original walled pool in Cistern.
float4 _Spill;
float SpillMask(float2 p)
{
    if (_Spill.z <= 0) return 1;
    float2 uv = (p - _Spill.xy) / _Spill.zw;
    float shore = length(uv) + .08*sin(p.y*4+p.x*2) + .052*sin(p.x*7-p.y*3)
        + .035*sin(p.x*13+p.y*11) + .016*sin(dot(p,float2(39,23)));
    return 1 - smoothstep(.74,.97,shore);
}
