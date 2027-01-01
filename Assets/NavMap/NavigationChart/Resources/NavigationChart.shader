Shader "BattleShip/NavigationChart"
{
    Properties
    {
        [HideInInspector] _MainTex ("Индексы высот и глубин", 2D) = "black" {}
        _ColorPalette ("Цветовая палитра", 2D) = "white" {}
        _CoastPalette ("Маска побережья", 2D) = "black" {}
        _Paper ("Фактура карты", 2D) = "white" {}
        _OutlineStrength ("Интенсивность береговой обводки", Range(0, 1)) = 1
        _PaperStrength ("Интенсивность фактуры карты", Range(0, 1)) = 0.55
        _CoastCrossWeight ("Вес соседних пикселей берега", Range(0, 2)) = 0.5
        _CoastDiagonalWeight ("Вес диагональных пикселей берега", Range(0, 2)) = 0.8
        _CoastDarkening ("Затемнение береговой линии", Range(0, 1)) = 0.78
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
            float _PaperStrength;
            float _CoastCrossWeight;
            float _CoastDiagonalWeight;
            float _CoastDarkening;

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
                // Вес соседних отсчётов задаётся в материале карты.
                float crossDifference = abs(center - CoastMask(uv + horizontal))
                    + abs(center - CoastMask(uv - horizontal))
                    + abs(center - CoastMask(uv + vertical))
                    + abs(center - CoastMask(uv - vertical));
                float diagonals = abs(center - CoastMask(uv + horizontal + vertical))
                    + abs(center - CoastMask(uv + horizontal - vertical))
                    + abs(center - CoastMask(uv - horizontal + vertical))
                    + abs(center - CoastMask(uv - horizontal - vertical));
                return saturate(crossDifference * _CoastCrossWeight + diagonals * _CoastDiagonalWeight);
            }

            fixed4 RenderChart(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float paletteU = (HeightIndex(uv) + 0.5) / 256.0;
                float3 fill = tex2D(_ColorPalette, float2(paletteU, 0.5)).rgb;
                float3 paper = lerp(1.0, tex2D(_Paper, uv).rgb, _PaperStrength);
                float shade = 1.0 - CoastEdge(uv) * _OutlineStrength * _CoastDarkening;
                return float4(fill * paper * shade, 1.0);
            }
            ENDCG
        }
    }
    CustomEditor "NavigationChartShaderGUI"
}
