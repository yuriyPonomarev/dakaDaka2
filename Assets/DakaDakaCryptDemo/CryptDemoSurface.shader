// The Processional Crypt study look (vertex-colour albedo, pixel grit, warm/cool lamps, local haze), with the
// lamps, haze pools and light shafts supplied by CryptDemoLamps instead of being written into the shader.
// Vertex colour alpha selects the surface kind: 0 stone, 1 wood, 2 metal, 4 flame, 5 atlas/cloth, 6 skin, 7 glass, 8 textured metal (atlas albedo, metal light).
Shader "DakaDaka/Crypt Demo/Faceted Surface"
{
    Properties
    {
        _Standard ("Atlas or embroidered cloth", 2D) = "white" {}
        _FlameScale ("Flame sway", Float) = 0.40
        [ToggleUI] _StoneDetail ("Stone relief, cracks, wear and moss (CryptStoneDetail.hlsl)", Float) = 0
        _Relief ("Stone relief", Float) = 1.2
        _Cracks ("Share of 0.7 m cells with a crack", Float) = 0.35
        _Wear ("Worn patches", Float) = 0.6
        _Moss ("Moss", Float) = 0.6
        _Speckle ("Facet speckle (normal tilt, FacetSpeckle.hlsl)", Range(0, 2)) = 0.45
        _SpeckleCell ("Speckle cell, in pixels", Range(0.5, 4)) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Standard_ST;
            float _FlameScale;
            float _StoneDetail, _Relief, _Cracks, _Wear, _Moss;
            float _Speckle, _SpeckleCell;
        CBUFFER_END

        float3 bendFlame(float3 pos, float2 uv, float kind, float t)
        {
            if (abs(kind - 4) > .1 || uv.x <= 0) return pos;
            float h = uv.x;
            float seed = uv.y;
            float scale = _FlameScale;
            pos.x += scale*h*h*(.18*sin(t*6.1+seed) + .085*sin(t*10.4+seed*1.6+h*2));
            pos.y += scale*h*(.11*sin(t*8.4+seed) + .067*sin(t*4.3+seed*1.9+h));
            pos.z += scale*h*h*.095*sin(t*5.7+seed+h);
            return pos;
        }
        ENDHLSL

        Pass
        {
            Name "Surface"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            TEXTURE2D(_Standard);
            SAMPLER(sampler_Standard);
            #include "CryptStoneDetail.hlsl"
            #include "Assets/Emberdelve/Art/Shaders/FacetSpeckle.hlsl"

            #define LAMPS 64
            #define POOLS 8
            #define SHAFTS 4
            #define FOGS 6
            float4 _CryptLamp64Pos[LAMPS];   // xyz position, w falloff
            float4 _CryptLamp64Tint[LAMPS];  // rgb tint, w flicker seed (0 = steady)
            float4 _CryptLamp64Min[LAMPS];   // influence box
            float4 _CryptLamp64Max[LAMPS];
            float _CryptLampCount;
            float4 _CryptPoolPos[POOLS];   // xyz centre, w flicker seed
            float4 _CryptPoolRadii[POOLS]; // xyz radii, w strength
            float _CryptPoolCount;
            float4 _CryptShaftPos[SHAFTS];   // xyz centre
            float4 _CryptShaftRadii[SHAFTS]; // xyz radii, w strength
            float4 _CryptShaftSlope[SHAFTS]; // xy = rise per metre along x and z
            float _CryptShaftCount;
            float4 _CryptFogPos[FOGS];   // xyz centre, w drift seed (0 = still)
            float4 _CryptFogRadii[FOGS]; // xyz radii, w density
            float _CryptFogCount;        // dense cool fog banks (mini-map); 0 in the older demo scenes
            float _CryptTorch;

            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; float3 rest:TEXCOORD1; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 color:COLOR; float2 uv:TEXCOORD2; float3 local:TEXCOORD3; float3 rest:TEXCOORD4; };

            float3 sampleStandard(float2 uv)
            {
                float3 c = SAMPLE_TEXTURE2D(_Standard, sampler_Standard, uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = LinearToSRGB(c);
                #endif
                return c;
            }

            float hashCell(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float pulse(float t, float seed)
            {
                return .97 + .055*sin(5.8*t+seed) + .032*sin(11.3*t+seed*1.7) + .021*sin(18.1*t+seed*.81);
            }

            // Reach (owner, 30 Nov): light carries further while the near pool stays about as bright as before, so the
            // gain drops as the falloff softens. Held torch: same at 1 m, +40 % at 3 m, +55 % at 5 m. Room lamps: about
            // 1.3x the reach. Shared with CryptParticle.shader / CryptDemoSurface.shader.
            #define LAMP_REACH .6
            #define LAMP_GAIN .85
            #define TORCH_FALLOFF .25
            #define TORCH_GAIN .75
            float3 lamp(float3 p, float3 n, float3 source, float3 tint, float falloff)
            {
                float3 d = source-p;
                return tint * (.065 + .935*saturate(dot(n,normalize(d)))) / (1 + dot(d,d)*falloff*LAMP_REACH);
            }

            // Integral of a parabolic density inside an ellipsoid, clipped at the opaque fragment.
            float opticalDepth(float3 offset, float3 ray, float nearLimit, float farLimit)
            {
                float a = max(dot(ray, ray), 1e-6);
                float mid = -dot(offset, ray) / a;
                float3 closest = offset + mid * ray;
                float top = saturate(1 - dot(closest, closest));
                float radius = sqrt(top / a);
                float lo = clamp(nearLimit - mid, -radius, radius);
                float hi = clamp(farLimit - mid, -radius, radius);
                return max(0, (hi-lo) * (top - a * (lo*lo + lo*hi + hi*hi) / 3));
            }

            float pool(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii)
            {
                return opticalDepth((eye-centre)/radii, ray/radii, 0, farLimit);
            }

            // smooth 3D value noise for the fog's clumps
            float vnoise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                float a = lerp(hashCell(i), hashCell(i+float3(1,0,0)), f.x), b = lerp(hashCell(i+float3(0,1,0)), hashCell(i+float3(1,1,0)), f.x);
                float c = lerp(hashCell(i+float3(0,0,1)), hashCell(i+float3(1,0,1)), f.x), d = lerp(hashCell(i+float3(0,1,1)), hashCell(i+float3(1,1,1)), f.x);
                return lerp(lerp(a,b,f.y), lerp(c,d,f.y), f.z);
            }

            // A fog bank: the pool's optical depth, broken into big drifting clumps (~1.5-2 m) by noise sampled where the
            // ray passes the bank's densest point, so neighbouring rays see different clumps and clear gaps between them.
            float fogBank(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii, float seed, float t)
            {
                float3 offset = (eye-centre)/radii, r = ray/radii;
                float depth = opticalDepth(offset, r, 0, farLimit);
                if (depth <= 0) return 0;
                float mid = clamp(-dot(offset, r) / max(dot(r, r), 1e-6), 0, farLimit);
                float3 q = eye + ray*mid;
                float3 flow = float3(.21, .05, .16) * t + seed * 7.3;
                float n = .65*vnoise(q/1.9 + flow) + .35*vnoise(q/0.95 - flow*1.3);
                return depth * saturate(n*2.1 - .55) * 1.6;
            }

            float shaft(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii, float2 slope)
            {
                float3 offset = eye-centre;
                offset.y -= dot(offset.xz,slope);
                ray.y -= dot(ray.xz,slope);
                return opticalDepth(offset/radii,ray/radii,0,farLimit);
            }

            float3 surface(Pixel p, float3 eyePos, float3 torchPos, float3 flamePos, float t)
            {
                float3 n = normalize(p.normal);
                float kind = round(p.color.a*10);
                // facet speckle (owner, 8 Dec 2026), as on the low-poly characters: cells of the rest position where the mesh
                // carries one in TEXCOORD1 (skinned low-poly bodies), else of the object position (static meshes; a missing
                // channel reads as zero). Not on flames (kind 4).
                float3 speckleAt = max(length(ddx(p.rest)), length(ddy(p.rest))) > 1e-7 ? p.rest : p.local;
                n = EmberFacetSpeckle(n, speckleAt, kind == 4 ? 0 : _Speckle, _SpeckleCell);
                float2 dampOffset = p.uv - 16.0;
                float damp = abs(p.color.a * 255.0 - 1.0) < 0.25 ? 1.0 - smoothstep(.18, 1.0, dot(dampOffset, dampOffset)) : 0.0;
                float3 albedo = p.color.rgb;
                float3 coord = p.local;
                if (kind == 0) {
                    float3 cells = floor(coord*18);
                    float worn = hashCell(floor(cells/4));
                    float grit = hashCell(cells);
                    albedo *= .72 + .22*worn + .16*grit + .11*hashCell(floor(cells/11));
                    albedo *= lerp(float3(.85,.92,.97),float3(1.06,1,.90),worn);
                    albedo += .033*step(.91,grit) - .025*step(.94,hashCell(cells+9));
                    if (_StoneDetail > .5 && p.uv.y > .5) StoneDetail(coord, n, albedo, _Relief, _Cracks, _Wear, _Moss);
                    albedo *= 1.0 - .28 * damp;
                }
                if (kind == 1) albedo *= .80+.22*hashCell(floor(coord*float3(22,7,32)));
                float3 viewDir = normalize(eyePos-p.world);
                float3 towardTorch = normalize(torchPos-p.world);
                float flicker = pulse(t,1.3);
                float3 light = float3(.162,.196,.233)*(.84+.16*n.y);
                light += _CryptTorch * lamp(p.world,n,torchPos,float3(1.51,.94,.59)*TORCH_GAIN*flicker,TORCH_FALLOFF/LAMP_REACH);
                int count = (int)min(_CryptLampCount, LAMPS);
                for (int i = 0; i < count; i++)
                {
                    float3 edge = min(p.world - _CryptLamp64Min[i].xyz, _CryptLamp64Max[i].xyz - p.world);
                    float inside = saturate(min(edge.x, min(edge.y, edge.z)) / .35);
                    if (inside <= 0) continue;
                    float seed = _CryptLamp64Tint[i].w;
                    float beat = seed > 0 ? pulse(t, seed) : 1;
                    light += inside * lamp(p.world, n, _CryptLamp64Pos[i].xyz, _CryptLamp64Tint[i].rgb*beat*LAMP_GAIN, _CryptLamp64Pos[i].w);
                }
                if (kind == 2 || kind == 8) {
                    float pit = hashCell(floor(coord*100));
                    if (kind == 2) albedo *= .83+.19*pit+.08*hashCell(floor(coord*28));   // textured metal carries its own pits
                    light += _CryptTorch*float3(.47,.32,.20)*pow(saturate(dot(n,normalize(viewDir+towardTorch))),14)*flicker;
                    light += float3(.14,.20,.26)*saturate(n.y+.24);
                    light += float3(.16,.22,.24)*pow(1-saturate(dot(n,viewDir)),3);
                }
                if (kind == 5 || kind == 8) albedo *= sampleStandard(p.uv);
                if (kind == 6) {
                    float bounce = saturate(dot(n, normalize(viewDir + float3(-.25,.65,0))));
                    light = float3(.30,.29,.30) + light*.65 + float3(.30,.23,.205)*bounce;
                    float pores = hashCell(floor(coord*360));
                    albedo *= .982+.03*pores;
                }
                float3 rgb = albedo*light;
                if (damp > 0)
                    rgb += .05 * damp * _CryptTorch * float3(1,.77,.58) * flicker * pow(saturate(dot(n,normalize(viewDir+towardTorch))),36) / (1 + dot(torchPos-p.world,torchPos-p.world));
                if (kind == 4) {
                    float heat = p.uv.x;
                    rgb = lerp(float3(1,.90,.49),albedo*float3(1,.86,.68),smoothstep(.05,.85,heat));
                    rgb *= .985+.015*sin(t*9+p.uv.y);
                }
                if (kind == 7) {
                    float across = coord.x;
                    float height = coord.y;
                    float pane = hashCell(float3(floor((across+.46)/.23),floor((height+.02)/.50),2));
                    float wave = .5+.5*sin(across*18.0+height*7.0);
                    float glass = .69+.17*pane+.06*wave+.08*hashCell(floor(coord*19));
                    rgb = albedo*lerp(float3(.75,1.07,1.18),float3(1.06,1.04,.83),pane)*glass;
                }

                float3 segment = p.world-eyePos;
                float distanceToSurface = length(segment);
                float3 ray = segment/max(.0001,distanceToSurface);
                float warm = _CryptTorch * pool(eyePos,ray,distanceToSurface,flamePos,float3(.32,.40,.32))*.28*flicker;
                int pools = (int)min(_CryptPoolCount, POOLS);
                for (int j = 0; j < pools; j++)
                    warm += pool(eyePos,ray,distanceToSurface,_CryptPoolPos[j].xyz,_CryptPoolRadii[j].xyz)*_CryptPoolRadii[j].w*pulse(t,_CryptPoolPos[j].w);
                float cool = 0;
                int shafts = (int)min(_CryptShaftCount, SHAFTS);
                for (int k = 0; k < shafts; k++)
                    cool += shaft(eyePos,ray,distanceToSurface,_CryptShaftPos[k].xyz,_CryptShaftRadii[k].xyz,_CryptShaftSlope[k].xy)*_CryptShaftRadii[k].w;
                // dense bluish fog banks: they hide what is behind them and glow faintly cold; each drifts slowly
                float fog = 0;
                int fogs = (int)min(_CryptFogCount, FOGS);
                for (int f = 0; f < fogs; f++)
                {
                    float seed = _CryptFogPos[f].w;
                    float3 drift = seed > 0 ? float3(sin(t*.11+seed*3.1), 0, cos(t*.09+seed*1.7)) * .35 : 0;
                    fog += fogBank(eyePos,ray,distanceToSurface,_CryptFogPos[f].xyz+drift,_CryptFogRadii[f].xyz,seed,seed > 0 ? t : 0)*_CryptFogRadii[f].w;
                }
                float mist = min(distanceToSurface,22)*.013;
                return rgb*exp2(-1.443*(mist+warm+cool+fog))
                    + float3(.095,.139,.175)*(1-exp2(-1.443*mist))
                    + float3(.96,.49,.19)*(1-exp2(-1.443*warm))
                    + float3(.40,.73,.87)*(1-exp2(-1.443*cool))
                    + float3(.30,.45,.58)*(1-exp2(-1.443*fog));
            }

            Pixel vert(Input v)
            {
                Pixel p;
                p.local = bendFlame(v.vertex.xyz,v.uv,round(v.color.a*10),_Time.y);
                p.world = TransformObjectToWorld(p.local);
                p.pos = TransformWorldToHClip(p.world);
                p.normal = TransformObjectToWorldNormal(v.normal);
                p.color = v.color;
                p.uv = v.uv;
                p.rest = v.rest;
                return p;
            }

            float4 frag(Pixel p):SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 flame = eye-0.37779247*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.609*UNITY_MATRIX_V[2].xyz;
                // The flame is 0.6 m ahead of the eye, further than the player's body lets the eye come to a wall.
                // Lighting from there left a wall faced at arm's length unlit, so the lamp sits nearer the eye.
                float3 torch = eye-0.30*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.26*UNITY_MATRIX_V[2].xyz;
                float3 rgb = saturate(surface(p,eye,torch,flame,_Time.y));
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return float4(rgb,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Input { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            float4 vert(Input v):SV_POSITION
            {
                return TransformObjectToHClip(bendFlame(v.vertex.xyz,v.uv,round(v.color.a*10),_Time.y));
            }
            half4 frag():SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Pixel { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; };
            Pixel vert(Input v)
            {
                Pixel p;
                p.pos = TransformObjectToHClip(bendFlame(v.vertex.xyz,v.uv,round(v.color.a*10),_Time.y));
                p.normal = TransformObjectToWorldNormal(v.normal);
                return p;
            }
            half4 frag(Pixel p):SV_Target { return half4(normalize(p.normal), 0); }
            ENDHLSL
        }
    }
}
