Shader "Emberdelve/AttackRibbon"
{
    Properties { _BaseColor("Warning color", Color) = (1,.12,.08,.6) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off ZTest LEqual Cull Back Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float depth : TEXCOORD0; };
            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(positionOS);
                o.positionCS = pos.positionCS;
                o.depth = -pos.positionVS.z;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // A predicted sweep can extend past the raised shield before contact.
                // Keep the warning in the room and clear of the hands at each camera.
                half opacity = smoothstep(.65, 1.0, i.depth);
                return half4(_BaseColor.rgb, _BaseColor.a * opacity);
            }
            ENDHLSL
        }
    }
}
