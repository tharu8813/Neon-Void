Shader "NeonVoid/Particle"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Name "Particle"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 uv : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                o.uv = i.uv.xyz;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float a;
                if (i.uv.z > 1.5)
                {
                    // Shot trail: bright at the head, gone at the tail, soft across.
                    float t = i.uv.y * 0.5 + 0.5;
                    float side = 1.0 - abs(i.uv.x);
                    a = t * t * side * side * 1.5;
                }
                else if (i.uv.z > 0.5)
                    a = 1.0;
                else
                {
                    float d = saturate(1.0 - length(i.uv.xy));
                    a = d * d * 1.6;
                }
                return half4(i.color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
