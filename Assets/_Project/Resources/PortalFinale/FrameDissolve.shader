Shader "SpatialRift/PortalFinale/FrameDissolve"
{
    Properties
    {
        _BaseMap("Original base map", 2D)="white" {}
        _BaseColor("Original base color", Color)=(0.2,0.2,0.2,1)
        [HDR] _EmissionColor("Original emission",Color)=(0,0,0,1)
        _Metallic("Original metallic",Range(0,1))=0
        _Smoothness("Original smoothness",Range(0,1))=0.35
        _Dissolve("Dissolve",Range(0,1))=0
        _Clock("Sequence clock",Float)=0
        _PortalCenter("Portal world center",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Name "ChromaticDematerialization"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _PortalCenter;
                half4 _BaseColor, _EmissionColor;
                float _Dissolve, _Clock, _Metallic, _Smoothness;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
                return o;
            }
            float hash31(float3 p)
            {
                p=frac(p*0.1031); p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float noise31(float3 p)
            {
                float3 i=floor(p),f=frac(p); f=f*f*(3-2*f);
                float z0=lerp(lerp(hash31(i),hash31(i+float3(1,0,0)),f.x),lerp(hash31(i+float3(0,1,0)),hash31(i+float3(1,1,0)),f.x),f.y);
                float z1=lerp(lerp(hash31(i+float3(0,0,1)),hash31(i+float3(1,0,1)),f.x),lerp(hash31(i+float3(0,1,1)),hash31(i+1),f.x),f.y);
                return lerp(z0,z1,f.z);
            }
            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 offset=i.positionWS-_PortalCenter.xyz;
                float noise=noise31(i.positionWS*14)*0.065+noise31(i.positionWS*43)*0.018;
                float distanceField=saturate(length(offset*float3(0.7,0.42,0.8))*0.60);
                float pattern=saturate(distanceField*0.81+noise+0.025);
                float threshold=lerp(-0.03,1.1,_Dissolve);
                float remaining=pattern-threshold;
                clip(remaining);
                half4 base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor;
                Light mainLight=GetMainLight();
                half3 n=normalize(i.normalWS);
                half3 ambient=max(SampleSH(n),half3(0.02,0.02,0.025));
                half3 view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 halfway=normalize(view+mainLight.direction);
                half metallic=saturate(_Metallic), smoothness=saturate(_Smoothness);
                half3 f0=lerp(half3(0.04,0.04,0.04),base.rgb,metallic);
                half specular=pow(saturate(dot(n,halfway)),lerp(12,128,smoothness*smoothness));
                half3 diffuse=base.rgb*(1-metallic*0.94)*(ambient*0.65+mainLight.color*saturate(dot(n,mainLight.direction))*0.52);
                half3 reflected=max(SampleSH(reflect(-view,n)),0)*f0*lerp(0.12,0.40,smoothness);
                half3 lit=diffuse+reflected+f0*mainLight.color*specular*(0.15+smoothness*0.35)+_EmissionColor.rgb;
                float edge=(1-smoothstep(0,0.008,remaining))*smoothstep(0.001,0.10,_Dissolve);
                float angle=atan2(offset.y,offset.x);
                float3 w=pow(0.5+0.5*cos(angle+float3(0,2.094395,4.188790)+_Clock*0.19),3);
                w/=max(w.x+w.y+w.z,0.001);
                half3 energy=w.x*half3(0.03,0.72,1.5)+w.y*half3(0.85,0.20,1.25)+w.z*half3(1.7,0.01,0.055);
                return half4(lit+energy*edge*0.70,1);
            }
            ENDHLSL
        }
    }
}
