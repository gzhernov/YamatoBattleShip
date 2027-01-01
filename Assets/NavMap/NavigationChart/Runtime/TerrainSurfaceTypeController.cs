using System;
using System.Collections.Generic;
using UnityEngine;

namespace BattleShip.Navigation
{
    public sealed class TerrainSurfaceTypeController
    {
        public int[,] GetSurfaceTypes(string tileName)
        {
            if (!TryParseTile(tileName, out int west, out int north))
                throw new ArgumentException("Имя квадрата должно иметь вид W158N022 и содержать допустимые координаты.");

            TextAsset config = Resources.Load<TextAsset>("TerrainSurfaceConfig");
            TextAsset map = Resources.Load<TextAsset>("TerrainTypes");
            if (config == null || map == null)
                throw new InvalidOperationException("Не найдены конфигурация или карта типов местности.");

            int width = 0;
            int height = 0;
            int defaultType = 0;
            var conversions = new Dictionary<int, int>();
            string section = "";
            foreach (string raw in config.text.Split('\n'))
            {
                string line = raw.Split(';')[0].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2);
                    continue;
                }
                int equals = line.IndexOf('=');
                if (equals <= 0 || !int.TryParse(line.Substring(equals + 1).Trim(), out int value))
                    continue;
                string key = line.Substring(0, equals).Trim();
                if (section.Equals("Terrain", StringComparison.OrdinalIgnoreCase))
                {
                    if (key.Equals("TypeImageDimX", StringComparison.OrdinalIgnoreCase)) width = value;
                    else if (key.Equals("TypeImageDimY", StringComparison.OrdinalIgnoreCase)) height = value;
                    else if (key.Equals("DefaultTerrType", StringComparison.OrdinalIgnoreCase)) defaultType = value;
                }
                else if (section.Equals("IdxConversion", StringComparison.OrdinalIgnoreCase)
                    && key.StartsWith("IDX ", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(key.Substring(4), out int index))
                    conversions[index] = value;
            }

            byte[] bytes = map.bytes;
            if (width <= 0 || height <= 0 || width % 360 != 0 || height % 180 != 0
                || (long)width * height != bytes.Length)
                throw new InvalidOperationException("Размер карты типов не соответствует конфигурации.");
            int columns = width / 360;
            int rows = height / 180;
            var result = new int[rows, columns];
            int sourceX = (west + 180) * columns;
            int sourceY = (90 - north) * rows;
            for (int z = 0; z < rows; z++)
            {
                int row = sourceY + rows - 1 - z;
                for (int x = 0; x < columns; x++)
                {
                    int index = bytes[row * width + sourceX + x];
                    result[z, x] = conversions.TryGetValue(index, out int type) ? type : defaultType;
                }
            }
            return result;
        }

        private static bool TryParseTile(string name, out int west, out int north)
        {
            west = 0;
            north = 0;
            if (string.IsNullOrWhiteSpace(name))
                return false;
            name = name.Trim().ToUpperInvariant();
            if (name.Length != 8 || (name[0] != 'W' && name[0] != 'E')
                || (name[4] != 'N' && name[4] != 'S')
                || !int.TryParse(name.Substring(1, 3), out int longitude)
                || !int.TryParse(name.Substring(5, 3), out int latitude))
                return false;
            west = name[0] == 'W' ? -longitude : longitude;
            north = name[4] == 'S' ? -latitude : latitude;
            return west >= -180 && west < 180 && north > -90 && north <= 90;
        }
    }
}
