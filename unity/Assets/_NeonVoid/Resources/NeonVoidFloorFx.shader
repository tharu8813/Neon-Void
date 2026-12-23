Shader "NeonVoid/FloorFx"
{
    // Decorative floor light. Additive and below the telegraphs' queue, so it can brighten a
    // warning but never cover one.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+1" }
        Pass
        {
            Name "FloorFx"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 data : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; nointerpolation float4 data : TEXCOORD1; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                o.uv = i.uv.xy;
                o.data = i.data;
                return o;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Ring(float d, float at, float width)
            {
                float x = (d - at) / width;
                return exp(-x * x * 4.0);
            }
            float Polygon(float2 p, float sides)
            {
                float a = atan2(p.x, p.y);
                float sector = 6.2831853 / sides;
                return cos(floor(0.5 + a / sector) * sector - a) * length(p) / cos(sector * 0.5);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float d = length(p);
                float kind = i.data.x, age = saturate(i.data.y);
                float fade = 1.0 - age;
                float ease = 1.0 - fade * fade;
                float a = 0.0;
                if (kind < 0.5)
                {
                    float g = saturate(1.0 - d);
                    a = g * g * fade;
                }
                else if (kind < 1.5)
                {
                    float front = lerp(0.22, 0.94, ease);
                    float cells = Hash(floor(p * 11.0));
                    a = Ring(d, front, 0.09) * 1.25 + saturate(1.0 - d / max(front, 0.01)) * 0.20 * step(0.45, cells);
                    a *= fade;
                }
                else if (kind < 2.5)
                {
                    // +Y of the quad is the facing.
                    float angle = abs(atan2(p.x, p.y));
                    float inside = 1.0 - smoothstep(i.data.z - 0.04, i.data.z, angle);
                    float front = lerp(0.18, 0.97, ease);
                    float edge = smoothstep(i.data.z - 0.14, i.data.z - 0.03, angle);
                    float streak = 0.55 + 0.45 * step(0.55, Hash(float2(floor(angle * 26.0), 3.0)));
                    a = (Ring(d, front, 0.13) * 1.3 + smoothstep(front - 0.55, front, d) * step(d, front) * 0.42 * streak + edge * step(d, front) * 0.35) * inside * fade;
                }
                else if (kind < 3.5)
                {
                    float h = Polygon(p, 6.0);
                    float2 q = p * 5.0;
                    float cells = step(0.80, max(frac(q.x), frac(q.y + floor(q.x) * 0.5)));
                    a = (Ring(h, lerp(0.55, 0.88, ease), 0.06) * 1.3 + step(h, 0.88) * (0.10 + cells * 0.22)) * fade;
                }
                else if (kind < 4.5)
                {
                    float2 q = abs(frac(p * 3.0 + float2(0.5, 0.5 - age * 1.6)) - 0.5);
                    float plus = step(min(q.x, q.y), 0.09) * step(max(q.x, q.y), 0.28);
                    a = (plus * 0.75 + Ring(d, lerp(0.4, 0.92, ease), 0.07) + saturate(1.0 - d) * 0.35) * step(d, 0.98) * fade;
                }
                else if (kind < 5.5)
                {
                    float s = max(abs(p.x), abs(p.y));
                    a = (Ring(s, lerp(0.15, 0.92, ease), 0.05) * 1.3 + Ring(s, lerp(0.05, 0.62, ease), 0.04) * 0.7) * fade;
                }
                else
                {
                    float front = lerp(0.95, 0.05, ease);
                    float swirl = step(0.6, frac(atan2(p.x, p.y) * 1.2732 + d * 2.0 - age * 3.0));
                    a = (Ring(d, front, 0.08) * 1.4 + step(d, front) * swirl * 0.30) * fade;
                }
                return half4(i.color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
