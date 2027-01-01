using System;
using System.Collections.Generic;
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
            {
                Destroy(copy);
                Debug.LogWarning("Для посадки не найдено подходящих точек или префабов.", this);
                return;
            }

            runtimeData = copy;
            terrain.terrainData = copy;
            terrainCollider = GetComponent<TerrainCollider>();
            if (terrainCollider != null && terrainCollider.terrainData == originalData)
                terrainCollider.terrainData = copy;

            Debug.Log($"Растительность на террейне: добавлено {count} экземпляров.", this);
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
        }
    }
}
