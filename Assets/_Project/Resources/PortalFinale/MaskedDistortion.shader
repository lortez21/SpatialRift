Shader "SpatialRift/PortalFinale/MaskedDistortion"
{
    Properties
    {
        _CutoutTexture("Authored cutout",2D)="white" {}
        _DistortionNoise("Authored distortion normal",2D)="bump" {}
        _DistortionDist("Authored secondary normal",2D)="bump" {}
        _CutoutMaskSelector("Authored mask channel",Vector)=(0,1,0,0)
        _DistUVS("Authored main UV scale",Vector)=(0.3,0.3,0,0)
        _DistUVP("Authored main UV velocity",Vector)=(-0.001,-0.1,0,0)
        _DistDistUVS("Authored secondary UV scale",Vector)=(0.2,0.2,0,0)
        _DistDistUVP("Authored secondary UV velocity",Vector)=(0.001,-0.05,0,0)
        _DistortionDistLerp("Secondary warp",Float)=0.1
        _DistortionLerp("Authored distortion envelope",Float)=0.2
        _DepthFade("Depth fade",Float)=1
        _RefractionStrength("Maximum screen UV displacement",Range(0,0.02))=0.006
        _MaskOpacity("Local refraction opacity",Range(0,1))=0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "MaskedAuthoredRefraction"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_CutoutTexture); SAMPLER(sampler_CutoutTexture);
            TEXTURE2D(_DistortionNoise); SAMPLER(sampler_DistortionNoise);
            TEXTURE2D(_DistortionDist); SAMPLER(sampler_DistortionDist);
            CBUFFER_START(UnityPerMaterial)
                float4 _CutoutTexture_ST, _CutoutMaskSelector;
                float4 _DistUVS, _DistUVP, _DistDistUVS, _DistDistUVP;
                float _DistortionDistLerp, _DistortionLerp, _DepthFade;
                float _RefractionStrength, _MaskOpacity;
            CBUFFER_END

            // The purchased renderer packs UV.xy and Custom1.x into TEXCOORD0.xyz.
            struct Attributes { float4 positionOS:POSITION; float4 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 uv:TEXCOORD1; half4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz);
                o.uv=v.uv.xyz;
                o.color=v.color;
                return o;
            }

            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.uv.xy;
                float4 cutout=SAMPLE_TEXTURE2D(_CutoutTexture,sampler_CutoutTexture,TRANSFORM_TEX(uv,_CutoutTexture));
                float textureMask=saturate(dot(cutout,_CutoutMaskSelector));
                float radial=1-smoothstep(0.54,0.97,length((uv-0.5)*2));
                float2 border=smoothstep(0.025,0.17,uv)*(1-smoothstep(0.83,0.975,uv));
                float envelope=saturate(abs(i.uv.z)*max(_DistortionLerp,0)*5);
                float mask=textureMask*radial*border.x*border.y;
                float alpha=saturate(i.color.a)*mask*envelope*_MaskOpacity;
                clip(alpha-0.001);

                float2 screenUV=GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneDepth=LinearEyeDepth(SampleSceneDepth(screenUV),_ZBufferParams);
                float particleDepth=-TransformWorldToView(i.positionWS).z;
                float soft=saturate((sceneDepth-particleDepth)/max(_DepthFade,0.001));
                alpha*=soft;
                clip(alpha-0.001);

                float2 secondaryUV=uv*_DistDistUVS.xy+_Time.y*_DistDistUVP.xy;
                float2 secondary=UnpackNormalScale(SAMPLE_TEXTURE2D(_DistortionDist,sampler_DistortionDist,secondaryUV),1).xy;
                float2 noiseUV=uv*_DistUVS.xy+_Time.y*_DistUVP.xy+secondary*_DistortionDistLerp;
                float2 normal=UnpackNormalScale(SAMPLE_TEXTURE2D(_DistortionNoise,sampler_DistortionNoise,noiseUV),1).xy;
                float2 offset=clamp(normal,-1,1)*_RefractionStrength*mask*envelope*soft;
                // Preserve image aspect while keeping refraction local and understated.
                offset.x*=min(1,_ScaledScreenParams.y/max(_ScaledScreenParams.x,1));
                return half4(SampleSceneColor(screenUV+offset),alpha);
            }
            ENDHLSL
        }
    }
}
