Shader "NeonVoid/Backdrop"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.16,0.46,0.72,1)
        _Drift ("Camera drift", Vector) = (0,0,0,0)
        _Motion ("Animate", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-100" }
        Pass
        {
            Name "Backdrop"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Drift;
                float _Motion;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 local : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.local = input.positionOS.xz;
                return o;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Line(float v, float w)
            {
                float d = abs(frac(v + 0.5) - 0.5);
                float aa = max(fwidth(v), 0.0005);
                return 1.0 - smoothstep(w, w + aa, d);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local + _Drift.xy;
                float t = _Time.y * _Motion;
                float2 big = p / 6.0;
                float grid = max(Line(big.x, 0.006), Line(big.y, 0.006));
                float2 small = p / 1.5;
                float fine = max(Line(small.x, 0.010), Line(small.y, 0.010));
                // Packets running along a hashed subset of the lattice lines.
                float laneX = floor(big.y + 0.5);
                float hx = Hash(float2(laneX, 3.0));
                float runX = frac(p.x / 48.0 * (hx > 0.5 ? 1.0 : -1.0) - t * (0.05 + hx * 0.10) + hx);
                float packetX = Line(big.y, 0.016) * smoothstep(0.94, 1.0, runX) * step(0.35, hx);
                float laneY = floor(big.x + 0.5);
                float hy = Hash(float2(laneY, 9.0));
                float runY = frac(p.y / 48.0 * (hy > 0.5 ? 1.0 : -1.0) - t * (0.05 + hy * 0.10) + hy);
                float packetY = Line(big.x, 0.016) * smoothstep(0.94, 1.0, runY) * step(0.35, hy);
                // Dim lit cells, so the void has some mass without competing with the floor.
                float2 cell = floor(p / 6.0);
                float h = Hash(cell);
                float blink = 0.5 + 0.5 * sin(t * (0.3 + h) + h * 40.0);
                float2 inCell = abs(frac(p / 6.0) - 0.5);
                float block = step(0.80, h) * step(max(inCell.x, inCell.y), 0.36) * blink;
                half3 base = half3(0.010, 0.014, 0.030) + _Tint.rgb * 0.018;
                half3 color = base + _Tint.rgb * (grid * 0.13 + fine * 0.022 + block * 0.035);
                color += _Tint.rgb * (packetX + packetY) * 0.75;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
