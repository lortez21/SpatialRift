Shader "SpatialRift/PhaseBarrier"
{
    Properties { _BaseColor("Color",Color)=(.035,.4,.65,.36) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            V Vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(i.p.xyz);o.uv=i.uv;return o;}
            half4 Frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=i.uv*2-1;float r=length(p);clip(.96-r);
                float grid=pow(abs(sin(p.x*22)*sin(p.y*22)),12);
                float scan=pow(.5+.5*sin(r*30-_Time.y*2.2),12);
                float edge=smoothstep(.78,.95,r);
                return half4(_BaseColor.rgb*(.6+grid*.25+scan*.3+edge*.6),_BaseColor.a*(.45+grid*.3+edge*.5));
            }
            ENDHLSL
        }
    }
}
