using UnityEditor;
using UnityEngine;

namespace BattleShip.Navigation.Editor
{
    internal sealed class NavigationChartPaletteImporter : AssetPostprocessor
    {
        private const string PalettePath = "Assets/NavMap/NavigationChart/Resources/NavigationChartPalette/";

        private void OnPreprocessTexture()
        {
            if (assetPath != PalettePath + "gradient.tga" && assetPath != PalettePath + "gradient3.tga")
                return;

            var importer = (TextureImporter)assetImporter;
            importer.sRGBTexture = assetPath == PalettePath + "gradient.tga";
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Point;
        }
    }
}
