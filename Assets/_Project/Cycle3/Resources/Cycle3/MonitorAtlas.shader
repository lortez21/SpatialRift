Shader "SpatialRift/MonitorAtlas"
{
    Properties
    {
        [HideInInspector] _AtlasPhaseDissolve("Atlas phase dissolve",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Atlas"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _AtlasPhaseDissolve;
            CBUFFER_END
            float4 _RiftPhaseOrigin, _RiftPhaseColor;
            float _RiftPhaseRadius;
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz);
                o.color=v.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.color.rgb=SRGBToLinear(o.color.rgb);
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 color=half4(i.color.rgb,1);
                // Identical wave/edge maths to LabPhaseDissolve, over the atlas's own vertex colours.
                // Ordinary atlas materials keep the flag at zero and ignore stale global wave values.
                if(_AtlasPhaseDissolve>.5)
                {
                    float3 p=i.positionWS;
                    float grain=sin(p.x*17.1+sin(p.y*23.3))*sin(p.z*19.4+p.y*11.7)*0.035;
                    float d=distance(p,_RiftPhaseOrigin.xyz)+grain-_RiftPhaseRadius;
                    clip(d);
                    float edge=1-smoothstep(0.015,0.15,d);
                    color.rgb=lerp(color.rgb,color.rgb*.25+_RiftPhaseColor.rgb,edge*.85);
                }
                return color;
            }
            ENDHLSL
        }
    }
}
