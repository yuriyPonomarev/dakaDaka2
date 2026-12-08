// Low-poly player characters (EmberdelveLowPolyClassVisuals). The look of "DakaDaka/Crypt Demo/Faceted Surface" for a
// skinned mesh: vertex-colour albedo (rgb in the crypt convention, i.e. sRGB-encoded), vertex-colour alpha = surface
// kind / 10 (1 wood, 2 metal, 5 cloth and leather, 6 skin), flat facets, the CryptDemoLamps lamps, torch and haze.
// What differs from the crypt shader, and why this file exists:
//   * the grain is keyed to the REST position (TEXCOORD1), not to the object-space position, which on a
//     SkinnedMeshRenderer is the skinned position and makes the grain swim while the character moves;
//   * the facet normal comes from screen derivatives of the world position, so facets stay flat under skinning;
//   * URP main light, additional lights and their shadows are added, and the mesh casts shadows, so the character
//     is also lit in scenes that have no CryptDemoLamps (there the crypt ambient, torch, lamps and haze are off).
Shader "DakaDaka/Low Poly Character"
{
    Properties
    {
        _Grain ("Grain strength", Range(0, 2)) = 1
        _UrpLight ("URP light gain", Range(0, 2)) = 1
        _Speckle ("Facet speckle (normal tilt)", Range(0, 2)) = 0.45
        _SpeckleCell ("Speckle cell, in pixels", Range(0.5, 4)) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Grain;
            float _UrpLight;
            float _Speckle;
            float _SpeckleCell;
        CBUFFER_END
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define LP_LAMPS 64
            #define LP_POOLS 8
            #define LP_SHAFTS 4
            #define LP_FOGS 6
            // globals of CryptDemoLamps (same names and layout as CryptDemoSurface.shader); all zero without it
            float4 _CryptLamp64Pos[LP_LAMPS];
            float4 _CryptLamp64Tint[LP_LAMPS];
            float4 _CryptLamp64Min[LP_LAMPS];
            float4 _CryptLamp64Max[LP_LAMPS];
            float _CryptLampCount;
            float4 _CryptPoolPos[LP_POOLS];
            float4 _CryptPoolRadii[LP_POOLS];
            float _CryptPoolCount;
            float4 _CryptShaftPos[LP_SHAFTS];
            float4 _CryptShaftRadii[LP_SHAFTS];
            float4 _CryptShaftSlope[LP_SHAFTS];
            float _CryptShaftCount;
            float4 _CryptFogPos[LP_FOGS];
            float4 _CryptFogRadii[LP_FOGS];
            float _CryptFogCount;
            float _CryptTorch;

            struct LpInput { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 rest:TEXCOORD1; };
            struct LpPixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 color:COLOR; float3 rest:TEXCOORD2; };

            float lpHash(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float lpPulse(float t, float seed)
            {
                return .97 + .055*sin(5.8*t+seed) + .032*sin(11.3*t+seed*1.7) + .021*sin(18.1*t+seed*.81);
            }

            // the crypt shader's reach and gain constants
            #define LP_LAMP_REACH .6
            #define LP_LAMP_GAIN .85
            #define LP_TORCH_FALLOFF .25
            #define LP_TORCH_GAIN .75
            float3 lpLamp(float3 p, float3 n, float3 source, float3 tint, float falloff)
            {
                float3 d = source-p;
                return tint * (.065 + .935*saturate(dot(n,normalize(d)))) / (1 + dot(d,d)*falloff*LP_LAMP_REACH);
            }

            float lpDepth(float3 offset, float3 ray, float nearLimit, float farLimit)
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

            float lpPool(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii)
            {
                return lpDepth((eye-centre)/radii, ray/radii, 0, farLimit);
            }

            float lpNoise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                float a = lerp(lpHash(i), lpHash(i+float3(1,0,0)), f.x), b = lerp(lpHash(i+float3(0,1,0)), lpHash(i+float3(1,1,0)), f.x);
                float c = lerp(lpHash(i+float3(0,0,1)), lpHash(i+float3(1,0,1)), f.x), d = lerp(lpHash(i+float3(0,1,1)), lpHash(i+float3(1,1,1)), f.x);
                return lerp(lerp(a,b,f.y), lerp(c,d,f.y), f.z);
            }

            float lpFogBank(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii, float seed, float t)
            {
                float3 offset = (eye-centre)/radii, r = ray/radii;
                float depth = lpDepth(offset, r, 0, farLimit);
                if (depth <= 0) return 0;
                float mid = clamp(-dot(offset, r) / max(dot(r, r), 1e-6), 0, farLimit);
                float3 q = eye + ray*mid;
                float3 flow = float3(.21, .05, .16) * t + seed * 7.3;
                float n = .65*lpNoise(q/1.9 + flow) + .35*lpNoise(q/0.95 - flow*1.3);
                return depth * saturate(n*2.1 - .55) * 1.6;
            }

            float lpShaft(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii, float2 slope)
            {
                float3 offset = eye-centre;
                offset.y -= dot(offset.xz,slope);
                ray.y -= dot(ray.xz,slope);
                return lpDepth(offset/radii,ray/radii,0,farLimit);
            }

            LpPixel vert(LpInput v)
            {
                LpPixel p;
                p.world = TransformObjectToWorld(v.vertex.xyz);
                p.pos = TransformWorldToHClip(p.world);
                p.normal = TransformObjectToWorldNormal(v.normal);
                p.color = v.color;
                p.rest = v.rest;
                return p;
            }

            float4 frag(LpPixel p, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float t = _Time.y;
                float3 eyePos = GetCameraPositionWS();
                float3 flamePos = eyePos-0.37779247*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.609*UNITY_MATRIX_V[2].xyz;
                float3 torchPos = eyePos-0.30*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.26*UNITY_MATRIX_V[2].xyz;

                // flat facet normal: from the triangle itself, turned to the outward side the vertex normal names,
                // then towards the viewer on back faces (the garments are open shells, drawn two-sided)
                float3 n = cross(ddy(p.world), ddx(p.world));
                float len2 = dot(n, n);
                n = len2 > 1e-20 ? n * rsqrt(len2) : normalize(p.normal);
                if (dot(n, p.normal) < 0) n = -n;

                // speckle: the per-pixel facet tilt the preview renders get from float precision 4 km out (owner liked it,
                // 7 Dec), made deliberate and stable. Each cell of the rest position, about _SpeckleCell pixels across, tilts
                // the normal at random; cell sizes are powers of two with the two nearest blended, so the dots stay on the
                // surface while the camera and the character move. Meshes without a rest position (TEXCOORD1 constant) get none.
                float restPixel = max(length(ddx(p.rest)), length(ddy(p.rest)));
                float cellLevel = log2(max(restPixel, 1e-7) * _SpeckleCell);
                float level0 = floor(cellLevel), levelBlend = cellLevel - level0;
                float3 cell0 = floor(p.rest / exp2(level0)), cell1 = floor(p.rest / exp2(level0 + 1));
                float3 tilt = lerp(float3(lpHash(cell0), lpHash(cell0 + 19.19), lpHash(cell0 + 47.47)),
                                   float3(lpHash(cell1), lpHash(cell1 + 19.19), lpHash(cell1 + 47.47)), levelBlend) * 2 - 1;
                tilt /= sqrt(levelBlend*levelBlend + (1-levelBlend)*(1-levelBlend));   // the blend keeps the spread
                tilt -= n * dot(tilt, n);
                n = normalize(n + _Speckle * (restPixel > 1e-7 ? 1.0 : 0.0) * tilt);
                n *= IS_FRONT_VFACE(face, 1.0, -1.0);

                float kind = round(p.color.a*10);
                float3 albedo = p.color.rgb;     // sRGB-encoded, as in the crypt shader
                float3 coord = p.rest;           // rest position: the grain stays on the surface
                float3 viewDir = normalize(eyePos-p.world);
                float crypt = (_CryptLampCount > .5 || _CryptTorch > .001) ? 1.0 : 0.0;

                // crypt lamps, as in CryptDemoSurface.shader
                float3 towardTorch = normalize(torchPos-p.world);
                float flicker = lpPulse(t,1.3);
                float3 light = float3(.162,.196,.233)*(.84+.16*n.y);
                light += _CryptTorch * lpLamp(p.world,n,torchPos,float3(1.51,.94,.59)*LP_TORCH_GAIN*flicker,LP_TORCH_FALLOFF/LP_LAMP_REACH);
                int count = (int)min(_CryptLampCount, LP_LAMPS);
                for (int i = 0; i < count; i++)
                {
                    float3 edge = min(p.world - _CryptLamp64Min[i].xyz, _CryptLamp64Max[i].xyz - p.world);
                    float inside = saturate(min(edge.x, min(edge.y, edge.z)) / .35);
                    if (inside <= 0) continue;
                    float seed = _CryptLamp64Tint[i].w;
                    float beat = seed > 0 ? lpPulse(t, seed) : 1;
                    light += inside * lpLamp(p.world, n, _CryptLamp64Pos[i].xyz, _CryptLamp64Tint[i].rgb*beat*LP_LAMP_GAIN, _CryptLamp64Pos[i].w);
                }
                float3 sheen = 0;   // view-dependent metal terms, also used with the URP lights
                if (kind == 2) {
                    float pit = lpHash(floor(coord*100));
                    albedo *= lerp(1, .83+.19*pit+.08*lpHash(floor(coord*28)), _Grain);
                    light += _CryptTorch*float3(.47,.32,.20)*pow(saturate(dot(n,normalize(viewDir+towardTorch))),14)*flicker;
                    sheen = float3(.14,.20,.26)*saturate(n.y+.24) + float3(.16,.22,.24)*pow(1-saturate(dot(n,viewDir)),3);
                    light += sheen;
                }
                if (kind == 1) {
                    // wood (weapon hafts and stocks), as CryptDemoSurface.shader: cells long along the rest y, the part's grain axis
                    albedo *= lerp(1, .80+.22*lpHash(floor(coord*float3(22,7,32))), _Grain);
                }
                if (kind == 5) {
                    // woven cloth and leather: a coarse weave the crypt shader takes from its atlas
                    albedo *= lerp(1, .93+.10*lpHash(floor(coord*140))+.05*lpHash(floor(coord*23)), _Grain);
                }
                if (kind == 6) {
                    float bounce = saturate(dot(n, normalize(viewDir + float3(-.25,.65,0))));
                    light = float3(.30,.29,.30) + light*.65 + float3(.30,.23,.205)*bounce;
                    albedo *= lerp(1, .982+.03*lpHash(floor(coord*360)), _Grain);
                }
                float3 rgb = albedo*light*crypt;   // sRGB-encoded, crypt part

                // URP lights, in linear space
                float3 albedoLinear = SRGBToLinear(saturate(albedo));
                InputData inputData = (InputData)0;
                inputData.positionWS = p.world;
                inputData.normalWS = n;
                inputData.viewDirectionWS = viewDir;
                inputData.shadowCoord = TransformWorldToShadowCoord(p.world);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(p.pos);
                inputData.shadowMask = half4(1,1,1,1);
                float3 urp = 0;
                Light mainLight = GetMainLight(inputData.shadowCoord, p.world, inputData.shadowMask);
                float3 mainIn = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
                urp += mainIn * (.065 + .935*saturate(dot(n, mainLight.direction)));
                if (kind == 2) urp += mainIn * .35 * pow(saturate(dot(n, normalize(viewDir + mainLight.direction))), 14);
                #if defined(_ADDITIONAL_LIGHTS)
                uint lightsCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                for (uint dirIndex = 0; dirIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dirIndex++)
                {
                    Light dirLight = GetAdditionalLight(dirIndex, p.world, inputData.shadowMask);
                    float3 dirIn = dirLight.color * (dirLight.distanceAttenuation * dirLight.shadowAttenuation);
                    urp += dirIn * (.065 + .935*saturate(dot(n, dirLight.direction)));
                }
                #endif
                LIGHT_LOOP_BEGIN(lightsCount)
                    Light addLight = GetAdditionalLight(lightIndex, p.world, inputData.shadowMask);
                    float3 addIn = addLight.color * (addLight.distanceAttenuation * addLight.shadowAttenuation);
                    urp += addIn * (.065 + .935*saturate(dot(n, addLight.direction)));
                    if (kind == 2) urp += addIn * .35 * pow(saturate(dot(n, normalize(viewDir + addLight.direction))), 14);
                LIGHT_LOOP_END
                #endif
                // outside the crypt lamps the ambient comes from the scene's probes, and metal keeps its sky sheen
                float3 ambient = (1-crypt) * (max(0, SampleSH(n)) + SRGBToLinear(sheen)*.5);
                float3 linearRgb = albedoLinear * (urp*_UrpLight + ambient);

                // crypt haze, as in CryptDemoSurface.shader (only where CryptDemoLamps runs)
                float3 segment = p.world-eyePos;
                float distanceToSurface = length(segment);
                float3 ray = segment/max(.0001,distanceToSurface);
                float warm = _CryptTorch * lpPool(eyePos,ray,distanceToSurface,flamePos,float3(.32,.40,.32))*.28*flicker;
                int pools = (int)min(_CryptPoolCount, LP_POOLS);
                for (int j = 0; j < pools; j++)
                    warm += lpPool(eyePos,ray,distanceToSurface,_CryptPoolPos[j].xyz,_CryptPoolRadii[j].xyz)*_CryptPoolRadii[j].w*lpPulse(t,_CryptPoolPos[j].w);
                float cool = 0;
                int shafts = (int)min(_CryptShaftCount, LP_SHAFTS);
                for (int k = 0; k < shafts; k++)
                    cool += lpShaft(eyePos,ray,distanceToSurface,_CryptShaftPos[k].xyz,_CryptShaftRadii[k].xyz,_CryptShaftSlope[k].xy)*_CryptShaftRadii[k].w;
                float fog = 0;
                int fogs = (int)min(_CryptFogCount, LP_FOGS);
                for (int f = 0; f < fogs; f++)
                {
                    float seed = _CryptFogPos[f].w;
                    float3 drift = seed > 0 ? float3(sin(t*.11+seed*3.1), 0, cos(t*.09+seed*1.7)) * .35 : 0;
                    fog += lpFogBank(eyePos,ray,distanceToSurface,_CryptFogPos[f].xyz+drift,_CryptFogRadii[f].xyz,seed,seed > 0 ? t : 0)*_CryptFogRadii[f].w;
                }
                float mist = min(distanceToSurface,22)*.013*crypt;
                float through = exp2(-1.443*(mist+warm+cool+fog));
                float3 haze = float3(.095,.139,.175)*(1-exp2(-1.443*mist))
                    + float3(.96,.49,.19)*(1-exp2(-1.443*warm))
                    + float3(.40,.73,.87)*(1-exp2(-1.443*cool))
                    + float3(.30,.45,.58)*(1-exp2(-1.443*fog));

                float3 cryptRgb = saturate(rgb*through + haze);          // sRGB-encoded
                float3 outLinear = SRGBToLinear(cryptRgb) + linearRgb*through;
                #ifdef UNITY_COLORSPACE_GAMMA
                    outLinear = LinearToSRGB(outLinear);
                #endif
                return float4(outLinear,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct LpInput { float4 vertex:POSITION; float3 normal:NORMAL; };
            float4 vert(LpInput v):SV_POSITION
            {
                float3 world = TransformObjectToWorld(v.vertex.xyz);
                float3 normal = TransformObjectToWorldNormal(v.normal);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition - world);
                #else
                    float3 toLight = _LightDirection;
                #endif
                float4 pos = TransformWorldToHClip(ApplyShadowBias(world, normal, toLight));
                #if UNITY_REVERSED_Z
                    pos.z = min(pos.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    pos.z = max(pos.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return pos;
            }
            half4 frag():SV_Target { return 0; }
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
            float4 vert(float4 vertex:POSITION):SV_POSITION { return TransformObjectToHClip(vertex.xyz); }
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
            struct LpInput { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct LpPixel { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; };
            LpPixel vert(LpInput v)
            {
                LpPixel p;
                p.pos = TransformObjectToHClip(v.vertex.xyz);
                p.normal = TransformObjectToWorldNormal(v.normal);
                return p;
            }
            half4 frag(LpPixel p):SV_Target { return half4(normalize(p.normal), 0); }
            ENDHLSL
        }
    }
}
