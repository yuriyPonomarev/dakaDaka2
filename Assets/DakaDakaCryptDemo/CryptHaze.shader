// The demo's air for scenes whose surfaces are ordinary URP materials (the masonry-rules crypt): the warm haze around
// the held torch's flame and the lamps' pools, the cool light shafts from the windows and the blue-grey distance mist,
// from the same CryptDemoLamps data and with the same formulas as the Faceted Surface shader. Drawn once over the screen
// from the back faces of a box round the module; each pixel integrates along the view ray up to the opaque depth, so
// haze is never seen through a wall. The surface shader composites in gamma space; here the added glow is converted to linear and the
// transmittance raised to 2.2, which matches it over dark stone (where the haze shows) and stays subtler over bright.
Shader "DakaDaka/Crypt Demo/Haze Volume"
{
    Properties
    {
        _Warm ("Lamp pools", Float) = 1
        _Cool ("Window shafts", Float) = 1
        _TorchHaze ("Torch glow", Float) = 1
        _Mist ("Distance mist", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Haze"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Warm, _Cool, _TorchHaze, _Mist;
            CBUFFER_END

            #define POOLS 8
            #define SHAFTS 4
            float4 _CryptPoolPos[POOLS];   // xyz centre, w flicker seed
            float4 _CryptPoolRadii[POOLS]; // xyz radii, w strength
            float _CryptPoolCount;
            float4 _CryptShaftPos[SHAFTS];
            float4 _CryptShaftRadii[SHAFTS];
            float4 _CryptShaftSlope[SHAFTS];
            float _CryptShaftCount;
            float _CryptTorch;

            struct Input { float4 vertex : POSITION; };
            struct Pixel { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };

            float pulse(float t, float seed)
            {
                return .97 + .055*sin(5.8*t+seed) + .032*sin(11.3*t+seed*1.7) + .021*sin(18.1*t+seed*.81);
            }

            // Faceted Surface's integral of a parabolic density inside an ellipsoid, clipped at the opaque fragment.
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

            float shaft(float3 eye, float3 ray, float farLimit, float3 centre, float3 radii, float2 slope)
            {
                float3 offset = eye-centre;
                offset.y -= dot(offset.xz,slope);
                ray.y -= dot(ray.xz,slope);
                return opticalDepth(offset/radii,ray/radii,0,farLimit);
            }

            Pixel vert(Input v)
            {
                Pixel p;
                p.pos = TransformObjectToHClip(v.vertex.xyz);
                p.screen = ComputeScreenPos(p.pos);
                return p;
            }

            float4 frag(Pixel p) : SV_Target
            {
                float2 uv = p.screen.xy / p.screen.w;
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 world = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float3 eye = GetCameraPositionWS();
                float3 segment = world - eye;
                float len = max(length(segment), 1e-4);
                float3 ray = segment / len;
                float distanceToSurface = min(len, 40);
                float t = _Time.y;
                float flicker = pulse(t, 1.3);
                float3 flame = eye-0.37779247*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.609*UNITY_MATRIX_V[2].xyz;
                float warm = _TorchHaze * _CryptTorch * pool(eye,ray,distanceToSurface,flame,float3(.32,.40,.32))*.28*flicker;
                int pools = (int)min(_CryptPoolCount, POOLS);
                for (int j = 0; j < pools; j++)
                    warm += _Warm * pool(eye,ray,distanceToSurface,_CryptPoolPos[j].xyz,_CryptPoolRadii[j].xyz)*_CryptPoolRadii[j].w*pulse(t,_CryptPoolPos[j].w);
                float cool = 0;
                int shafts = (int)min(_CryptShaftCount, SHAFTS);
                for (int k = 0; k < shafts; k++)
                    cool += shaft(eye,ray,distanceToSurface,_CryptShaftPos[k].xyz,_CryptShaftRadii[k].xyz,_CryptShaftSlope[k].xy)*_CryptShaftRadii[k].w;
                cool *= _Cool;
                // the surface shader's cool distance mist, the demo's blue-grey air (replaces Unity's fog in these scenes)
                float mist = min(distanceToSurface,22)*.013*_Mist;
                float3 glow = float3(.095,.139,.175)*(1-exp2(-1.443*mist))
                    + float3(.96,.49,.19)*(1-exp2(-1.443*warm)) + float3(.40,.73,.87)*(1-exp2(-1.443*cool));
                float keep = exp2(-1.443*(mist+warm+cool));
                #ifndef UNITY_COLORSPACE_GAMMA
                    glow = SRGBToLinear(saturate(glow));
                    keep = pow(keep, 2.2);
                #endif
                return float4(glow, keep);
            }
            ENDHLSL
        }
    }
}
