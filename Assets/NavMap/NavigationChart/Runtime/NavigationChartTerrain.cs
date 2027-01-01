using System;
using System.Linq;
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
        [SerializeField, InspectorName("Шейдер рельефа")]
        private Shader terrainShader;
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

        private const int TileResolution = TerrainTileDecoder.SampleCount;
        private const int ImportedTextureResolution = 512;
        private const int MeshResolution = ImportedTextureResolution + 1;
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
        private GameObject terrain;
        private MeshFilter meshFilter;
        private Material material;
        private Texture2D surfaceTexture;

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
            if (displayedTile == tileName && displayedSize == size && palette.SequenceEqual(displayedPalette))
                return;

            var build = new CancellationTokenSource();
            request = build;
            requestedTile = tileName;
            requestedSize = size;
            requestedPalette = palette;
            CancellationToken token = build.Token;
            string directory = chart.TerrainSourceDirectory;
            try
            {
                Geometry geometry = await Task.Run(() =>
                {
                    using var archive = new TerrainArchiveReader(directory);
                    byte[] samples = archive.ReadTile(tileName);
                    token.ThrowIfCancellationRequested();
                    return BuildGeometry(samples, size, palette, token);
                }, token);
                token.ThrowIfCancellationRequested();
                Show(tileName, geometry);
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

        private sealed class Geometry
        {
            public readonly Vector3[] Vertices = new Vector3[MeshResolution * MeshResolution];
            public readonly Vector2[] UVs = new Vector2[MeshResolution * MeshResolution];
            public readonly Color32[] Colors = new Color32[TileResolution * TileResolution];
            public readonly int[] Triangles = new int[(MeshResolution - 1) * (MeshResolution - 1) * 6];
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

        private static Geometry BuildGeometry(byte[] samples, Vector3 size, Color32[] palette, CancellationToken token)
        {
            var geometry = new Geometry();
            float[] heightmap = ImportHeightmap(samples, token);
            float spacingX = size.x / (MeshResolution - 1);
            float spacingZ = size.z / (MeshResolution - 1);
            const float colorOffset = 0.5f / TileResolution;
            const float colorStep = (TileResolution - 1f) / (MeshResolution - 1) / TileResolution;
            const float heightStep = (float)ImportedTextureResolution / MeshResolution;
            int triangle = 0;

            for (int z = 0; z < MeshResolution; z++)
            {
                token.ThrowIfCancellationRequested();
                float heightZ = Mathf.Clamp((z + 0.5f) * heightStep - 0.5f, 0, ImportedTextureResolution - 1);
                int south = (int)heightZ * ImportedTextureResolution;
                int north = Math.Min(south + ImportedTextureResolution, heightmap.Length - ImportedTextureResolution);
                float weightZ = heightZ - (int)heightZ;
                for (int x = 0; x < MeshResolution; x++)
                {
                    float heightX = Mathf.Clamp((x + 0.5f) * heightStep - 0.5f, 0, ImportedTextureResolution - 1);
                    int west = (int)heightX;
                    int east = Math.Min(west + 1, ImportedTextureResolution - 1);
                    float weightX = heightX - west;
                    float height = Bilinear(heightmap[south + west], heightmap[south + east],
                        heightmap[north + west], heightmap[north + east], weightX, weightZ) * size.y;

                    int vertex = z * MeshResolution + x;
                    geometry.Vertices[vertex] = new Vector3(x * spacingX - size.x / 2, height,
                        z * spacingZ - size.z / 2);
                    geometry.UVs[vertex] = new Vector2(colorOffset + x * colorStep, colorOffset + z * colorStep);

                    if (z == MeshResolution - 1 || x == MeshResolution - 1)
                        continue;

                    int northWest = vertex + MeshResolution;
                    geometry.Triangles[triangle++] = vertex;
                    geometry.Triangles[triangle++] = northWest;
                    geometry.Triangles[triangle++] = vertex + 1;
                    geometry.Triangles[triangle++] = vertex + 1;
                    geometry.Triangles[triangle++] = northWest;
                    geometry.Triangles[triangle++] = northWest + 1;
                }
            }

            for (int z = 0; z < TileResolution; z++)
            {
                token.ThrowIfCancellationRequested();
                int sourceRow = (TileResolution - 1 - z) * TileResolution;
                int colorRow = z * TileResolution;
                for (int x = 0; x < TileResolution; x++)
                    geometry.Colors[colorRow + x] = palette[samples[sourceRow + x]];
            }
            return geometry;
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

        private void Show(string tileName, Geometry geometry)
        {
            if (terrain == null)
            {
                Material defaultMaterial = GraphicsSettings.currentRenderPipeline?.defaultMaterial;
                Shader shader = terrainShader;
                if (shader == null && defaultMaterial == null)
                {
                    string shaderName = GraphicsSettings.currentRenderPipeline != null
                        ? "Universal Render Pipeline/Lit"
                        : "Standard";
                    shader = Shader.Find(shaderName);
                    if (shader == null)
                        throw new InvalidOperationException("Назначьте шейдер рельефа в настройках карты.");
                }
                material = shader != null ? new Material(shader) : new Material(defaultMaterial);
                terrain = new GameObject("Рельеф", typeof(MeshFilter), typeof(MeshRenderer));
                meshFilter = terrain.GetComponent<MeshFilter>();
                terrain.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            var mesh = new Mesh { name = tileName, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = geometry.Vertices;
            mesh.uv = geometry.UVs;
            mesh.triangles = geometry.Triangles;
            mesh.RecalculateNormals();
            Bounds bounds = mesh.bounds;

            var texture = new Texture2D(TileResolution, TileResolution, TextureFormat.RGBA32, true)
            {
                name = tileName,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(geometry.Colors);
            texture.Apply(true, true);

            Mesh previousMesh = meshFilter.sharedMesh;
            Texture2D previousTexture = surfaceTexture;
            meshFilter.sharedMesh = mesh;
            surfaceTexture = texture;
            material.mainTexture = texture;
            terrain.name = $"Рельеф {tileName}";
            Destroy(previousMesh);
            Destroy(previousTexture);

            if (previewCamera != null)
                FrameTerrain(previewCamera, bounds);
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
            if (meshFilter != null)
                Destroy(meshFilter.sharedMesh);
            Destroy(surfaceTexture);
            Destroy(material);
            Destroy(terrain);
        }
    }
}
