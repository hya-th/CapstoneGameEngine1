Shader "NightRun/Spark"
{
    Properties { _MainTex("Texture", 2D) = "white" {} _Intensity("Intensity", Float) = 2 [PerRendererData] _ShowFade("Show Fade", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST; float _Intensity; float _ShowFade;
            CBUFFER_END
            Varyings vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.world=TransformObjectToWorld(v.positionOS.xyz); o.color=v.color; o.uv=TRANSFORM_TEX(v.uv,_MainTex); return o; }
            half4 frag(Varyings i):SV_Target { half4 t=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv); return half4(i.color.rgb*i.color.rgb*t.rgb*_Intensity,i.color.a*sqrt(saturate(t.a))*_ShowFade); }
            ENDHLSL
        }
    }
}
