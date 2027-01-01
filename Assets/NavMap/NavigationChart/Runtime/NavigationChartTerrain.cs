using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace BattleShip.Navigation
{
    [DisallowMultipleComponent]
    public sealed class NavigationChartTerrain : MonoBehaviour
    {
        [SerializeField, InspectorName("Навигационная карта")]
        private NavigationChart chart;
        [SerializeField, InspectorName("Камера рельефа"),
            Tooltip("Камера, которая кадрирует выбранный квадрат после построения.")]
        private Camera previewCamera;
        [SerializeField, InspectorName("Палитра высот"),
            Tooltip("Текстура 256 × 1. Каждый пиксель задаёт цвет для своего индекса высоты. Включите чтение и запись в настройках импорта.")]
        private Texture2D heightPalette;
        [SerializeField, Min(1), InspectorName("Ширина рельефа (м)")]
        private float terrainWidth = (float)ChartData.MetresPerDegree;
        [SerializeField, Min(1), InspectorName("Глубина рельефа (м)")]
        private float terrainDepth = (float)ChartData.MetresPerDegree;
        [SerializeField, Min(1), InspectorName("Высота рельефа (м)"),
            Tooltip("Диапазон высот Terrain Height. Значение 0 лежит на основании, значение 255 достигает заданной высоты.")]
        private float terrainHeight = 100f;
        [SerializeField, InspectorName("Резервный уровень воды, м"),
            Tooltip("Используется, если активный океан Crest недоступен.")]
        private float fallbackSeaLevel;

        [Serializable]
        public struct Plant
        {
            [SerializeField, InspectorName("Префаб")] private GameObject prefab;
            [SerializeField, Min(0), InspectorName("Вес выбора")] private float weight;
            [SerializeField, InspectorName("Диапазон масштаба")] private Vector2 scaleRange;

            public Plant(GameObject prefab, float weight, Vector2 scaleRange)
            {
                this.prefab = prefab;
                this.weight = weight;
                this.scaleRange = scaleRange;
            }

            public GameObject Prefab => prefab;
            public float Weight => weight;
            public Vector2 ScaleRange => scaleRange;
        }

        [Serializable]
        private struct ForestProfile
        {
            [SerializeField, InspectorName("Название леса из конфига")] private string forestName;
            [SerializeField, InspectorName("Растения")] private Plant[] plants;
            public string ForestName => forestName;
            public Plant[] Plants => plants;
        }

        [SerializeField, InspectorName("Текстурировать поверхность")] private bool textureTerrain = true;
        [SerializeField, InspectorName("Размещать растительность")] private bool scatterTrees = true;
        [SerializeField, InspectorName("Наборы растений для лесов")] private ForestProfile[] forestProfiles = Array.Empty<ForestProfile>();
        [SerializeField, Range(1, 12), InspectorName("Месяц")] private int month = 6;
        [SerializeField, Range(1, 31), InspectorName("День")] private int day = 15;
        [SerializeField, Range(0, 90), InspectorName("Предельный уклон для растений, градусы")] private float maximumSlope = 36f;
        [SerializeField, Min(1), InspectorName("Шаг посадки, м")] private float spacing = 12f;
        [SerializeField, Min(100), InspectorName("Максимум точек посадки")] private int maxPlantingPoints = 250000;
        [SerializeField, InspectorName("Зерно генерации")] private int seed = 158022;
        [SerializeField, Range(32, 2048), InspectorName("Разрешение карты покрытий")] private int surfaceResolution = 512;
        [SerializeField, InspectorName("Показывать сетку типов местности")] private bool showSurfaceGrid;
        [SerializeField, Min(0.01f), InspectorName("Высота сетки над рельефом, м")] private float surfaceGridHeight = 10f;
        [SerializeField, InspectorName("Цвет сетки типов местности")] private Color surfaceGridColor = Color.yellow;

        private const int TileResolution = TerrainTileDecoder.SampleCount;
        private const int ImportedTextureResolution = 512;
        private const int HeightmapResolution = ImportedTextureResolution + 1;
        private const int AlphamapResolution = 16;
        private const int SeaLevel = 48;
        private const int PaletteSize = 256;
        private static readonly Color32[] DefaultPalette = CreateDefaultPalette();
        private static readonly float[] LinearHeights = CreateLinearHeights();

        private CancellationTokenSource request;
        private string requestedTile;
        private string displayedTile;
        private Vector3 requestedSize;
        private Vector3 displayedSize;
        private Color32[] requestedPalette;
        private Color32[] displayedPalette;
        private Terrain terrain;
        private TerrainData terrainData;
        private TerrainLayer surfaceLayer;
        private Texture2D surfaceTexture;
        private List<TerrainLayer> surfaceLayers = new List<TerrainLayer>();
        private GameObject surfaceGrid;

        private void OnEnable()
        {
            if (chart != null)
                chart.TileSelected += Generate;
        }

        private void OnDisable()
        {
            if (chart != null)
                chart.TileSelected -= Generate;

            request?.Cancel();
            request = null;
        }

        private async void Generate(string tileName)
        {
            Vector3 size = new Vector3(Mathf.Max(1, terrainWidth), Mathf.Max(1, terrainHeight),
                Mathf.Max(1, terrainDepth));
            Color32[] palette = ReadHeightPalette();
            if (request != null && requestedTile == tileName && requestedSize == size
                && palette.SequenceEqual(requestedPalette))
                return;

            request?.Cancel();
            request = null;

            var build = new CancellationTokenSource();
            request = build;
            requestedTile = tileName;
            requestedSize = size;
            requestedPalette = palette;
            CancellationToken token = build.Token;
            string directory = chart.TerrainSourceDirectory;
            try
            {
                TileSurface surface = await Task.Run(() =>
                {
                    using var archive = new TerrainArchiveReader(directory);
                    byte[] samples = archive.ReadTile(tileName);
                    token.ThrowIfCancellationRequested();
                    return BuildSurface(samples, palette, token);
                }, token);
                token.ThrowIfCancellationRequested();
                Show(tileName, size, surface);
                displayedTile = tileName;
                displayedSize = size;
                displayedPalette = palette;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Не удалось построить рельеф квадрата {tileName}. {error.Message}", this);
            }
            finally
            {
                if (request == build)
                    request = null;
                build.Dispose();
            }
        }

        private sealed class TileSurface
        {
            public readonly float[,] Heights = new float[HeightmapResolution, HeightmapResolution];
            public readonly Color32[] Colors = new Color32[TileResolution * TileResolution];
            public float MinHeight = 1f;
            public float MaxHeight;
        }

        private Color32[] ReadHeightPalette()
        {
            if (heightPalette == null)
                return DefaultPalette;

            if (heightPalette.width == PaletteSize && heightPalette.height == 1 && heightPalette.isReadable)
                return heightPalette.GetPixels32();

            Debug.LogWarning("Для палитры высот нужна текстура 256 × 1 с разрешённым чтением. Использую стандартные цвета.", this);
            return DefaultPalette;
        }

        private static Color32[] CreateDefaultPalette()
        {
            var palette = new Color32[PaletteSize];
            var seabed = new Color32(34, 68, 99, 255);
            var shallow = new Color32(91, 152, 163, 255);
            var coast = new Color32(115, 138, 91, 255);
            var highland = new Color32(152, 132, 113, 255);
            for (int index = 0; index < palette.Length; index++)
            {
                palette[index] = index < SeaLevel
                    ? Color32.Lerp(shallow, seabed, (SeaLevel - index) / (float)SeaLevel)
                    : Color32.Lerp(coast, highland, (index - SeaLevel) / (float)(PaletteSize - 1 - SeaLevel));
            }
            return palette;
        }

        private static TileSurface BuildSurface(byte[] samples, Color32[] palette, CancellationToken token)
        {
            var surface = new TileSurface();
            float[] heightmap = ImportHeightmap(samples, token);
            const float heightStep = (float)ImportedTextureResolution / HeightmapResolution;

            for (int z = 0; z < HeightmapResolution; z++)
            {
                token.ThrowIfCancellationRequested();
                float heightZ = Mathf.Clamp((z + 0.5f) * heightStep - 0.5f, 0, ImportedTextureResolution - 1);
                int south = (int)heightZ * ImportedTextureResolution;
                int north = Math.Min(south + ImportedTextureResolution, heightmap.Length - ImportedTextureResolution);
                float weightZ = heightZ - (int)heightZ;
                for (int x = 0; x < HeightmapResolution; x++)
                {
                    float heightX = Mathf.Clamp((x + 0.5f) * heightStep - 0.5f, 0, ImportedTextureResolution - 1);
                    int west = (int)heightX;
                    int east = Math.Min(west + 1, ImportedTextureResolution - 1);
                    float weightX = heightX - west;
                    float height = Bilinear(heightmap[south + west], heightmap[south + east],
                        heightmap[north + west], heightmap[north + east], weightX, weightZ);

                    surface.Heights[z, x] = height;
                    surface.MinHeight = Mathf.Min(surface.MinHeight, height);
                    surface.MaxHeight = Mathf.Max(surface.MaxHeight, height);
                }
            }

            for (int z = 0; z < TileResolution; z++)
            {
                token.ThrowIfCancellationRequested();
                int sourceRow = (TileResolution - 1 - z) * TileResolution;
                int colorRow = z * TileResolution;
                for (int x = 0; x < TileResolution; x++)
                    surface.Colors[colorRow + x] = palette[samples[sourceRow + x]];
            }
            return surface;
        }

        private static float[] ImportHeightmap(byte[] samples, CancellationToken token)
        {
            // Terrain Toolbox читает текстуру 512 × 512 в линейном пространстве и строит сетку 513 × 513.
            var heightmap = new float[ImportedTextureResolution * ImportedTextureResolution];
            const float step = (float)TileResolution / ImportedTextureResolution;
            for (int z = 0; z < ImportedTextureResolution; z++)
            {
                token.ThrowIfCancellationRequested();
                float sourceZ = (z + 0.5f) * step - 0.5f;
                // В архиве первая строка северная, а в Unity север направлен по +Z.
                int south = (TileResolution - 1 - (int)sourceZ) * TileResolution;
                int north = south - TileResolution;
                float weightZ = sourceZ - (int)sourceZ;
                for (int x = 0; x < ImportedTextureResolution; x++)
                {
                    float sourceX = (x + 0.5f) * step - 0.5f;
                    int west = (int)sourceX;
                    float weightX = sourceX - west;
                    float encoded = Bilinear(samples[south + west], samples[south + west + 1],
                        samples[north + west], samples[north + west + 1], weightX, weightZ);
                    heightmap[z * ImportedTextureResolution + x] = LinearHeights[Mathf.RoundToInt(encoded)];
                }
            }
            return heightmap;
        }

        private static float Bilinear(float southWest, float southEast, float northWest, float northEast,
            float weightX, float weightZ)
        {
            float south = Mathf.LerpUnclamped(southWest, southEast, weightX);
            float north = Mathf.LerpUnclamped(northWest, northEast, weightX);
            return Mathf.LerpUnclamped(south, north, weightZ);
        }

        private static float[] CreateLinearHeights()
        {
            var heights = new float[PaletteSize];
            for (int index = 0; index < heights.Length; index++)
            {
                float srgb = index / 255f;
                heights[index] = srgb <= 0.04045f ? srgb / 12.92f
                    : (float)Math.Pow((srgb + 0.055f) / 1.055f, 2.4);
            }
            return heights;
        }

        private void Show(string tileName, Vector3 size, TileSurface surface)
        {
            var data = new TerrainData { name = tileName };
            TerrainLayer layer = null;
            Texture2D texture = null;
            var newLayers = new List<TerrainLayer>();
            int[,] types = null;
            try
            {
                data.heightmapResolution = HeightmapResolution;
                data.size = size;
                data.SetHeights(0, 0, surface.Heights);

                texture = new Texture2D(TileResolution, TileResolution, TextureFormat.RGBA32, true)
                {
                    name = tileName,
                    wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixels32(surface.Colors);
                texture.Apply(true, true);

                layer = new TerrainLayer
                {
                    name = "Палитра высот",
                    diffuseTexture = texture,
                    tileSize = new Vector2(size.x, size.z)
                };
                data.terrainLayers = new[] { layer };
                data.alphamapResolution = AlphamapResolution;
                var weights = new float[AlphamapResolution, AlphamapResolution, 1];
                for (int z = 0; z < AlphamapResolution; z++)
                    for (int x = 0; x < AlphamapResolution; x++)
                        weights[z, x, 0] = 1f;
                data.SetAlphamaps(0, 0, weights);
                if (textureTerrain || scatterTrees || showSurfaceGrid)
                {
                    try
                    {
                        types = new TerrainSurfaceTypeController().GetSurfaceTypes(tileName);
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning($"Не удалось определить типы поверхности квадрата {tileName}. {error.Message}", this);
                    }
                }
                if (types != null && textureTerrain)
                    ApplySurface(data, types, newLayers);
                if (types != null && scatterTrees)
                    ScatterForest(data, types, tileName);
            }
            catch
            {
                Destroy(data);
                Destroy(layer);
                Destroy(texture);
                foreach (TerrainLayer newLayer in newLayers)
                    Destroy(newLayer);
                throw;
            }

            if (terrain == null)
            {
                terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
                terrain.allowAutoConnect = false;
                terrain.materialTemplate = GraphicsSettings.currentRenderPipeline?.defaultTerrainMaterial;
            }
            else
            {
                terrain.terrainData = data;
                terrain.GetComponent<TerrainCollider>().terrainData = data;
            }

            Destroy(terrainData);
            Destroy(surfaceLayer);
            Destroy(surfaceTexture);
            foreach (TerrainLayer oldLayer in surfaceLayers)
                Destroy(oldLayer);
            if (surfaceGrid != null)
                Destroy(surfaceGrid);
            surfaceLayers = newLayers;
            terrainData = data;
            surfaceLayer = layer;
            surfaceTexture = texture;
            terrain.gameObject.name = $"Рельеф {tileName}";
            Crest.OceanRenderer ocean = Crest.OceanRenderer.Instance;
            float seaLevel = fallbackSeaLevel;
            if (ocean != null && ocean.isActiveAndEnabled && ocean.Root != null)
                seaLevel = ocean.SeaLevel;
            else
                Debug.LogWarning("Активный океан Crest не найден. Используется резервный уровень воды.", this);
            float terrainBaseHeight = seaLevel - LinearHeights[SeaLevel] * size.y;
            terrain.transform.position = new Vector3(-size.x / 2f, terrainBaseHeight, -size.z / 2f);
            terrain.treeDistance = Mathf.Max(terrain.treeDistance, 5000f);
            surfaceGrid = showSurfaceGrid && types != null
                ? TerrainSurfaceGridDebug.Create(terrain, types, surfaceGridHeight, surfaceGridColor) : null;

            if (previewCamera != null)
            {
                float minHeight = surface.MinHeight * size.y;
                float maxHeight = surface.MaxHeight * size.y;
                var bounds = new Bounds(new Vector3(0f, (minHeight + maxHeight) / 2f, 0f),
                    new Vector3(size.x, maxHeight - minHeight, size.z));
                FrameTerrain(previewCamera, bounds);
            }
        }

        private void ApplySurface(TerrainData data, int[,] types, List<TerrainLayer> runtimeLayers)
        {
            TextAsset config = Resources.Load<TextAsset>("TerrainSurfaceConfig");
            var general = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var definitions = new Dictionary<int, Dictionary<string, string>>();
            string sectionName = "";
            int date = Mathf.Clamp(month, 1, 12) * 100 + Mathf.Clamp(day, 1, 31);
            foreach (string raw in config.text.Split('\n'))
            {
                string line = raw.Split(';')[0].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    AddSurfaceDefinition(sectionName, section, date, definitions);
                    sectionName = line.Substring(1, line.Length - 2);
                    section.Clear();
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0)
                    continue;
                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).Trim();
                section[key] = value;
                if (sectionName.Equals("Terrain", StringComparison.OrdinalIgnoreCase))
                    general[key] = value;
            }
            AddSurfaceDefinition(sectionName, section, date, definitions);

            float tilesPerKm = ReadSurfaceNumber(general, "TexTilesPerKM", 4f);
            float tileSize = 1000f / Mathf.Max(0.01f, tilesPerKm);
            float shoreHeight = ReadSurfaceNumber(general, "MaxHeightForTex01", 5f);
            float minGradient = ReadSurfaceNumber(general, "MinGradientValue", 0.15f);
            float maxGradient = ReadSurfaceNumber(general, "MaxGradientValue", 0.3f);
            var layerByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var typeLayers = new Dictionary<int, int[]>();
            foreach (int type in types)
            {
                if (typeLayers.ContainsKey(type))
                    continue;
                if (!definitions.TryGetValue(type, out var definition))
                {
                    Debug.LogWarning($"Не найдено покрытие для типа {type} и даты {date:0000}.", this);
                    return;
                }
                var indices = new int[3];
                for (int i = 0; i < indices.Length; i++)
                {
                    if (!definition.TryGetValue($"Tex0{i + 1}", out string path))
                    {
                        Debug.LogWarning($"В конфиге отсутствует текстура для типа {type}.", this);
                        return;
                    }
                    string name = Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
                    if (!layerByName.TryGetValue(name, out int index))
                    {
                        Texture2D texture = Resources.Load<Texture2D>("TerrainTextures/" + name);
                        if (texture == null)
                        {
                            Debug.LogWarning($"Не найдена текстура покрытия {name}.", this);
                            return;
                        }
                        index = runtimeLayers.Count;
                        runtimeLayers.Add(new TerrainLayer
                        {
                            name = name,
                            diffuseTexture = texture,
                            tileSize = new Vector2(tileSize, tileSize)
                        });
                        layerByName.Add(name, index);
                    }
                    indices[i] = index;
                }
                typeLayers.Add(type, indices);
            }

            int resolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(surfaceResolution), 32, 2048);
            data.terrainLayers = runtimeLayers.ToArray();
            data.alphamapResolution = resolution;
            var weights = new float[resolution, resolution, runtimeLayers.Count];
            int rows = types.GetLength(0);
            int columns = types.GetLength(1);
            for (int z = 0; z < resolution; z++)
            {
                float v = (z + 0.5f) / resolution;
                for (int x = 0; x < resolution; x++)
                {
                    float u = (x + 0.5f) / resolution;
                    int[] indices = typeLayers[types[Mathf.Min((int)(v * rows), rows - 1),
                        Mathf.Min((int)(u * columns), columns - 1)]];
                    float height = data.GetInterpolatedHeight(u, v) - LinearHeights[SeaLevel] * data.size.y;
                    float slope = Mathf.Sin(data.GetSteepness(u, v) * Mathf.Deg2Rad);
                    float rock = Mathf.InverseLerp(minGradient, Mathf.Max(minGradient + 0.0001f, maxGradient), slope);
                    float inland = Mathf.InverseLerp(0f, Mathf.Max(0.001f, shoreHeight), height);
                    weights[z, x, indices[0]] += (1f - rock) * (1f - inland);
                    weights[z, x, indices[1]] += (1f - rock) * inland;
                    weights[z, x, indices[2]] += rock;
                }
            }
            data.SetAlphamaps(0, 0, weights);
        }

        private static void AddSurfaceDefinition(string name, Dictionary<string, string> values, int date,
            Dictionary<int, Dictionary<string, string>> definitions)
        {
            if (name.StartsWith("TerrainTypeDef", StringComparison.OrdinalIgnoreCase)
                && values.TryGetValue("TerrainType", out string typeValue)
                && int.TryParse(typeValue, out int type)
                && values.TryGetValue("StartDate", out string startValue)
                && int.TryParse(startValue, out int start) && date >= start
                && values.TryGetValue("EndDate", out string endValue)
                && int.TryParse(endValue, out int end) && date <= end
                && !definitions.ContainsKey(type))
                definitions.Add(type, new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase));
        }

        private static float ReadSurfaceNumber(Dictionary<string, string> values, string key, float fallback)
        {
            return values.TryGetValue(key, out string value)
                && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result)
                ? result : fallback;
        }

        private void ScatterForest(TerrainData data, int[,] types, string tileName)
        {
            TextAsset config = Resources.Load<TextAsset>("TerrainSurfaceConfig");
            var definitions = new Dictionary<int, Dictionary<string, string>>();
            var section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string sectionName = "";
            int date = Mathf.Clamp(month, 1, 12) * 100 + Mathf.Clamp(day, 1, 31);
            foreach (string raw in config.text.Split('\n'))
            {
                string line = raw.Split(';')[0].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    AddSurfaceDefinition(sectionName, section, date, definitions);
                    sectionName = line.Substring(1, line.Length - 2);
                    section.Clear();
                    continue;
                }
                int equals = line.IndexOf('=');
                if (equals > 0)
                    section[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
            }
            AddSurfaceDefinition(sectionName, section, date, definitions);

            var prototypes = new List<TreePrototype>(data.treePrototypes);
            var choicesByType = new Dictionary<int, List<(int prototype, float cumulativeWeight, Vector2 scaleRange)>>();
            foreach (int type in types)
            {
                if (choicesByType.ContainsKey(type))
                    continue;
                var choices = new List<(int prototype, float cumulativeWeight, Vector2 scaleRange)>();
                choicesByType.Add(type, choices);
                if (!definitions.TryGetValue(type, out var definition)
                    || !definition.TryGetValue("ForestName", out string forestName))
                    continue;
                Plant[] plants = null;
                if (forestProfiles != null)
                    foreach (ForestProfile profile in forestProfiles)
                        if (string.Equals(profile.ForestName, forestName, StringComparison.OrdinalIgnoreCase))
                        {
                            plants = profile.Plants;
                            break;
                        }
                if (plants == null || plants.Length == 0)
                {
                    Debug.LogWarning($"Не настроен набор растений для леса {forestName}.", this);
                    continue;
                }
                float total = 0;
                foreach (Plant plant in plants)
                {
                    if (plant.Prefab == null || plant.Weight <= 0)
                        continue;
                    int index = prototypes.FindIndex(prototype => prototype.prefab == plant.Prefab);
                    if (index < 0)
                    {
                        index = prototypes.Count;
                        prototypes.Add(new TreePrototype { prefab = plant.Prefab });
                    }
                    total += plant.Weight;
                    choices.Add((index, total, plant.ScaleRange));
                }
            }
            if (!choicesByType.Values.Any(choices => choices.Count > 0))
                return;

            var trees = new List<TreeInstance>(data.treeInstances);
            int initialCount = trees.Count;
            int tileSeed = seed;
            unchecked { foreach (char c in tileName) tileSeed = tileSeed * 31 + c; }
            var random = new System.Random(tileSeed);
            Vector3 size = data.size;
            int limit = Mathf.Max(100, maxPlantingPoints);
            float step = Mathf.Max(1f, spacing, Mathf.Sqrt((size.x * size.z) / limit));
            int columns = Mathf.Max(1, Mathf.FloorToInt(size.x / step));
            int rows = Mathf.Max(1, Mathf.FloorToInt(size.z / step));
            float offset = 10f + (float)random.NextDouble() * 100f;
            int typeRows = types.GetLength(0);
            int typeColumns = types.GetLength(1);
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    float x = (column + Mathf.Lerp(0.15f, 0.85f, (float)random.NextDouble())) / columns;
                    float z = (row + Mathf.Lerp(0.15f, 0.85f, (float)random.NextDouble())) / rows;
                    int type = types[Mathf.Min((int)(z * typeRows), typeRows - 1),
                        Mathf.Min((int)(x * typeColumns), typeColumns - 1)];
                    var choices = choicesByType[type];
                    if (choices.Count == 0)
                        continue;
                    float height = data.GetInterpolatedHeight(x, z) / size.y;
                    if (height <= LinearHeights[SeaLevel] || data.GetSteepness(x, z) > maximumSlope)
                        continue;
                    float density = Mathf.PerlinNoise(offset + x * size.x / 80f, offset + z * size.z / 80f);
                    if (random.NextDouble() > Mathf.Lerp(0.25f, 1f, density))
                        continue;
                    float sample = (float)random.NextDouble() * choices[choices.Count - 1].cumulativeWeight;
                    var choice = choices[choices.Count - 1];
                    foreach (var option in choices)
                    {
                        if (sample >= option.cumulativeWeight)
                            continue;
                        choice = option;
                        break;
                    }
                    float scale = Mathf.Max(0.01f,
                        Mathf.Lerp(choice.scaleRange.x, choice.scaleRange.y, (float)random.NextDouble()));
                    trees.Add(new TreeInstance
                    {
                        prototypeIndex = choice.prototype,
                        position = new Vector3(x, height, z),
                        rotation = (float)random.NextDouble() * (2f * Mathf.PI),
                        widthScale = scale,
                        heightScale = scale,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }
            if (trees.Count > initialCount)
            {
                data.treePrototypes = prototypes.ToArray();
                data.SetTreeInstances(trees.ToArray(), snapToHeightmap: false);
            }
            Debug.Log($"Растительность квадрата {tileName}: добавлено {trees.Count - initialCount} экземпляров.", this);
        }

        private static void FrameTerrain(Camera camera, Bounds bounds)
        {
            Quaternion rotation = Quaternion.Euler(55, 0, 0);
            Vector3 extents = bounds.extents;
            float distance = extents.magnitude * 2 + 1;
            float halfWidth = ProjectExtent(extents, rotation * Vector3.right);
            float halfHeight = ProjectExtent(extents, rotation * Vector3.up);
            camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
            camera.orthographic = true;
            camera.orthographicSize = 1.2f * Mathf.Max(halfHeight, halfWidth / Mathf.Max(0.001f, camera.aspect));
            camera.nearClipPlane = Mathf.Max(0.01f, distance - extents.magnitude * 1.5f);
            camera.farClipPlane = distance + extents.magnitude * 1.5f;
        }

        private static float ProjectExtent(Vector3 extents, Vector3 axis)
        {
            return Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z;
        }

        private void OnDestroy()
        {
            if (terrain != null)
                Destroy(terrain.gameObject);
            Destroy(terrainData);
            Destroy(surfaceLayer);
            Destroy(surfaceTexture);
            foreach (TerrainLayer layer in surfaceLayers)
                Destroy(layer);
        }
    }
}
