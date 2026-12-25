Shader "DakaDaka/Cistern/Mist"
{
    Properties
    {
        _AOAmount ("Contact AO", Range(0,1)) = 1
        _Library ("Library lighting", Float) = 0
        _Raid ("Modular raid", Float) = 0
        _Beam ("Shaft origin and radius", Vector) = (0,0,0,0)
        _Glow ("Candle positions XZ and offsets", Vector) = (0,0,0,0)
        _FogAmount ("Mist", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZTest Always ZWrite Off Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float _AOAmount, _FogAmount, _Library, _Raid;
            float4 _Beam, _Glow;
            float4 Vert(float3 p:POSITION):SV_POSITION { return float4(p.xy*2,0,1); }
            float3 World(float2 uv)
            {
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                return ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
            }
            float4 Frag(float4 clip:SV_POSITION):SV_Target
            {
                float2 uv=GetNormalizedScreenSpaceUV(clip);
                float3 p=World(uv);
                float3 ray=p-_WorldSpaceCameraPos;
                float len=min(20,length(ray));
                // Short screen-space horizon samples around character feet, props and joints.
                float3 n=SafeNormalize(cross(ddy(p),ddx(p)));
                if(dot(n,ray)>0) n=-n;
                float occlusion=0;
                [loop] for(int k=0;k<8 && _AOAmount>0;k++)
                {
                    float2 dir=float2(cos(k*2.4),sin(k*2.4));
                    float2 offset=dir*(.022+.018*k)/max(.6,len);
                    float3 delta=World(saturate(uv+offset))-p;
                    occlusion+=saturate(dot(n,SafeNormalize(delta))-.12)*saturate(1-length(delta)*2.5);
                }
                float stride=len/32;
                float3 stepWS=normalize(ray)*stride;
                float jitter=frac(52.982*frac(dot(clip.xy,float2(.06711,.005837))));
                float3 q=_WorldSpaceCameraPos+jitter*stepWS;
                float3 fog=0;
                float transmission=1;
                [loop] for(int s=0;s<32 && _FogAmount>0;s++,q+=stepWS)
                {
                    // Project the roof opening and ribs down the directional light.
                    float2 sky=q.xz+(5.4-q.y)*float2(.34,.38);
                    float2 edge=min(sky+float2(1,2),float2(4,4)-sky);
                    float beam=saturate(min(edge.x,edge.y)*4)*saturate((abs(abs(sky.y-1)-2)-.08)*7);
                    float3 d=float3(abs(q.x),q.y,q.z)-float3(2.7,1.3,4.65);
                    if (_Library>0)
                    {
                        float2 shaft=q.xz+(6.2-q.y)*float2(.18,.14);
                        beam=(1-smoothstep(1.1,3.8,length(shaft)))*saturate(7-q.y);
                        d=float3(abs(q.x-1.8)-1.52,q.y-.7,abs(q.z)-2.15);
                    }
                    if (_Raid>0)
                    {
                        float2 shaft=q.xz-_Beam.xz+(_Beam.y-q.y)*float2(.18,.14);
                        float r=max(.01,_Beam.w);
                        beam=(1-smoothstep(.3*r,r,length(shaft)))*saturate(_Beam.y+1-q.y)*step(.1,_Beam.w);
                        float2 delta=abs(q.xz-_Glow.xy)-_Glow.zw;
                        d=float3(delta.x,q.y-.7,delta.y);
                    }
                    float density=.014+.022*saturate(1-q.y*.7)+.004*sin(dot(q,float3(2,3,1))+_Time.y*.44);
                    float extinction=exp(-stride*density*_FogAmount);
                    float3 light=float3(.021,.036,.055)+beam*float3(.17,.305,.44)+float3(1.7,.58,.11)*exp(-dot(d,d));
                    fog+=transmission*(1-extinction)*light;
                    transmission*=extinction;
                }
                return float4(fog,transmission*(1-_AOAmount*saturate(occlusion*.155)));
            }
            ENDHLSL
        }
    }
}
