Shader "SpatialRift/PortalEnergy"
{
    Properties
    {
        _BaseColor("Metal / surface", Color) = (0.012,0.018,0.025,1)
        [HDR] _EmissionColor("Emission", Color) = (0.02,0.035,0.05,1)
        _SurfaceNoise("Surface noise", Range(0,1)) = 0
        _PulseOrigin("Pulse origin", Vector) = (0,0,0,0)
        [HDR] _PulseColor("Pulse color", Color) = (0,0.6,1,1)
        _PulseDistance("Pulse distance", Float) = -10
        _PulseWidth("Pulse width", Float) = 0.18
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off ZWrite On
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float2 uv:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _EmissionColor, _PulseColor;
            float4 _PulseOrigin;
            float _PulseDistance, _PulseWidth, _SurfaceNoise;
            CBUFFER_END
            V Vert(A a) { V o; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionWS=TransformObjectToWorld(a.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.positionWS); o.uv=a.uv; return o; }
            half4 Frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float band=1-smoothstep(0,max(0.01,_PulseWidth),abs(distance(i.positionWS,_PulseOrigin.xyz)-_PulseDistance));
                float haze=sin(i.uv.y*19+sin(i.uv.x*13+_Time.y*0.12)*1.4+_Time.y*0.08)*0.5+0.5;
                half3 color=_BaseColor.rgb + _EmissionColor.rgb + _PulseColor.rgb*band*1.8;
                color+=_SurfaceNoise*haze*half3(0.002,0.004,0.006);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
