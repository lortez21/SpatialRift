Shader "SpatialRift/PhaseEcho"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.2,0.7,0.8,1)
        _Opacity ("Opacity", Range(0,1)) = 1
        _Dissolve ("Dissolve", Range(0,1)) = 0
        _Scan ("Scan lines", Range(0,1)) = 0.08
        _TextureFloor ("Echo albedo floor", Range(0,1)) = 0
        _UseTextureAlpha ("Use source texture alpha", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST, _BaseColor;
            float _Opacity, _Dissolve, _Scan, _TextureFloor, _UseTextureAlpha;
            CBUFFER_END
            Varyings vert(Attributes a)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(a.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.world);
                o.uv=TRANSFORM_TEX(a.uv,_MainTex);o.color=a.color;return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                tex.rgb=max(tex.rgb,_TextureFloor.xxx);
                tex.a=lerp(1,tex.a,_UseTextureAlpha);
                // Imported LAB meshes have no color channel; per-renderer tint is authoritative.
                half4 c=tex*_BaseColor;
                float noise=frac(sin(dot(floor(i.world*120),float3(12.9,78.2,38.7)))*43758.5);
                clip(noise-_Dissolve+.001);
                c.rgb*=1-_Scan*(.5+.5*sin(i.world.y*150-_Time.y*2));
                c.a*=_Opacity*(1-_Dissolve);return c;
            }
            ENDHLSL
        }
    }
}
