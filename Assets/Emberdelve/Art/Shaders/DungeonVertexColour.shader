// Props and small fittings of the crypt modules in the raid's look (owner, 2 Dec 2026: the mini-map's rooms in the
// ModularCrypts style). Albedo is the vertex colour (sRGB bytes, as the low-poly builders write it), lit by URP like the
// raid's flat-coloured placeholder props (PH_*: URP Lit, smoothness 0.25): main and additional lights with shadows,
// Forward+, fog. Vertex colour alpha keeps the builders' surface kinds: 2 metal and 8 textured metal (metallic),
// 5 atlas and 8 (albedo times the _Standard atlas at uv0), 6 wax and metalwork, 7 glass, 9 furnishings, 10 cut stone.
// A flame material (_Flame = 1) draws
// kind-4 tongues unlit and glowing, swaying like the low-poly flames, and never casts a shadow (its lamp sits inside it).
Shader "Emberdelve/Dungeon Vertex Colour"
{
    Properties
    {
        [NoScaleOffset] _CraftGrain("Stone, oak, iron and glass (linear RGBA)", 2D) = "gray" {}
        _CraftStrength("Surface grain", Range(0,1)) = 0
        [NoScaleOffset] _CutStone("Sculpture and dressed stone (kind 10)", 2D) = "white" {}
        [NoScaleOffset] _Inscriptions("Inscribed bronze (kind 3, negative U)", 2D) = "white" {}
        [NoScaleOffset] _Bone("Weathered bone (kind 3, second UV region)", 2D) = "white" {}
        [NoScaleOffset] _Relics("Bindings, ceramics, labels and cloth (kind 3)", 2D) = "white" {}
        [NoScaleOffset] _Candlework("Wax and fittings (kind 6)", 2D) = "white" {}
        [NoScaleOffset] _Furnishings("Oak, textiles and bindings (kind 9)", 2D) = "white" {}
        [NoScaleOffset] _Standard("Atlas (kinds 5 and 8, uv0)", 2D) = "white" {}
        _Smoothness("Smoothness", Range(0,1)) = 0.25
        _MetalSmoothness("Metal Smoothness", Range(0,1)) = 0.42
        [Toggle] _Flame("Flame (unlit, no shadow)", Float) = 0
        _FlameGlow("Flame Glow", Float) = 2.2
        _FlameScale("Flame Sway", Float) = 1
        _ScatterAmount("Wax scatter", Range(0,1)) = 1
        _RimAmount("Wax rim", Range(0,1)) = 0
        _FacetStyle("Painted facets", Range(0, 1)) = 1
        _Speckle("Facet speckle (normal tilt, FacetSpeckle.hlsl)", Range(0, 2)) = 0.45
        _SpeckleCell("Speckle cell, in pixels", Range(0.5, 4)) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        LOD 300
        // the low-poly builders wind single-sided cloth, leaves and flames to face the room; draw both sides
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _CraftStrength;
            float _Smoothness;
            float _MetalSmoothness;
            float _Flame;
            float _FlameGlow;
            float _FlameScale;
            float _ScatterAmount, _RimAmount;
            float _Speckle, _SpeckleCell, _FacetStyle;
        CBUFFER_END
        #include "Assets/Emberdelve/Art/Shaders/FacetSpeckle.hlsl"
        #include "Assets/Emberdelve/Art/Shaders/CryptFacetLighting.hlsl"
        TEXTURE2D(_CraftGrain); SAMPLER(sampler_CraftGrain);
        TEXTURE2D(_CutStone);
        TEXTURE2D(_Inscriptions);
        TEXTURE2D(_Bone); SAMPLER(sampler_Bone);
        TEXTURE2D(_Relics); SAMPLER(sampler_Relics);
        TEXTURE2D(_Candlework); SAMPLER(sampler_Candlework);
        TEXTURE2D(_Furnishings); SAMPLER(sampler_Furnishings);
        TEXTURE2D(_Standard); SAMPLER(sampler_Standard);

        struct VcAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float2 uv : TEXCOORD0;
            float2 lightmapUV : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct VcVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            half4 fogAndVertexLight : TEXCOORD2;
            half4 color : TEXCOORD3;
            float2 uv : TEXCOORD4;
            float4 shadowCoord : TEXCOORD6;
            DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 5);
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float Kind(half4 color) { return round(color.a * 10); }

        // the low-poly flame sway (CryptDemoSurface bendFlame): uv.x = height fraction, uv.y = seed
        float3 BendFlame(float3 pos, float2 uv, float kind, float t)
        {
            if (abs(kind - 4) > .1 || uv.x <= 0) return pos;
            // Imported shrines carry the fire in the prop mesh and use the default
            // material scale of one metre. Their tongues are only 4-5.5 cm tall.
            float h = saturate(uv.x), seed = uv.y, s = _Flame > .5 ? _FlameScale : min(_FlameScale, .05);
            if (_Flame <= .5) seed *= 6.283185;
            // Taller tapered tongues on the carved fittings have a pale vertex dye.
            if (_Flame > .5 && _FlameScale <= .05 && uv.y < -50) s = .095;
            // Shared pillar clusters need different phases, with the flame fixed at its wick.
            seed += dot(TransformObjectToWorld(float3(0,0,0)).xz, float2(2.73, 4.39));
            pos.x += s*h*h*(.18*sin(t*6.1+seed) + .085*sin(t*10.4+seed*1.6+h*2));
            pos.y += s*h*(.11*sin(t*8.4+seed) + .067*sin(t*4.3+seed*1.9+h));
            pos.z += s*h*h*.095*sin(t*5.7+seed+h);
            return pos;
        }

        bool Crystal(float kind, float2 uv) { return kind == 7 && uv.x <= -2; }

        float3 PropPosition(VcAttributes input)
        {
            float kind = Kind(input.color);
            float3 p = BendFlame(input.positionOS.xyz, input.uv, kind, _Time.y);
            if (Crystal(kind, input.uv) && input.uv.y >= 0)
                p.y += .115 + .043 * sin(_Time.y * 1.85 + input.uv.y);
            return p;
        }

        VcVaryings VcVertex(VcAttributes input)
        {
            VcVaryings output = (VcVaryings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            float3 p = PropPosition(input);
            VertexPositionInputs pos = GetVertexPositionInputs(p);
            output.positionCS = pos.positionCS;
            output.positionWS = pos.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.color = input.color;
            output.uv = input.uv;
            // Flat-built faces share one object-space projection per triangle. Moving leaves
            // and loose fittings keep their grain. Do not disturb authored atlas UVs.
            float kind = Kind(input.color);
            if (_CraftStrength > 0)
            {
                // Older harvested fittings used kind 3 with no atlas coordinates.
                if (kind == 3 && all(input.uv == 0)) { output.color.a = 0; kind = 0; }
                if (kind <= 2 || (kind == 7 && !Crystal(kind, input.uv)))
                {
                    float3 n = abs(input.normalOS);
                    bool top = n.y >= max(n.x, n.z);
                    float2 plane = top ? p.xz : (n.x > n.z ? p.zy : p.xy);
                    if (kind == 1 && !top) plane = plane.yx;
                    float tile = kind == 0 ? 1.17 : kind == 1 ? .63 : kind == 2 ? 1.58 : 2.15;
                    output.uv = plane * tile;
                }
            }
            output.shadowCoord = GetShadowCoord(pos);
            output.fogAndVertexLight = half4(ComputeFogFactor(pos.positionCS.z), VertexLighting(pos.positionWS, output.normalWS));
            OUTPUT_LIGHTMAP_UV(input.lightmapUV, unity_LightmapST, output.lightmapUV);
            OUTPUT_SH(output.normalWS, output.vertexSH);
            return output;
        }

        // sRGB albedo of the builders, sampling only the atlas assigned to this surface.
        half3 AlbedoSRGB(VcVaryings input, float kind)
        {
            half3 albedo = input.color.rgb;
            [branch] if (_CraftStrength > 0 && (kind <= 2 || (kind == 7 && !Crystal(kind, input.uv))))
            {
                half4 grain = SAMPLE_TEXTURE2D(_CraftGrain, sampler_CraftGrain, input.uv) - .5h;
                half value = kind == 0 ? grain.r : kind == 1 ? grain.g : kind == 2 ? grain.b : grain.a;
                // Keep the vertex dye and mean luminance. Hammer marks pick up cool highlights.
                half3 response = kind == 2 ? half3(.88h,1.04h,1.19h) : half3(.96h,.94h,.89h);
                return saturate(albedo * (1 + value * response * _CraftStrength));
            }
            [branch] if (kind == 3 || kind == 5 || kind == 6 || kind == 8 || kind == 9 || kind == 10)
            {
                half3 atlas;
                [branch] if (kind == 10)
                    atlas = SAMPLE_TEXTURE2D(_CutStone, sampler_Relics, input.uv).rgb;
                else [branch] if (kind == 6)
                    atlas = SAMPLE_TEXTURE2D(_Candlework, sampler_Candlework, input.uv).rgb;
                else [branch] if (kind == 3 && input.uv.x < -.5)
                    atlas = SAMPLE_TEXTURE2D(_Inscriptions, sampler_Relics, input.uv + float2(2, 0)).rgb;
                else [branch] if (kind == 3 && input.uv.x > 2)
                    atlas = SAMPLE_TEXTURE2D(_Bone, sampler_Bone, input.uv).rgb;
                else [branch] if (kind == 3)
                    atlas = SAMPLE_TEXTURE2D(_Relics, sampler_Relics, input.uv).rgb;
                else [branch] if (kind == 9)
                    atlas = SAMPLE_TEXTURE2D(_Furnishings, sampler_Furnishings, input.uv).rgb;
                else
                    atlas = SAMPLE_TEXTURE2D(_Standard, sampler_Standard, input.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    atlas = LinearToSRGB(atlas);
                #endif
                albedo *= atlas;
            }
            return albedo;
        }

        half3 ToLinear(half3 c)
        {
            #ifndef UNITY_COLORSPACE_GAMMA
                return SRGBToLinear(c);
            #else
                return c;
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VcVertex
            #pragma fragment VcFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            // Sample the nearby blue point source irrespective of face orientation.
            // When the player extinguishes it, the mineral keeps only its ambient tint.
            half3 CrystalLight(InputData inputData, half3 dye, float2 uv)
            {
                half power = 0;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp = GetAdditionalLight(lightIndex, inputData.positionWS);
                        half blue = max(0, lamp.color.b - lamp.color.r);
                        power = max(power, saturate(blue * lamp.distanceAttenuation * .8));
                    LIGHT_LOOP_END
                #endif
                half edge = 1 - saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                half height = saturate(-uv.x - 2);
                half pulse = .9 + .1 * sin(_Time.y * 2.4 + uv.y);
                half facet = .7 + .32 * dot(inputData.normalWS, half3(.57,.53,-.63));
                half3 tint = ToLinear(dye) * half3(.48,.66,1.15);
                half ridge = pow(edge, 3) + pow(height, 5);
                return tint * (.055 + power * pulse * facet * (.48 + .94 * height))
                     + half3(.18,.57,1.25) * power * (ridge + .15 * pow(1-height, 3));
            }

            half4 VcFragment(VcVaryings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float kind = Kind(input.color);
                half3 albedo = AlbedoSRGB(input, kind);
                float fogFactor = InitializeInputDataFog(float4(input.positionWS, 1), input.fogAndVertexLight.x);
                if (_Flame > .5 || kind == 4)
                {
                    // the low-poly flame colour ramp: a pale root cooling to the tongue's colour at the tip
                    float heat = saturate(input.uv.x);
                    // The harvested cones have a pale vertex dye. Give their tips
                    // the same amber falloff as the smaller procedural candles.
                    albedo = lerp(albedo, half3(1,.42,.09), smoothstep(.3,.98,heat));
                    half3 rgb = lerp(half3(1, .90, .49), albedo * half3(1, .86, .68), smoothstep(.05, .85, heat));
                    float phase = input.uv.y + _Time.y * 8.4;
                    rgb = ToLinear(rgb) * _FlameGlow * (1 + .10 * sin(phase) + .05 * sin(phase * 1.73));
                    return half4(MixFog(rgb, fogFactor), 1);
                }
                half3 faceWS = normalize(input.normalWS) * (front ? 1 : -1);
                half3 normalWS = EmberFacetSpeckle(faceWS, input.positionWS,
                    kind == 4 ? 0 : _Speckle * lerp(1.0h, 0.16h, _FacetStyle), _SpeckleCell);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = ToLinear(albedo);
                // The lower half is metal. Only lit wax reaches the translucent edge near v=1.
                bool metal = kind == 2 || kind == 8 || (kind == 6 && input.uv.y < .5);
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                if (kind == 6 && !metal)
                {
                    half heat = smoothstep(.815h, .99h, input.uv.y);
                    half rim = pow(1 - saturate(dot(faceWS, viewDir)), 4);
                    surface.emission = ToLinear(half3(.98h, .51h, .14h)) * heat * _ScatterAmount
                        + surface.albedo * half3(.28h, .17h, .06h) * rim * _RimAmount;
                }
                surface.metallic = metal ? .6 : 0;
                surface.smoothness = metal ? _MetalSmoothness : (kind == 7 ? .8 : _Smoothness);
                surface.occlusion = 1;
                surface.alpha = 1;
                surface.normalTS = half3(0, 0, 1);
                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.positionCS = input.positionCS;
                data.normalWS = normalWS;
                data.viewDirectionWS = viewDir;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    data.shadowCoord = input.shadowCoord;
                #else
                    data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                data.fogCoord = fogFactor;
                data.vertexLighting = input.fogAndVertexLight.yzw;
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                [branch] if (Crystal(kind, input.uv))
                    return half4(MixFog(CrystalLight(data, albedo, input.uv), fogFactor), 1);
                data.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, normalWS);
                data.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);
                half4 color = UniversalFragmentPBR(data, surface);
                color.rgb = CryptPaintedLight(color.rgb, faceWS, data.viewDirectionWS, _FacetStyle);
                color.rgb = MixFog(color.rgb, data.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VcShadowVertex
            #pragma fragment VcShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            struct VcShadowVaryings { float4 positionCS : SV_POSITION; half kind : TEXCOORD0; };
            VcShadowVaryings VcShadowVertex(VcAttributes input)
            {
                VcShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(PropPosition(input));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.kind = Kind(input.color);
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }
            half4 VcShadowFragment(VcShadowVaryings input) : SV_Target
            {
                clip(.5 - _Flame);
                clip(abs(input.kind - 4) - .1);   // a flame never shadows the lamp inside it
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VcVertex
            #pragma fragment VcDepthFragment
            #pragma multi_compile_instancing
            half4 VcDepthFragment(VcVaryings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VcVertex
            #pragma fragment VcDepthNormals
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 VcDepthNormals(VcVaryings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS) * (front ? 1 : -1);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(normalWS);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
                #else
                    return half4(normalWS, 0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
