Shader "SpatialRift/RevisionE/RedCentralLightning"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite texture", 2D) = "white" {}
        _CrackTex("Original blue lightning (RGB + alpha)", 2D) = "black" {}
        [HDR] _Color("Crimson energy", Color) = (1,0.004,0.015,1)
        _Reveal("Reveal", Float) = -0.1
        _EdgeIntensity("Leading energy", Float) = 0
        _CoreIntensity("Lightning core", Range(0,3)) = 1.35
        _HaloIntensity("Soft red halo", Range(0,1)) = 0.38
        _BranchSpread("Branch spread", Range(0.6,1.8)) = 1.08
        _CenterBow("Broad silhouette centering", Range(0,0.25)) = 0.14
        [HideInInspector] _UseSpatialReveal("Legacy driver", Float) = 0
        [HideInInspector] _OriginWorld("Legacy origin", Vector) = (0,0,0,0)
        [HideInInspector] _FinalePull("Finale contraction", Float) = 0
        [HideInInspector] _FinaleClock("Finale clock", Float) = 0
        [HideInInspector] _FinalePhase("Finale channel", Float) = 0
        [HideInInspector] _FinaleCenter("Finale world centre", Vector) = (0,0,0,0)
        [HideInInspector] _FinaleRight("Finale portal right", Vector) = (1,0,0,0)
        [HideInInspector] _FinaleUp("Finale portal up", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+8" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Pass
        {
            Name "TexturedCrimsonLightning"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 originalWS:TEXCOORD1; half4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_CrackTex);
            SAMPLER(sampler_CrackTex);
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _CrackTex_TexelSize, _OriginWorld;
            float _Reveal, _EdgeIntensity, _CoreIntensity, _HaloIntensity, _BranchSpread, _CenterBow, _UseSpatialReveal;
            float _FinalePull, _FinaleClock, _FinalePhase;
            float4 _FinaleCenter, _FinaleRight, _FinaleUp;
            CBUFFER_END

            float3 FinalePosition(float3 originalWS)
            {
                float pull=saturate(_FinalePull);
                float3 offset=originalWS-_FinaleCenter.xyz;
                float x=dot(offset,_FinaleRight.xyz);
                float y=dot(offset,_FinaleUp.xyz);
                float channel=_FinalePhase*2.094395;
                float sway=sin(y*3.1+_FinaleClock*1.35+channel)*0.018;
                return originalWS+_FinaleRight.xyz*pull*(-0.60*x+sway);
            }

            float2 FinaleUV(float2 uv)
            {
                float ends=sin(saturate(uv.y)*3.141593);
                float sides=smoothstep(0.0,0.12,uv.x)*(1.0-smoothstep(0.88,1.0,uv.x));
                uv.x+=saturate(_FinalePull)*0.012*ends*ends*sides
                    *sin(uv.y*13.5-_FinaleClock*1.7+_FinalePhase*2.094395);
                return uv;
            }

            float FinaleEnergy(float3 originalWS)
            {
                float y=dot(originalWS-_FinaleCenter.xyz,_FinaleUp.xyz);
                float wave=0.5+0.5*cos(y*4.6-_FinaleClock*2.1+_FinalePhase*2.094395);
                return 1.0+saturate(_FinalePull)*(0.22+0.62*pow(wave,6.0));
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.originalWS=TransformObjectToWorld(v.positionOS.xyz);
                if(_FinalePull>0.00001)
                    o.positionCS=TransformWorldToHClip(FinalePosition(o.originalWS));
                o.uv=v.uv;
                o.color=v.color;
                return o;
            }

            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 sampleUV=i.uv;
                if(_FinalePull>0.00001) sampleUV=FinaleUV(sampleUV);
                float progress=saturate((_Reveal+0.1)/0.55);
                float down=1-i.uv.y;
                float row=lerp(220,1445,down);
                // Remove the endpoint lean and a single broad bow. No per-row
                // trunk tracking: local jaggedness and forks remain connected.
                float center=lerp(270.0/1024.0,555.0/1024.0,down);
                float bow=sin(down*3.14159265);
                center-=_CenterBow*bow*bow;
                float2 uv=float2(center+(sampleUV.x-0.5)*_BranchSpread,1-row/1536);
                half4 source=SAMPLE_TEXTURE2D(_CrackTex,sampler_CrackTex,uv);

                // The source already contains its filament and feathered halo.
                // Match the original blue/purple alpha compositing, with no
                // extra dilation, reconstructed glow or middle-lane clipping.
                float visible=1-smoothstep(progress-0.014,progress+0.014,down);
                float ends=smoothstep(0,0.010,i.uv.y)*smoothstep(0,0.006,1-i.uv.y);
                float border=smoothstep(0,0.025,i.uv.x)*smoothstep(0,0.025,1-i.uv.x);
                // The source has a bright fork cut by its left texture edge.
                // Never stretch that edge with Clamp sampling outside the image.
                float sourceDomain=smoothstep(0,0.025,uv.x)*(1-smoothstep(0.975,1,uv.x));
                float tip=exp2(-abs(down-progress)*65)*(1-step(0.999,progress));
                // Original blue RGB retains the fine white filament which was
                // lost in the max-channel grayscale derivative. Its red channel
                // isolates that filament; blue carries the surrounding corona.
                half filament=source.r*_CoreIntensity;
                half3 red=_Color.rgb*(source.b*_HaloIntensity+filament);
                red+=half3(0,0.52,0.65)*filament*(_Color.r/1.15);
                red*=i.color.rgb;
                red*=1+tip*min(_EdgeIntensity,4)*0.08;
                if(_FinalePull>0.00001) red*=FinaleEnergy(i.originalWS);
                half alpha=source.a*saturate(_Color.a)*i.color.a*visible*ends*border*sourceDomain*step(0.0001,progress);
                clip(alpha-0.001);
                return half4(red,alpha);
            }
            ENDHLSL
        }
    }
}
