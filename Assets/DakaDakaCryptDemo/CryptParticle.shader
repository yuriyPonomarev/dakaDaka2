// Low-poly particles for the crypt demo scenes (flame shards, ember cubes, smoke puffs, dust motes).
// Flat-shaded and solid like the Faceted Surface: no soft alpha, depth written. Drawn in the transparent queue so
// URP's depth priming (opaque pass tests Equal against a depth prepass) never hides the dithered pixels. Fading is a 4x4 ordered dither on screen pixels,
// which reads as the scenes' pixel grit. Lit particles use the same shader lamps, held torch, cool light shafts and
// blue distance mist as CryptDemoSurface.shader (globals supplied by CryptDemoLamps); unlit ones glow in their colour.
Shader "DakaDaka/Crypt Demo/Faceted Particle"
{
    Properties
    {
        [Toggle] _Lit ("Lit by the crypt lamps", Float) = 0
        _Glow ("Unlit brightness", Float) = 1
        _Ambient ("Ambient share (lit)", Float) = 1
        _Albedo ("Albedo (lit)", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Particle"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Lit, _Glow, _Ambient;
                float4 _Albedo;
            CBUFFER_END

            #define LAMPS 64
            #define SHAFTS 4
            float4 _CryptLamp64Pos[LAMPS];
            float4 _CryptLamp64Tint[LAMPS];
            float4 _CryptLamp64Min[LAMPS];
            float4 _CryptLamp64Max[LAMPS];
            float _CryptLampCount;
            float4 _CryptShaftPos[SHAFTS];
            float4 _CryptShaftRadii[SHAFTS];
            float4 _CryptShaftSlope[SHAFTS];
            float _CryptShaftCount;
            float _CryptTorch;

            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 color:COLOR; };

            float pulse(float t, float seed) { return .97 + .055*sin(5.8*t+seed) + .032*sin(11.3*t+seed*1.7) + .021*sin(18.1*t+seed*.81); }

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

            // Inside a sloped light-shaft ellipsoid: 1 at its axis, 0 at its surface.
            float inShaft(float3 p, float3 centre, float3 radii, float2 slope)
            {
                float3 o = p-centre;
                o.y -= dot(o.xz, slope);
                return saturate(1 - dot(o/radii, o/radii));
            }

            Pixel vert(Input v)
            {
                Pixel p;
                p.world = TransformObjectToWorld(v.vertex.xyz);
                p.pos = TransformWorldToHClip(p.world);
                p.normal = TransformObjectToWorldNormal(v.normal);
                p.color = v.color;
                return p;
            }

            float4 frag(Pixel p):SV_Target
            {
                // Ordered 4x4 dither on screen pixels instead of blending.
                uint2 cell = (uint2)p.pos.xy & 3;
                const float bayer[16] = { 0,8,2,10, 12,4,14,6, 3,11,1,9, 15,7,13,5 };
                clip(p.color.a - (bayer[cell.y*4+cell.x] + .5)/16);

                float3 eye = GetCameraPositionWS();
                float t = _Time.y;
                float3 rgb;
                if (_Lit > .5)
                {
                    float3 n = normalize(p.normal);
                    // Dust quads face the camera: light them as small spheres would be on average.
                    float3 torch = eye-0.30*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.26*UNITY_MATRIX_V[2].xyz;
                    float3 light = float3(.162,.196,.233)*(.84+.16*n.y)*_Ambient;
                    light += _CryptTorch * lamp(p.world,n,torch,float3(1.51,.94,.59)*TORCH_GAIN*pulse(t,1.3),TORCH_FALLOFF/LAMP_REACH);
                    int count = (int)min(_CryptLampCount, LAMPS);
                    for (int i = 0; i < count; i++)
                    {
                        float3 edge = min(p.world - _CryptLamp64Min[i].xyz, _CryptLamp64Max[i].xyz - p.world);
                        float inside = saturate(min(edge.x, min(edge.y, edge.z)) / .35);
                        if (inside <= 0) continue;
                        float seed = _CryptLamp64Tint[i].w;
                        light += inside * lamp(p.world, n, _CryptLamp64Pos[i].xyz, _CryptLamp64Tint[i].rgb*(seed > 0 ? pulse(t, seed) : 1)*LAMP_GAIN, _CryptLamp64Pos[i].w);
                    }
                    int shafts = (int)min(_CryptShaftCount, SHAFTS);
                    for (int k = 0; k < shafts; k++)
                        light += float3(.40,.73,.87) * 2.2 * _CryptShaftRadii[k].w * inShaft(p.world,_CryptShaftPos[k].xyz,_CryptShaftRadii[k].xyz,_CryptShaftSlope[k].xy);
                    rgb = p.color.rgb * _Albedo.rgb * light;
                }
                else rgb = p.color.rgb * _Glow;

                float mist = min(distance(p.world, eye), 22) * .013;
                rgb = rgb*exp2(-1.443*mist) + float3(.095,.139,.175)*(1-exp2(-1.443*mist));
                rgb = saturate(rgb);
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return float4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
