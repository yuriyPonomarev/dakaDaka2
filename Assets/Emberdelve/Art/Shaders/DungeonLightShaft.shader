// Moonlight shafts of the crypt modules in the raid's look (owner, 2 Dec 2026): an additive column whose vertex colour
// alpha fades it at the top and foot; the rim fades with the angle to the view, so the column reads as lit air rather
// than a solid. Fog takes it out with distance like the rest of the raid.
Shader "Emberdelve/Dungeon Light Shaft"
{
    Properties
    {
        _Intensity("Intensity", Float) = 0.6
        _RimPower("Rim Softness", Range(0.5, 6)) = 2.2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Shaft"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _RimPower;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.color = i.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float facing = abs(dot(normalize(i.normalWS), view));
                float body = pow(saturate(facing), _RimPower);
                half3 rgb = i.color.rgb * i.color.a * body * _Intensity;
                rgb = MixFogColor(rgb, half3(0, 0, 0), i.fog);
                return half4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
