using UnityEditor;
using UnityEngine;

public class NavigationChartShaderGUI : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        foreach (MaterialProperty property in properties)
        {
            if ((property.flags & MaterialProperty.PropFlags.HideInInspector) != 0)
                continue;

            string tooltip = GetTooltip(property.name);
            materialEditor.ShaderProperty(property, new GUIContent(property.displayName, tooltip));
        }
    }

    private static string GetTooltip(string propertyName)
    {
        switch (propertyName)
        {
            case "_ColorPalette": return "Палитра цветов по индексам высот и глубин карты.";
            case "_CoastPalette": return "Маска для определения границ береговой линии по индексам карты.";
            case "_Paper": return "Текстура бумажной фактуры, умножаемая на цвет карты.";
            case "_OutlineStrength": return "Сила береговой обводки. Ноль отключает обводку.";
            case "_PaperStrength": return "Сила влияния бумажной фактуры на цвет карты.";
            case "_CoastCrossWeight": return "Вес различий маски с соседними пикселями сверху, снизу, слева и справа.";
            case "_CoastDiagonalWeight": return "Вес различий маски с четырьмя диагональными соседями.";
            case "_CoastDarkening": return "Сила затемнения найденных границ побережья.";
            default: return string.Empty;
        }
    }
}
