using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BattleShip.Navigation
{
    internal sealed class TerrainSurfaceGridDebug : MonoBehaviour
    {
        private static readonly int[] DigitSegments =
        {
            0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f
        };

        private Mesh gridMesh;
        private Material gridMaterial;

        public static GameObject Create(Terrain terrain, int[,] types, float heightOffset, Color color)
        {
            TerrainData data = terrain.terrainData;
            int rows = types.GetLength(0);
            int columns = types.GetLength(1);
            if (rows == 0 || columns == 0)
                return null;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            if (shader == null)
            {
                Debug.LogWarning("Не найден шейдер для отладочной сетки типов местности.", terrain);
                return null;
            }

            var gridObject = new GameObject("Отладочная сетка типов местности");
            gridObject.transform.SetParent(terrain.transform, false);
            var grid = gridObject.AddComponent<TerrainSurfaceGridDebug>();
            grid.gridMesh = new Mesh { name = "Сетка типов местности" };
            grid.gridMaterial = new Material(shader) { name = "Материал сетки типов местности" };
            if (grid.gridMaterial.HasProperty("_BaseColor"))
                grid.gridMaterial.SetColor("_BaseColor", color);
            else
                grid.gridMaterial.color = color;

            int heightResolution = data.heightmapResolution;
            float[,] heights = data.GetHeights(0, 0, heightResolution, heightResolution);
            float maxHeight = 0f;
            foreach (float height in heights)
                maxHeight = Mathf.Max(maxHeight, height);
            float y = maxHeight * data.size.y + Mathf.Max(0.01f, heightOffset);
            float cellWidth = data.size.x / columns;
            float cellDepth = data.size.z / rows;
            float lineWidth = Mathf.Min(cellWidth, cellDepth) * 0.012f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            for (int x = 0; x <= columns; x++)
                AddRectangle(vertices, triangles, x * cellWidth - lineWidth / 2f, 0f,
                    x * cellWidth + lineWidth / 2f, data.size.z, y);
            for (int z = 0; z <= rows; z++)
                AddRectangle(vertices, triangles, 0f, z * cellDepth - lineWidth / 2f,
                    data.size.x, z * cellDepth + lineWidth / 2f, y);

            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < columns; x++)
                {
                    string label = types[z, x].ToString();
                    float digitHeight = Mathf.Min(cellDepth * 0.32f, cellWidth * 0.55f / label.Length);
                    float digitWidth = digitHeight * 0.55f;
                    float gap = digitWidth * 0.25f;
                    float width = label.Length * digitWidth + (label.Length - 1) * gap;
                    float startX = (x + 0.5f) * cellWidth - width / 2f;
                    float startZ = (z + 0.5f) * cellDepth - digitHeight / 2f;
                    for (int i = 0; i < label.Length; i++)
                    {
                        int digit = label[i] - '0';
                        if (digit >= 0 && digit < DigitSegments.Length)
                            AddDigit(vertices, triangles, digit, startX + i * (digitWidth + gap), startZ,
                                digitWidth, digitHeight, y, lineWidth);
                    }
                }
            }

            grid.gridMesh.SetVertices(vertices);
            grid.gridMesh.SetTriangles(triangles, 0);
            grid.gridMesh.RecalculateBounds();
            gridObject.AddComponent<MeshFilter>().sharedMesh = grid.gridMesh;
            MeshRenderer renderer = gridObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = grid.gridMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return gridObject;
        }

        private static void AddDigit(List<Vector3> vertices, List<int> triangles, int digit,
            float x, float z, float width, float height, float y, float thickness)
        {
            int segments = DigitSegments[digit];
            float t = Mathf.Min(thickness, width * 0.2f);
            if ((segments & 0x01) != 0) AddRectangle(vertices, triangles, x, z + height - t, x + width, z + height, y);
            if ((segments & 0x02) != 0) AddRectangle(vertices, triangles, x + width - t, z + height / 2f, x + width, z + height, y);
            if ((segments & 0x04) != 0) AddRectangle(vertices, triangles, x + width - t, z, x + width, z + height / 2f, y);
            if ((segments & 0x08) != 0) AddRectangle(vertices, triangles, x, z, x + width, z + t, y);
            if ((segments & 0x10) != 0) AddRectangle(vertices, triangles, x, z, x + t, z + height / 2f, y);
            if ((segments & 0x20) != 0) AddRectangle(vertices, triangles, x, z + height / 2f, x + t, z + height, y);
            if ((segments & 0x40) != 0) AddRectangle(vertices, triangles, x, z + height / 2f - t / 2f, x + width, z + height / 2f + t / 2f, y);
        }

        private static void AddRectangle(List<Vector3> vertices, List<int> triangles,
            float x0, float z0, float x1, float z1, float y)
        {
            int first = vertices.Count;
            vertices.Add(new Vector3(x0, y, z0));
            vertices.Add(new Vector3(x0, y, z1));
            vertices.Add(new Vector3(x1, y, z1));
            vertices.Add(new Vector3(x1, y, z0));
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        private void OnDestroy()
        {
            Destroy(gridMesh);
            Destroy(gridMaterial);
        }
    }
}
