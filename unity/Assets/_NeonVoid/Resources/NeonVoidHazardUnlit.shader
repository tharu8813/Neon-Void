Shader "NeonVoid/HazardFloor"
{
    Properties
    {
        _HazardPhase ("Phase (1 warning, 2 active)", Float) = 1
        _HazardProgress ("Phase progress", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "HazardFloor"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HazardPhase;
                float _HazardProgress;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float radius = length(p);
                clip(1.0 - radius);
                float edge = 1.0 - smoothstep(0.985, 1.0, radius);
                float rim = smoothstep(0.88, 0.93, radius);

                // Warning: thin permanent boundary and growing inner disc.
                // Active: filled region with a thick border and static diagonal stripes.
                // Shape and luminance distinguish phases independently of hue or sound.
                if (_HazardPhase < 1.5)
                {
                    float fill = 1.0 - smoothstep(_HazardProgress - 0.02,
                                                 _HazardProgress + 0.02, radius);
                    half3 color = lerp(half3(1.0, 0.61, 0.12),
                                       half3(1.0, 0.94, 0.69), rim);
                    return half4(color, edge * max(rim * 0.98, fill * 0.38));
                }

                float stripes = step(0.7, frac((p.x + p.y) * 7.0 - _Time.y * 0.9));
                float border = smoothstep(0.78, 0.85, radius);
                half3 active = lerp(half3(0.94, 0.12, 0.20),
                                   half3(1.0, 0.88, 0.78), max(stripes * 0.7, border));
                active *= 1.0 + 0.45 * border;
                return half4(active, edge * max(0.58 + stripes * 0.20, border * 0.98));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
