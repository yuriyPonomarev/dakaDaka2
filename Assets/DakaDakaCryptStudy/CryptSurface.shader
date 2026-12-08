Shader "DakaDaka/Crypt Study/Faceted Stone and Cloth"
{
    Properties
    {
        _Standard ("Embroidered standard", 2D) = "white" {}
        _Speckle ("Facet speckle (normal tilt, FacetSpeckle.hlsl)", Range(0, 2)) = 0.45
        _SpeckleCell ("Speckle cell, in pixels", Range(0.5, 4)) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_Standard);
            SAMPLER(sampler_Standard);
            float _Speckle, _SpeckleCell;
            #include "Assets/Emberdelve/Art/Shaders/FacetSpeckle.hlsl"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 color:COLOR; float2 uv:TEXCOORD2; float3 local:TEXCOORD3; };
            float3 sampleStandard(float2 uv) {
                float3 c=SAMPLE_TEXTURE2D(_Standard,sampler_Standard,uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=LinearToSRGB(c);
                #endif
                return c;
            }
            #define SAMPLE_CLOTH(uv) sampleStandard(uv)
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
            
            float3 bendFlame(float3 pos, float2 uv, float kind, float t)
            {
                if (abs(kind - 4) > .1 || uv.x <= 0) return pos;
                float h = uv.x;
                float seed = uv.y;
                float scale = pos.z > 3 ? .40 : .145;
                pos.x += scale*h*h*(.18*sin(t*6.1+seed) + .085*sin(t*10.4+seed*1.6+h*2));
                pos.y += scale*h*(.11*sin(t*8.4+seed) + .067*sin(t*4.3+seed*1.9+h));
                pos.z += scale*h*h*.095*sin(t*5.7+seed+h);
                return pos;
            }
            
            float3 lamp(float3 p, float3 n, float3 source, float3 tint, float falloff)
            {
                float3 d = source-p;
                return tint * (.065 + .935*saturate(dot(n,normalize(d)))) / (1 + dot(d,d)*falloff);
            }
            
            // Integral of a parabolic density inside an ellipsoid. Clip at the opaque
            // fragment, so a nearby column or hand cuts off the light behind it.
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

            // Change coordinates to align the density with light entering from the
            // two leaded windows. Each shaft ends in its own bay.
            float shaft(float3 eye, float3 ray, float farLimit, float3 centre,
                        float3 radii, float2 slope)
            {
                float3 offset = eye-centre;
                offset.y -= dot(offset.xz,slope);
                ray.y -= dot(ray.xz,slope);
                return opticalDepth(offset/radii,ray/radii,0,farLimit);
            }

            float3 surface(Pixel p, float3 eyePos, float3 torchPos, float t)
            {
                float3 n = normalize(p.normal);
                float kind = round(p.color.a*10);
                n = EmberFacetSpeckle(n, p.local, kind == 4 ? 0 : _Speckle, _SpeckleCell);   // facet speckle, not on flames
                float3 albedo = p.color.rgb;
                float3 coord = p.local;
                if (kind == 0) {
                    float3 cells = floor(coord*18);
                    float worn = hashCell(floor(cells/4));
                    float grit = hashCell(cells);
                    albedo *= .72 + .22*worn + .16*grit + .11*hashCell(floor(cells/11));
                    albedo *= lerp(float3(.85,.92,.97),float3(1.06,1,.90),worn);
                    albedo += .033*step(.91,grit) - .025*step(.94,hashCell(cells+9));
                }
                if (kind == 1) albedo *= .80+.22*hashCell(floor(coord*float3(22,7,32)));
                float3 viewDir=normalize(eyePos-p.world);
                float3 towardTorch=normalize(torchPos-p.world);
                float flicker=pulse(t,1.3);
                float3 light=float3(.162,.196,.233)*(.84+.16*n.y);
                light+=lamp(p.world,n,torchPos,float3(1.51,.94,.59)*flicker,.60);
                light+=lamp(p.world,n,float3(-2.82,1.83,4.88),float3(2.86,1.48,.59)*pulse(t,4),.54);
                light+=lamp(p.world,n,float3(-.85,1.43,8.4),float3(1.45,.88,.38),.66);
                light+=lamp(p.world,n,float3(2.4,2.44,12.4),float3(.24,1.29,1.61),.226);
                light+=lamp(p.world,n,float3(2,2.23,14.9),float3(.12,.73,.87),.41);
                light+=lamp(p.world,n,float3(1.64,1.05,3.7),float3(.73,.39,.18),.8);
                light+=lamp(p.world,n,float3(-1.20,3.19,5.72),float3(1.22,.73,.31)*pulse(t,2),.90);
                light+=lamp(p.world,n,float3(4.88,2.73,6.60),float3(.35,.75,1.00),.60);
                if (kind == 2) {
                    float pit=hashCell(floor(coord*100));
                    albedo *= .83+.19*pit+.08*hashCell(floor(coord*28));
                    light += float3(.47,.32,.20)*pow(saturate(dot(n,normalize(viewDir+towardTorch))),14)*flicker;
                    light += float3(.14,.20,.26)*saturate(n.y+.24);
                    light += float3(.16,.22,.24)*pow(1-saturate(dot(n,viewDir)),3);
                }
                if (kind == 5) albedo *= SAMPLE_CLOTH(p.uv);
                if (kind == 6) {
                    float bounce = saturate(dot(n, normalize(viewDir + float3(-.25,.65,0))));
                    light = float3(.30,.29,.30) + light*.65 + float3(.30,.23,.205)*bounce;
                    float pores = hashCell(floor(coord*360));
                    albedo *= .982+.03*pores;
                }
                float3 rgb=albedo*light;
                if (kind == 4) {
                    float heat = p.uv.x;
                    rgb = lerp(float3(1,.90,.49),albedo*float3(1,.86,.68),smoothstep(.05,.85,heat));
                    rgb *= .985+.015*sin(t*9+p.uv.y);
                }
                if (kind == 7) {
                    float across = p.world.x > 4.5 ? p.world.z-6.60 : p.world.x-2.20;
                    float height = p.world.y - (p.world.x > 4.5 ? 1.94 : 2.02);
                    float pane = hashCell(float3(floor((across+.46)/.23),floor((height+.02)/.50),2));
                    float wave = .5+.5*sin(across*18.0+height*7.0);
                    float glass = .69+.17*pane+.06*wave+.08*hashCell(floor(p.world*19));
                    rgb = albedo*lerp(float3(.75,1.07,1.18),float3(1.06,1.04,.83),pane)*glass;
                }

                float3 segment = p.world-eyePos;
                float distanceToSurface = length(segment);
                float3 ray = segment/max(.0001,distanceToSurface);
                float flameAir = pool(eyePos,ray,distanceToSurface,float3(-2.82,1.98,4.88),float3(1.12,1.32,1.12));
                float candleAir = pool(eyePos,ray,distanceToSurface,float3(-1.20,3.22,5.72),float3(1.48,.78,1.48));
                float torchAir = pool(eyePos,ray,distanceToSurface,torchPos,float3(.32,.40,.32));
                float aisle = shaft(eyePos,ray,distanceToSurface,float3(3.37,2.05,6.60),float3(1.79,.49,.65),float2(.47,0));
                float stair = shaft(eyePos,ray,distanceToSurface,float3(2.2,2.18,13.89),float3(.59,.62,2.55),float2(0,.27));
                float silver = shaft(eyePos,ray,distanceToSurface,float3(3.28,2.10,6.82),float3(1.82,.18,.175),float2(.47,0));
                float warm = flameAir*.23*pulse(t,4) + candleAir*.125*pulse(t,2) + torchAir*.28*flicker;
                float cool = aisle*.26 + silver*.22 + stair*.20;
                float mist = min(distanceToSurface,22)*.013;
                return rgb*exp2(-1.443*(mist+warm+cool))
                    + float3(.095,.139,.175)*(1-exp2(-1.443*mist))
                    + float3(.96,.49,.19)*(1-exp2(-1.443*warm))
                    + float3(.40,.73,.87)*(1-exp2(-1.443*cool));
            }
            Pixel vert(Input v)
            {
                Pixel p;
                p.local=bendFlame(v.vertex.xyz,v.uv,round(v.color.a*10),_Time.y);
                p.world=TransformObjectToWorld(p.local);
                p.pos=TransformWorldToHClip(p.world);
                p.normal=TransformObjectToWorldNormal(v.normal);
                p.color=v.color;
                p.uv=v.uv;
                return p;
            }
            float4 frag(Pixel p):SV_Target
            {
                float3 eye=GetCameraPositionWS();
                float3 torch=eye-0.37779247*UNITY_MATRIX_V[0].xyz+0.11812965*UNITY_MATRIX_V[1].xyz-.609*UNITY_MATRIX_V[2].xyz;
                float3 rgb=saturate(surface(p,eye,torch,_Time.y));
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb=SRGBToLinear(rgb);
                #endif
                return float4(rgb,1);
            }
            ENDHLSL
        }
    }
}