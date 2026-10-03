Shader "SpatialRift/LabPhaseDissolve"
{
    Properties
    {
        _BaseMap("Albedo",2D)="white"{}
        _BaseColor("Color",Color)=(1,1,1,1)
        _Cutoff("Cutoff",Float)=0.5
        _Smoothness("Smoothness",Float)=0.4
        _Metallic("Metallic",Float)=0
        _MetallicGlossMap("Metallic map",2D)="white"{}
        _SpecColor("Specular",Color)=(0.2,0.2,0.2,1)
        _SpecGlossMap("Spec map",2D)="white"{}
        _BumpScale("Normal scale",Float)=1
        _BumpMap("Normal",2D)="bump"{}
        _OcclusionStrength("Occlusion",Float)=1
        _OcclusionMap("AO",2D)="white"{}
        _EmissionColor("Emission",Color)=(0,0,0,1)
        _EmissionMap("Emission map",2D)="white"{}
        _Cull("Cull",Float)=2
        _Surface("Surface",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull] ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment PhaseFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            float4 _RiftPhaseOrigin, _RiftPhaseColor;
            float _RiftPhaseRadius;
            void PhaseFragment(Varyings input, out half4 color : SV_Target0)
            {
                float3 p=input.positionWS;
                float grain=sin(p.x*17.1+sin(p.y*23.3))*sin(p.z*19.4+p.y*11.7)*0.035;
                float d=distance(p,_RiftPhaseOrigin.xyz)+grain-_RiftPhaseRadius;
                clip(d);
                LitPassFragment(input,color);
                float edge=1-smoothstep(0.015,0.15,d);
                color.rgb=lerp(color.rgb,color.rgb*.25+_RiftPhaseColor.rgb,edge*.85);
            }
            ENDHLSL
        }
    }
}
