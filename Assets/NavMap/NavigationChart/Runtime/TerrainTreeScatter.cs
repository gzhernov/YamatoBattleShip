using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BattleShip.Navigation
{
    [DisallowMultipleComponent, RequireComponent(typeof(Terrain))]
    public sealed class TerrainTreeScatter : MonoBehaviour
    {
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

        [SerializeField, InspectorName("Набор растений")] private Plant[] plants = Array.Empty<Plant>();
        [SerializeField, Range(0, 1), InspectorName("Уровень воды"),
            Tooltip("Доля диапазона высот террейна. Посадка начинается выше этого уровня.")]
        private float waterLevel;
        [SerializeField, Range(0, 90), InspectorName("Предельный уклон, градусы")]
        private float maximumSlope = 36f;
        [SerializeField, Min(1), InspectorName("Шаг посадки, м")] private float spacing = 12f;
        [SerializeField, InspectorName("Зерно генерации")] private int seed = 158022;

        [SerializeField, InspectorName("Текстурировать поверхность")]
        private bool textureTerrain = true;
        [SerializeField, InspectorName("Квадрат карты"),
            Tooltip("Западная и северная границы квадрата, например W158N022.")]
        private string tileName = "W158N022";
        [SerializeField, Range(1, 12), InspectorName("Месяц")]
        private int month = 6;
        [SerializeField, Range(1, 31), InspectorName("День")]
        private int day = 15;
        [SerializeField, Range(32, 2048), InspectorName("Разрешение карты покрытий")]
        private int surfaceResolution = 512;
        [SerializeField, InspectorName("Показывать сетку типов местности")]
        private bool showSurfaceGrid;
        [SerializeField, Min(0.01f), InspectorName("Высота сетки над рельефом, м")]
        private float surfaceGridHeight = 10f;
        [SerializeField, InspectorName("Цвет сетки типов местности")]
        private Color surfaceGridColor = Color.yellow;

        private readonly List<TerrainLayer> runtimeLayers = new List<TerrainLayer>();
        private GameObject surfaceGrid;
        private Terrain terrain;
        private TerrainCollider terrainCollider;
        private TerrainData originalData;
        private TerrainData runtimeData;

        private void Start()
        {
            terrain = GetComponent<Terrain>();
            originalData = terrain.terrainData;
            if (originalData == null)
                return;

            var copy = Instantiate(originalData);
            int count = Scatter(copy, plants, waterLevel, maximumSlope, spacing, seed);
            if (count == 0)
                Debug.LogWarning("Для посадки не найдено подходящих точек или префабов.", this);

            int[,] surfaceTypes = null;
            if (textureTerrain || showSurfaceGrid)
            {
                try
                {
                    surfaceTypes = new TerrainSurfaceTypeController().GetSurfaceTypes(tileName);
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"Не удалось определить типы поверхности квадрата {tileName}. {error.Message}", this);
                }
            }
            if (textureTerrain && surfaceTypes != null)
                ApplySurface(copy, surfaceTypes);

            runtimeData = copy;
            terrain.terrainData = copy;
            terrainCollider = GetComponent<TerrainCollider>();
            if (terrainCollider != null && terrainCollider.terrainData == originalData)
                terrainCollider.terrainData = copy;
            if (showSurfaceGrid && surfaceTypes != null)
                surfaceGrid = TerrainSurfaceGridDebug.Create(terrain, surfaceTypes, surfaceGridHeight, surfaceGridColor);

            Debug.Log($"Растительность на террейне: добавлено {count} экземпляров.", this);
        }

        private void ApplySurface(TerrainData data, int[,] types)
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
                    float height = data.GetInterpolatedHeight(u, v) - waterLevel * data.size.y;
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

        public static int Scatter(TerrainData data, IReadOnlyList<Plant> plants, float waterLevel,
            float maximumSlope, float spacing, int seed)
        {
            var prototypes = new List<TreePrototype>(data.treePrototypes);
            var choices = new List<(int prototype, float cumulativeWeight, Vector2 scaleRange)>();
            float totalWeight = 0;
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

                totalWeight += plant.Weight;
                choices.Add((index, totalWeight, plant.ScaleRange));
            }

            if (choices.Count == 0)
                return 0;

            var trees = new List<TreeInstance>(data.treeInstances);
            int startingCount = trees.Count;
            var random = new System.Random(seed);
            Vector3 size = data.size;
            float step = Mathf.Max(1, spacing);
            int columns = Mathf.CeilToInt(size.x / step);
            int rows = Mathf.CeilToInt(size.z / step);
            float noiseOffset = 10f + (float)random.NextDouble() * 100f;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    float x = (column + Mathf.Lerp(0.15f, 0.85f, (float)random.NextDouble())) / columns;
                    float z = (row + Mathf.Lerp(0.15f, 0.85f, (float)random.NextDouble())) / rows;
                    float height = data.GetInterpolatedHeight(x, z) / size.y;
                    if (height <= waterLevel || data.GetSteepness(x, z) > maximumSlope)
                        continue;

                    float density = Mathf.PerlinNoise(noiseOffset + x * size.x / 80f, noiseOffset + z * size.z / 80f);
                    if (random.NextDouble() > Mathf.Lerp(0.25f, 1f, density))
                        continue;

                    float sample = (float)random.NextDouble() * totalWeight;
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

            int added = trees.Count - startingCount;
            if (added > 0)
            {
                data.treePrototypes = prototypes.ToArray();
                data.SetTreeInstances(trees.ToArray(), snapToHeightmap: false);
            }

            return added;
        }

        private void OnDestroy()
        {
            if (runtimeData == null)
                return;

            if (terrain != null && terrain.terrainData == runtimeData)
                terrain.terrainData = originalData;
            if (terrainCollider != null && terrainCollider.terrainData == runtimeData)
                terrainCollider.terrainData = originalData;
            Destroy(runtimeData);
            if (surfaceGrid != null)
                Destroy(surfaceGrid);
            foreach (TerrainLayer layer in runtimeLayers)
                Destroy(layer);
            runtimeLayers.Clear();
        }
    }
}
