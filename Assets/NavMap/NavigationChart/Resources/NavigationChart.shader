Shader "BattleShip/NavigationChart"
{
    Properties
    {
        _MainTex ("Индексы высот и глубин", 2D) = "black" {}
        _ColorPalette ("Цветовая палитра", 2D) = "white" {}
        _CoastPalette ("Маска побережья", 2D) = "black" {}
        _Paper ("Фактура карты", 2D) = "white" {}
        _OutlineStrength ("Интенсивность береговой обводки", Range(0, 1)) = 1
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment RenderChart
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _ColorPalette;
            sampler2D _CoastPalette;
            sampler2D _Paper;
            float4 _MainTex_TexelSize;
            float _OutlineStrength;

            float HeightIndex(float2 uv)
            {
                return floor(tex2D(_MainTex, uv).r * 255.0 + 0.5);
            }

            float CoastMask(float2 uv)
            {
                float paletteU = (HeightIndex(uv) + 0.5) / 256.0;
                return tex2D(_CoastPalette, float2(paletteU, 0.5)).r;
            }

            float CoastEdge(float2 uv)
            {
                float2 stepSize = abs(_MainTex_TexelSize.xy);
                float2 horizontal = float2(stepSize.x, 0);
                float2 vertical = float2(0, stepSize.y);
                float center = CoastMask(uv);
                // Шейдер SH4 взвешивает две группы соседних отсчётов с коэффициентами 0,5 и 0,8.
                float crossDifference = abs(center - CoastMask(uv + horizontal))
                    + abs(center - CoastMask(uv - horizontal))
                    + abs(center - CoastMask(uv + vertical))
                    + abs(center - CoastMask(uv - vertical));
                float diagonals = abs(center - CoastMask(uv + horizontal + vertical))
                    + abs(center - CoastMask(uv + horizontal - vertical))
                    + abs(center - CoastMask(uv - horizontal + vertical))
                    + abs(center - CoastMask(uv - horizontal - vertical));
                return saturate(crossDifference * 0.5 + diagonals * 0.8);
            }

            fixed4 RenderChart(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float paletteU = (HeightIndex(uv) + 0.5) / 256.0;
                float3 fill = tex2D(_ColorPalette, float2(paletteU, 0.5)).rgb;
                float3 paper = lerp(1.0, tex2D(_Paper, uv).rgb, 0.55);
                float shade = 1.0 - CoastEdge(uv) * _OutlineStrength * 0.78;
                return float4(fill * paper * shade, 1.0);
            }
            ENDCG
        }
    }
}
