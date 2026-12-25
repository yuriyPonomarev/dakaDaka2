Shader "DakaDaka/Cistern/Stone"
{
    Properties
    {
        _Room ("Raid center XZ and roof height", Vector) = (0,0,0,0)
        _Spill ("Spill center and radii", Vector) = (0,0,0,0)
        _NoiseAmount ("Noise", Range(0,1)) = 1
        _NormalAmount ("Normals", Range(0,1)) = 1
        _RoughnessAmount ("Roughness map", Range(0,1)) = 1
        _AOAmount ("Occlusion", Range(0,1)) = 1
        _CausticAmount ("Caustics", Range(0,1)) = 1
        _Relief ("Normal RG, roughness B, cavity A", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #include "CisternSpill.hlsl"
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _Room;
            float _NoiseAmount, _NormalAmount, _RoughnessAmount, _AOAmount, _CausticAmount;
            TEXTURE2D(_Relief); SAMPLER(sampler_Relief);
            struct V { float4 clip:SV_POSITION; float3 p:TEXCOORD0; float3 n:TEXCOORD1; float3 tint:COLOR; };
            V Vert(float3 p:POSITION,float3 n:NORMAL,float4 tint:COLOR)
            {
                V o;
                o.p=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.p);
                o.n=TransformObjectToWorldNormal(n);
                o.tint=SRGBToLinear(tint.rgb);
                return o;
            }
            float3 Lit(Light l,float3 n,float3 v,float3 baseColor,float rough)
            {
                float spec=pow(saturate(dot(n,SafeNormalize(v+l.direction))),exp2(8-6*rough));
                return (baseColor+.18*spec*(1-rough))*saturate(dot(n,l.direction))
                    *l.color*l.distanceAttenuation*l.shadowAttenuation;
            }
            // Distance between the two closest moving Voronoi sites outlines the focused light.
            float Caustic(float2 p)
            {
                float2 cell=floor(p);
                float a=8,b=8;
                [unroll] for(int j=-1;j<=1;j++)
                [unroll] for(int i=-1;i<=1;i++)
                {
                    float2 c=cell+float2(i,j);
                    float2 seed=frac(sin(float2(dot(c,float2(41,29)),dot(c,float2(73,113))))*3412.37);
                    float2 r=c+.5+.36*sin(6.28*seed+_Time.y*.86)-p;
                    float d=dot(r,r);
                    b=min(b,max(a,d));
                    a=min(a,d);
                }
                return exp(-18*(b-a));
            }
            float4 Frag(V i):SV_Target
            {
                float3 p=i.p,n=normalize(i.n),v=GetWorldSpaceNormalizeViewDir(p);
                float3 w=pow(abs(n),6);
                w/=max(.001,w.x+w.y+w.z);
                float4 a=SAMPLE_TEXTURE2D(_Relief,sampler_Relief,p.zy*.72);
                float4 b=SAMPLE_TEXTURE2D(_Relief,sampler_Relief,p.xz*.72);
                float4 c=SAMPLE_TEXTURE2D(_Relief,sampler_Relief,p.xy*.72);
                float4 m=a*w.x+b*w.y+c*w.z;
                float3 dn=float3(0,a.g-.5,a.r-.5)*w.x+float3(b.r-.5,0,b.g-.5)*w.y+float3(c.r-.5,c.g-.5,0)*w.z;
                n=normalize(n+dn*1.35*_NormalAmount);
                float spill=_Spill.z<0 ? 0 : SpillMask(p.xz);
                float wet=_Spill.z!=0 ? spill*saturate(1-abs(p.y)*3) : saturate(1-abs(p.y)*2)*saturate(4-max(abs(p.x),abs(p.z)-1));
                float rough=lerp(.67,m.b*(1-.65*wet),_RoughnessAmount);
                float3 rock=i.tint*lerp(1,.66+.58*m.b,_NoiseAmount)*(1-.32*wet);
                float2 local=abs(p.xz-_Room.xy);
                float edge=_Spill.z!=0 ? min(15.5-max(local.x,local.y),abs(p.y)) : min(min(6-abs(p.x),7-abs(p.z)),p.y);
                float ao=lerp(1,m.a*lerp(.57,1,smoothstep(0,.52,edge)),_AOAmount);
                float3 col=rock*float3(.125,.17,.24)*ao;
                Light moon=GetMainLight(TransformWorldToShadowCoord(p));
                col+=Lit(moon,n,v,rock,rough);
                InputData inputData=(InputData)0;
                inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                inputData.positionWS=p;
                uint count=GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    col+=Lit(GetAdditionalLight(lightIndex,p),n,v,rock,rough);
                LIGHT_LOOP_END
                col*=lerp(1,lerp(.52,1,m.a),_AOAmount);
                bool submerged=_Spill.z!=0 ? (abs(p.y)<.055 && spill>0) : (p.y<-.038 && p.y>-.11 && abs(p.x)<2 && abs(p.z)<3);
                if(_CausticAmount>0 && submerged)
                    col+=spill*_CausticAmount*float3(.044,.27,.32)*Caustic(p.xz*1.95+.13*sin(p.zx*5+_Time.y));
                return float4(col,1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex StoneShadow
            #pragma fragment StoneDepth
            #include "CisternDepth.hlsl"
            float4 _Spill, _Room;
            struct ShadowV { float4 clip:SV_POSITION; float height:TEXCOORD0; };
            ShadowV StoneShadow(float3 p:POSITION,float3 n:NORMAL)
            {
                ShadowV o;
                o.clip=ShadowVertex(p,n);
                o.height=TransformObjectToWorld(p).y;
                return o;
            }
            half4 StoneDepth(ShadowV i):SV_Target
            {
                // Let the key through the top slab, retaining shadows from beams and balconies.
                if (_Room.z>0) clip(_Room.z-.1-i.height);
                else if (_Spill.z>0) clip(9.9-i.height);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #include "CisternDepth.hlsl"
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment NormalFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "CisternDepth.hlsl"
            ENDHLSL
        }
    }
}
