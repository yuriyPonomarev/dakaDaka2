Shader "DakaDaka/Cistern/Water"
{
    Properties
    {
        _Spill ("Spill center and radii", Vector) = (0,0,0,0)
        _MirrorAmount ("Reflection", Range(0,1)) = 1
        _RimAmount ("Fresnel", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #include "CisternSpill.hlsl"
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Mirror); SAMPLER(sampler_Mirror);
            float4x4 _MirrorVP;
            float _MirrorAmount, _RimAmount;
            struct V { float4 clip:SV_POSITION; float3 p:TEXCOORD0; };
            V Vert(float3 p:POSITION)
            {
                V o;
                o.p=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.p);
                return o;
            }
            float4 Frag(V i):SV_Target
            {
                float2 p=i.p.xz;
                float cover=SpillMask(p);
                clip(cover-.001);
                float t=_Time.y;
                float2 ripple=sin(p*float2(12,18)+t*1.6)+.54*cos(p.yx*28-p*7+t*2.6);
                float3 n=normalize(float3(ripple.x*.035,1,ripple.y*.035));
                float3 v=GetWorldSpaceNormalizeViewDir(i.p);
                float fresnel=_RimAmount*pow(1-saturate(dot(v,n)),4);
                if (_MirrorAmount<=0) return float4(.002,.032,.048,cover*(.39+.58*fresnel));
                float4 q=mul(_MirrorVP,float4(i.p,1));
                float2 uv=q.xy/q.w*.5+.5+ripple*float2(.002,.006);
                float3 mirror=SAMPLE_TEXTURE2D(_Mirror,sampler_Mirror,saturate(uv)).rgb;
                return float4(_MirrorAmount*mirror*float3(.74,.91,.94)+float3(.002,.032,.048),cover*(.39+.58*fresnel));
            }
            ENDHLSL
        }
    }
}
