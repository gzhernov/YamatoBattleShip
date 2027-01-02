using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BattleShip.Navigation
{
    [DisallowMultipleComponent]
    public sealed class NavigationChart : MonoBehaviour
    {
        [SerializeField, InspectorName("Область карты"),
            Tooltip("Область внутри отдельного Canvas, в которой рисуется карта и работают её инструменты.")]
        private RectTransform mapViewport;

        [SerializeField] private string terrainDirectory = "";
        [SerializeField, Range(-180, 180)] private float startLongitude = 17;
        [SerializeField, Range(-90, 90)] private float startLatitude = 43;
        [SerializeField, Range(1, 15)] private int startZoom = 1;
        [SerializeField, InspectorName("Материал карты"),
            Tooltip("Материал с палитрами, фактурой и настройками береговой обводки.")]
        private Material chartMaterial;
        [Header("Маркеры карты")]
        [SerializeField, Range(0.5f, 4f), InspectorName("Толщина линий"),
            Tooltip("Толщина крестиков, окружностей, радиусов, стрелок и маршрута.")]
        [FormerlySerializedAs("compassLineThickness")]
        private float markerLineThickness = 1.1f;
        [SerializeField, InspectorName("Цвет сохранённых линий"),
            Tooltip("Цвет сохранённых меток, окружностей, маршрута и подписей.")]
        [FormerlySerializedAs("compassSavedLineColor")]
        private Color markerSavedLineColor = new Color32(45, 48, 45, 255);
        [SerializeField, InspectorName("Цвет активных линий"),
            Tooltip("Цвет последней метки, активного построения и подписей.")]
        [FormerlySerializedAs("compassActiveLineColor")]
        private Color markerActiveLineColor = new Color32(153, 38, 31, 255);

        private static readonly Color Background = new Color32(32, 62, 69, 255);
        private static readonly ChartView OverviewView = new ChartView(0, 0, 360, 180, 0, 2160, 1080);

        private const int OwnShipStartScale = 20;
        private const int PlayerMarkerSize = 32;

        private const double RasterPadding = 1.4;
        private const double RasterRefreshFraction = 0.09;
        private const float SelectionClickToleranceSquared = 25f;
        private static readonly Color SelectionOutline = new Color32(220, 35, 30, 255);

        public string SelectedTileName => selectedTileName;
        public event Action<string> TileSelected;

        internal string TerrainSourceDirectory => sourceDirectory ?? ResolveTerrainDirectory();

        private double longitude, latitude;
        private readonly List<ChartMarker> markers = new List<ChartMarker>();
        private int zoom;
        private string sourceDirectory, failure;
        private ChartData data;
        private Task<byte[]> pending;
        private CancellationTokenSource lifetime;
        private ChartView requested, displayed;
        private Texture2D indices;
        private RenderTexture overview;
        private RenderTexture painted;
        private Material material;
        private Vector2 lastPointer;
        private Vector2 currentPointer;
        private bool drag;
        private Texture2D defaultCursor, dragCursor;
        private Texture2D mapCursor;
        private Texture2D playerMarkerTexture;
        private bool mapCursorHidden, previousCursorVisible;
        private bool selectionCandidate;
        private Vector2 selectionPressPointer;
        private int selectedWest, selectedNorth;
        private string selectedTileName;
        private ChartLabelStyle statusStyle;
        private NavigationChartCanvas canvasDrawing;
        private Canvas mapCanvas;
        private readonly NavigationChartGrid grid = new NavigationChartGrid();
        private readonly NavigationChartPencil pencil = new NavigationChartPencil();
        private readonly NavigationChartCompass compass = new NavigationChartCompass();
        private readonly NavigationChartRoute route = new NavigationChartRoute();
        private readonly NavigationChartEraser eraser = new NavigationChartEraser();
        private readonly NavigationChartRuler ruler = new NavigationChartRuler();
        private readonly NavigationChartProtractor protractor = new NavigationChartProtractor();

        private Rect Viewport => mapViewport != null ? new Rect(Vector2.zero, mapViewport.rect.size) : default;
        private bool ViewportVisible => mapViewport != null && mapViewport.gameObject.activeInHierarchy
            && mapCanvas != null && mapCanvas.isActiveAndEnabled;
        private bool AnyToolActive => pencil.IsActive || compass.IsActive || route.IsActive
            || eraser.IsActive || ruler.IsActive || protractor.IsActive;
        private double PixelsPerDegree => ChartData.MetresPerDegree / ChartData.Zooms[zoom] * (Viewport.width / 1050.0);

        public void RegisterMarker(ChartMarker marker)
        {
            if (marker == null || markers.Contains(marker))
                return;

            markers.Add(marker);
            if (marker.Type == ChartMarkerType.PlayerShip && isActiveAndEnabled)
                FocusPlayerMarker();
        }

        public void UnregisterMarker(ChartMarker marker)
        {
            markers.Remove(marker);
        }

        private void OnEnable()
        {
            failure = null;
            if (mapViewport == null)
                mapViewport = GetComponent<RectTransform>();
            mapCanvas = mapViewport != null ? mapViewport.GetComponentInParent<Canvas>() : null;
            if (mapCanvas == null)
            {
                failure = "Для навигационной карты нужна область RectTransform внутри Canvas.";
                Debug.LogError(failure, this);
                return;
            }
            canvasDrawing = new NavigationChartCanvas(mapViewport);
            defaultCursor = Resources.Load<Texture2D>("NavigationChartTools/MouseCurs/Default");
            dragCursor = Resources.Load<Texture2D>("NavigationChartTools/MouseCurs/Drag");
            pencil.Load();
            compass.Load();
            route.Load();
            eraser.Load();
            ruler.Load();
            protractor.Load();
            zoom = Mathf.Clamp(startZoom - 1, 0, ChartData.Zooms.Length - 1);
            longitude = startLongitude;
            latitude = startLatitude;
            FocusPlayerMarker();
            failure = null;
            requested = default;
            displayed = default;
            selectedTileName = null;
            selectionCandidate = false;
            lifetime = new CancellationTokenSource();
            sourceDirectory = ResolveTerrainDirectory();
            if (chartMaterial == null)
            {
                failure = "Не назначен материал навигационной карты.";
                return;
            }
            if (chartMaterial.shader == null || !chartMaterial.shader.isSupported)
            {
                failure = "Шейдер навигационной карты недоступен.";
                return;
            }

            material = new Material(chartMaterial);
        }

        private string ResolveTerrainDirectory()
        {
            if (!string.IsNullOrWhiteSpace(terrainDirectory))
                return terrainDirectory;

#if UNITY_EDITOR
            string projectDirectory = Path.Combine(Application.dataPath, "NavMap", "Terrain");
            if (Directory.Exists(projectDirectory))
                return projectDirectory;
#endif
            return Path.Combine(Application.streamingAssetsPath, "NavigationChart");
        }

        private void OnDisable()
        {
            canvasDrawing?.Dispose();
            canvasDrawing = null;
            mapCanvas = null;
            if (playerMarkerTexture != null)
                Destroy(playerMarkerTexture);
            playerMarkerTexture = null;
            ReleaseMapCursor();
            pencil.ReleaseCursor();
            compass.ReleaseCursor();
            route.ReleaseCursor();
            eraser.ReleaseCursor();
            ruler.ReleaseCursor();
            protractor.ReleaseCursor();
            lifetime?.Cancel();
            var retiredTask = pending;
            var retiredData = data;
            var retiredLifetime = lifetime;
            if (retiredTask == null)
            {
                retiredData?.Dispose();
                retiredLifetime?.Dispose();
            }
            else
                retiredTask.ContinueWith(task =>
                {
                    _ = task.Exception;
                    retiredData?.Dispose();
                    retiredLifetime?.Dispose();
                }, TaskScheduler.Default);
            if (indices != null) Destroy(indices);
            if (overview != null) Destroy(overview);
            if (painted != null) Destroy(painted);
            if (material != null) Destroy(material);
            indices = null;
            overview = null;
            painted = null;
            material = null;
            pending = null;
            data = null;
            lifetime = null;
            drag = false;
            selectionCandidate = false;
            selectedTileName = null;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                ReleaseMapCursor();
                drag = false;
                pencil.ReleaseCursor();
                compass.ReleaseCursor();
                route.ReleaseCursor();
                eraser.ReleaseCursor();
                ruler.ReleaseCursor();
                protractor.ReleaseCursor();
            }
        }

        private void Update()
        {
            if (failure != null || !ViewportVisible || Viewport.width < 2 || Viewport.height < 2)
            {
                ReleaseMapCursor();
                pencil.ReleaseCursor();
                compass.ReleaseCursor();
                route.ReleaseCursor();
                eraser.ReleaseCursor();
                ruler.ReleaseCursor();
                protractor.ReleaseCursor();
                drag = false;
                selectionCandidate = false;
                return;
            }

            Vector2 pointer = Pointer(out bool held, out bool pressed, out bool rightPressed, out float scroll);
            currentPointer = pointer;
            Rect view = Viewport;
            bool pointerOverMap = Application.isFocused && view.Contains(pointer);
            pressed &= pointerOverMap;
            rightPressed &= pointerOverMap;
            bool toolHandled = false;
            bool toolWasActive = AnyToolActive;
            if (overview != null && Application.isFocused)
            {
                if (pressed && pencil.ContainsButton(view, pointer))
                {
                    compass.Deactivate();
                    route.Deactivate();
                    eraser.Deactivate();
                    ruler.Deactivate();
                    protractor.Deactivate();
                    toolHandled = pencil.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                }
                else if (pressed && compass.ContainsButton(view, pointer))
                {
                    pencil.Deactivate();
                    route.Deactivate();
                    eraser.Deactivate();
                    ruler.Deactivate();
                    protractor.Deactivate();
                    toolHandled = compass.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                }
                else if (pressed && route.ContainsButton(view, pointer))
                {
                    pencil.Deactivate();
                    compass.Deactivate();
                    eraser.Deactivate();
                    ruler.Deactivate();
                    protractor.Deactivate();
                    toolHandled = route.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                }
                else if (pressed && ruler.ContainsButton(view, pointer))
                {
                    pencil.Deactivate();
                    compass.Deactivate();
                    route.Deactivate();
                    eraser.Deactivate();
                    protractor.Deactivate();
                    toolHandled = ruler.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                }
                else if (pressed && protractor.ContainsButton(view, pointer))
                {
                    pencil.Deactivate();
                    compass.Deactivate();
                    route.Deactivate();
                    eraser.Deactivate();
                    ruler.Deactivate();
                    toolHandled = protractor.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                }
                else if (pressed && eraser.ContainsButton(view, pointer))
                {
                    pencil.Deactivate();
                    compass.Deactivate();
                    route.Deactivate();
                    ruler.Deactivate();
                    protractor.Deactivate();
                    toolHandled = eraser.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree, pencil, compass, route, ruler, protractor);
                }
                else if (eraser.IsActive)
                    toolHandled = eraser.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree, pencil, compass, route, ruler, protractor);
                else if (protractor.IsActive)
                    toolHandled = protractor.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                else if (ruler.IsActive)
                    toolHandled = ruler.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                else if (route.IsActive)
                    toolHandled = route.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                else if (compass.IsActive)
                    toolHandled = compass.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
                else
                    toolHandled = pencil.HandlePointer(view, pointer, pressed, rightPressed,
                        longitude, latitude, PixelsPerDegree);
            }
            if (rightPressed && !toolWasActive && overview != null && Application.isFocused)
                ClearSelection();
            if (pressed && !toolHandled && view.Contains(pointer))
            {
                drag = true;
                lastPointer = pointer;
                selectionCandidate = overview != null && Application.isFocused && !AnyToolActive;
                selectionPressPointer = pointer;
            }
            if (selectionCandidate && (pointer - selectionPressPointer).sqrMagnitude > SelectionClickToleranceSquared)
                selectionCandidate = false;
            if (!held && selectionCandidate)
            {
                if (Application.isFocused && overview != null && !AnyToolActive && view.Contains(pointer))
                    SelectTile(pointer);
                selectionCandidate = false;
            }
            if (rightPressed || !Application.isFocused || AnyToolActive)
                selectionCandidate = false;
            if (!held || !pointerOverMap || AnyToolActive)
                drag = false;
            if (drag)
            {
                Vector2 delta = pointer - lastPointer;
                longitude -= delta.x / PixelsPerDegree;
                latitude += delta.y / PixelsPerDegree;
                lastPointer = pointer;
            }
            if (pointerOverMap && scroll != 0)
                ChangeZoom(scroll > 0 ? 1 : -1, pointer);

            Vector2 direction = pointerOverMap ? PanKeys() : Vector2.zero;
            double degrees = 560 * Time.unscaledDeltaTime / PixelsPerDegree;
            longitude += direction.x * degrees;
            latitude += direction.y * degrees;
            if (pointerOverMap && ZoomKey(out int keyDirection))
                ChangeZoom(keyDirection, view.center);
            Constrain();
            bool toolsFocused = Application.isFocused && overview != null;
            bool overTool = pencil.ContainsButton(view, pointer) || compass.ContainsButton(view, pointer)
                || route.ContainsButton(view, pointer) || eraser.ContainsButton(view, pointer)
                || ruler.ContainsButton(view, pointer) || protractor.ContainsButton(view, pointer);
            if (AnyToolActive)
                ReleaseMapCursor();
            pencil.UpdateCursor(view, pointer, toolsFocused, overTool);
            compass.UpdateCursor(view, pointer, toolsFocused, overTool);
            route.UpdateCursor(view, pointer, toolsFocused, overTool);
            eraser.UpdateCursor(view, pointer, toolsFocused, overTool);
            ruler.UpdateCursor(view, pointer, toolsFocused, overTool);
            protractor.UpdateCursor(view, pointer, toolsFocused, overTool);
            UpdateMapCursor(view, pointer);

            if (pending != null && pending.IsCompleted)
                Present();
            if (pending != null || failure != null)
                return;

            if (overview == null)
            {
                Request(OverviewView);
                return;
            }

            ChartView current = CurrentView();
            if (painted == null || !CanReuseRaster(current))
                Request(current);
        }

        private ChartView CurrentView()
        {
            Rect viewport = Viewport;
            double scale = Math.Min(1, Math.Min(1700 / (double)viewport.width, 1000 / (double)viewport.height));
            double width = viewport.width * RasterPadding;
            double height = viewport.height * RasterPadding;
            return new ChartView(longitude, latitude, width / PixelsPerDegree, height / PixelsPerDegree,
                zoom, Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        }

        private bool CanReuseRaster(ChartView current) =>
            displayed.Zoom == current.Zoom && displayed.Width == current.Width && displayed.Height == current.Height
            && displayed.DegreesWide == current.DegreesWide && displayed.DegreesHigh == current.DegreesHigh
            && Math.Abs(Wrap(displayed.Longitude - current.Longitude)) < current.DegreesWide * RasterRefreshFraction
            && Math.Abs(displayed.Latitude - current.Latitude) < current.DegreesHigh * RasterRefreshFraction;

        private void Request(ChartView view)
        {
            requested = view;
            CancellationToken token = lifetime.Token;
            string directory = sourceDirectory;
            if (data == null)
            {
                try
                {
                    data = new ChartData(directory);
                }
                catch (Exception error)
                {
                    failure = error.Message;
                    return;
                }
            }
            ChartData reader = data;
            pending = Task.Run(() => reader.Rasterize(view, token), token);
        }

        private void Present()
        {
            var task = pending;
            pending = null;
            if (task.IsFaulted)
            {
                failure = task.Exception.GetBaseException().Message;
                return;
            }
            if (task.IsCanceled)
                return;

            if (overview == null)
            {
                PaintOverview(task.Result);
                return;
            }

            if (indices == null || indices.width != requested.Width || indices.height != requested.Height)
            {
                if (indices != null) Destroy(indices);
                if (painted != null) Destroy(painted);
                indices = CreateIndexTexture(requested);
                painted = CreatePaintedTexture(requested);
            }
            indices.LoadRawTextureData(task.Result);
            indices.Apply(false);
            Graphics.Blit(indices, painted, material);
            displayed = requested;
        }

        private void PaintOverview(byte[] raster)
        {
            Texture2D overviewIndices = CreateIndexTexture(OverviewView);
            overviewIndices.wrapModeU = TextureWrapMode.Repeat;
            overviewIndices.LoadRawTextureData(raster);
            overviewIndices.Apply(false, true);
            overview = CreatePaintedTexture(OverviewView);
            overview.wrapModeU = TextureWrapMode.Repeat;
            Graphics.Blit(overviewIndices, overview, material);
            Destroy(overviewIndices);
        }

        private static Texture2D CreateIndexTexture(ChartView view) =>
            new Texture2D(view.Width, view.Height, TextureFormat.R8, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };

        private static RenderTexture CreatePaintedTexture(ChartView view) =>
            new RenderTexture(view.Width, view.Height, 0, RenderTextureFormat.ARGB32)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

        private void SelectTile(Vector2 pointer)
        {
            Rect view = Viewport;
            double clickedLongitude = Wrap(longitude + (pointer.x - view.center.x) / PixelsPerDegree);
            double clickedLatitude = latitude - (pointer.y - view.center.y) / PixelsPerDegree;
            if (clickedLatitude <= -90 || clickedLatitude > 90)
                return;

            selectedWest = (int)Math.Floor(clickedLongitude);
            selectedNorth = 90 - (int)Math.Floor(90 - clickedLatitude);
            selectedTileName = ChartData.TileName(selectedWest, selectedNorth);
            TileSelected?.Invoke(selectedTileName);
        }

        private void ClearSelection()
        {
            selectedTileName = null;
        }

        private void ChangeZoom(int amount, Vector2 pointer)
        {
            int next = Mathf.Clamp(zoom + amount, 0, ChartData.Zooms.Length - 1);
            if (next == zoom)
                return;
            Vector2 offset = pointer - Viewport.center;
            double oldScale = PixelsPerDegree;
            zoom = next;
            double shift = 1 / oldScale - 1 / PixelsPerDegree;
            longitude += offset.x * shift;
            latitude -= offset.y * shift;
            Constrain();
        }

        private void Constrain()
        {
            longitude = Wrap(longitude);
            double limit = Math.Max(0, 90 - Viewport.height / (2 * PixelsPerDegree));
            latitude = Math.Max(-limit, Math.Min(limit, latitude));
        }

        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;

        private void UpdateMapCursor(Rect view, Vector2 pointer)
        {
            Texture2D cursor = drag ? dragCursor : defaultCursor;
            if (!Application.isFocused || AnyToolActive || (!drag && !view.Contains(pointer)) || cursor == null)
            {
                ReleaseMapCursor();
                return;
            }

            mapCursor = cursor;
            if (!mapCursorHidden)
            {
                previousCursorVisible = Cursor.visible;
                Cursor.visible = false;
                mapCursorHidden = true;
            }
        }

        private void ReleaseMapCursor()
        {
            if (mapCursorHidden)
                Cursor.visible = previousCursorVisible;
            mapCursorHidden = false;
            mapCursor = null;
        }

        private void DrawMapCursor(Rect view)
        {
            if (!mapCursorHidden || mapCursor == null)
                return;

            float unit = Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);
            // Точки привязки взяты из Mouse.cfg.
            Vector2 hotspot = mapCursor == dragCursor ? Vector2.zero : new Vector2(11, 6);
            Vector2 origin = currentPointer - hotspot * unit;
            ChartDrawing.DrawTexture(new Rect(origin.x, origin.y, 32 * unit, 32 * unit),
                mapCursor, ScaleMode.StretchToFill, true);
        }

        private void LateUpdate()
        {
            if (canvasDrawing == null)
                return;
            if (!ViewportVisible || Viewport.width < 2 || Viewport.height < 2)
            {
                canvasDrawing.Clear();
                return;
            }
            canvasDrawing.Begin();
            try
            {
                DrawChart();
            }
            finally
            {
                canvasDrawing.End();
            }
        }

        private void DrawChart()
        {
            Rect view = Viewport;
            double scale = PixelsPerDegree;
            Rect detailRect = DetailScreenRect(view, scale);
            bool detailCoversView = painted != null
                && detailRect.xMin <= view.xMin && detailRect.xMax >= view.xMax
                && detailRect.yMin <= view.yMin && detailRect.yMax >= view.yMax;

            if (!detailCoversView)
            {
                if (overview != null)
                    DrawOverview(view, scale);
                else
                {
                    Color previous = ChartDrawing.Color;
                    ChartDrawing.Color = Background;
                    ChartDrawing.DrawTexture(view, Texture2D.whiteTexture);
                    ChartDrawing.Color = previous;
                }
            }
            if (painted != null)
                ChartDrawing.DrawTexture(detailRect, painted, ScaleMode.StretchToFill, false);

            if (failure == null && overview != null)
            {
                grid.Draw(view, longitude, latitude, scale);
                DrawSelectedTile(view, scale);
                route.Draw(view, currentPointer, longitude, latitude, scale,
                    markerLineThickness, markerSavedLineColor, markerActiveLineColor);
                compass.Draw(view, currentPointer, longitude, latitude, scale,
                    markerLineThickness, markerSavedLineColor, markerActiveLineColor);
                pencil.Draw(view, currentPointer, longitude, latitude, scale,
                    markerLineThickness, markerSavedLineColor, markerActiveLineColor);
                protractor.Draw(view, currentPointer, longitude, latitude, scale,
                    markerLineThickness, markerSavedLineColor, markerActiveLineColor);
                eraser.Draw(view, currentPointer);
                ruler.Draw(view, currentPointer, longitude, latitude, scale,
                    markerLineThickness, markerSavedLineColor, markerActiveLineColor);
                foreach (ChartMarker marker in markers)
                    DrawMarker(marker, view, scale);
                DrawMapCursor(view);
                return;
            }
            if (statusStyle == null)
            {
                statusStyle = new ChartLabelStyle()
                {
                    FontSize = 15,
                    Alignment = TextAnchor.MiddleCenter,
                    WordWrap = true
                };
                statusStyle.TextColor = Color.white;
            }

            string message = failure == null ? "Загрузка навигационной карты…"
                : $"Не удалось открыть навигационную карту.\n{failure}\n{sourceDirectory}";
            float messageWidth = Mathf.Min(view.width, 720);
            ChartDrawing.Label(new Rect(view.center.x - messageWidth / 2, view.center.y - 63, messageWidth, 126), message, statusStyle);
            DrawMapCursor(view);
        }

        private void FocusPlayerMarker()
        {
            foreach (ChartMarker marker in markers)
            {
                if (marker.Type != ChartMarkerType.PlayerShip || !marker.Visible)
                    continue;

                zoom = Mathf.Max(0, Array.IndexOf(ChartData.Zooms, OwnShipStartScale));
                longitude = marker.Longitude;
                latitude = marker.Latitude;
                if (Viewport.width > 0)
                    Constrain();
                return;
            }
        }

        private void DrawMarker(ChartMarker marker, Rect view, double scale)
        {
            if (!marker.Visible)
                return;

            var point = new Vector2(view.center.x + (float)(Wrap(marker.Longitude - longitude) * scale),
                view.center.y - (float)((marker.Latitude - latitude) * scale));
            if (!view.Contains(point))
                return;

            if (marker.Type == ChartMarkerType.PlayerShip)
            {
                DrawPlayerMarker(point, marker.Rotation, view.width);
                return;
            }

            Vector2 size = Vector2.one * marker.Size;
            Vector2 border = Vector2.one * 3;
            var iconRect = new Rect(point - size / 2, size);
            Color previousColor = ChartDrawing.Color;
            Matrix4x4 previousMatrix = ChartDrawing.Matrix;
            ChartDrawing.RotateAroundPivot(marker.Rotation, point);
            ChartDrawing.Color = marker.OutlineColor;
            ChartDrawing.DrawTexture(iconRect, Texture2D.whiteTexture);
            ChartDrawing.Color = marker.Color;
            ChartDrawing.DrawTexture(new Rect(iconRect.position + border, iconRect.size - 2 * border),
                Texture2D.whiteTexture);
            ChartDrawing.Matrix = previousMatrix;
            ChartDrawing.Color = previousColor;
        }

        private void DrawPlayerMarker(Vector2 center, float courseDegrees, float viewWidth)
        {
            if (playerMarkerTexture == null)
                playerMarkerTexture = CreatePlayerMarkerTexture();

            float unit = Mathf.Clamp(viewWidth / 1024f, 0.75f, 3f);
            Vector2 size = Vector2.one * (PlayerMarkerSize * unit);
            Color previousColor = ChartDrawing.Color;
            Matrix4x4 previousMatrix = ChartDrawing.Matrix;
            ChartDrawing.Color = markerSavedLineColor;
            // При курсе на север хвостик указывает на юг.
            ChartDrawing.RotateAroundPivot(courseDegrees + 90f, center);
            ChartDrawing.DrawTexture(new Rect(center - size / 2, size), playerMarkerTexture);
            ChartDrawing.Matrix = previousMatrix;
            ChartDrawing.Color = previousColor;
        }

        private static Texture2D CreatePlayerMarkerTexture()
        {
            const int TexelsPerUnit = 2;
            const int Resolution = PlayerMarkerSize * TexelsPerUnit;
            const float RingRadius = 6f;
            const float TailLength = 15f;
            var pixels = new Color32[Resolution * Resolution];
            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    var offset = new Vector2((x + 0.5f) / TexelsPerUnit - PlayerMarkerSize / 2f,
                        (y + 0.5f) / TexelsPerUnit - PlayerMarkerSize / 2f);
                    float ringDistance = Mathf.Abs(offset.magnitude - RingRadius);
                    float ringAlpha = Mathf.Clamp01((1f - ringDistance) * TexelsPerUnit + 0.5f);
                    var tailPoint = new Vector2(Mathf.Clamp(offset.x, 0f, TailLength), 0f);
                    float tailDistance = Vector2.Distance(offset, tailPoint);
                    float tailFade = 1f - Mathf.InverseLerp(RingRadius, TailLength, offset.x);
                    float tailAlpha = Mathf.Clamp01((0.65f - tailDistance) * TexelsPerUnit + 0.5f) * tailFade;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Max(ringAlpha, tailAlpha) * 255f);
                    pixels[y * Resolution + x] = new Color32(255, 255, 255, alpha);
                }
            }

            var texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void DrawSelectedTile(Rect view, double scale)
        {
            if (selectedTileName == null)
                return;

            float x = view.center.x + (float)(Wrap(selectedWest - longitude) * scale);
            float y = view.center.y - (float)((selectedNorth - latitude) * scale);
            float size = (float)scale;
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = SelectionOutline;
            for (int shift = -1; shift <= 1; shift++)
            {
                float left = x + (float)(shift * 360 * scale);
                DrawClippedFill(view, left, y, left + size, y + 2);
                DrawClippedFill(view, left, y + size - 2, left + size, y + size);
                DrawClippedFill(view, left, y, left + 2, y + size);
                DrawClippedFill(view, left + size - 2, y, left + size, y + size);
            }
            ChartDrawing.Color = previous;
        }

        private static void DrawClippedFill(Rect view, float xMin, float yMin, float xMax, float yMax)
        {
            float left = Mathf.Max(view.xMin, xMin);
            float top = Mathf.Max(view.yMin, yMin);
            float right = Mathf.Min(view.xMax, xMax);
            float bottom = Mathf.Min(view.yMax, yMax);
            if (right > left && bottom > top)
                ChartDrawing.DrawTexture(Rect.MinMaxRect(left, top, right, bottom), Texture2D.whiteTexture);
        }

        private Rect DetailScreenRect(Rect view, double scale)
        {
            float width = (float)(displayed.DegreesWide * scale);
            float height = (float)(displayed.DegreesHigh * scale);
            float x = view.center.x - width / 2 + (float)(Wrap(displayed.Longitude - longitude) * scale);
            float y = view.center.y - height / 2 - (float)((displayed.Latitude - latitude) * scale);
            return new Rect(x, y, width, height);
        }

        private void DrawOverview(Rect view, double scale)
        {
            double degreesWide = view.width / scale;
            double degreesHigh = view.height / scale;
            var uv = new Rect(
                (float)((longitude + 180 - degreesWide / 2) / 360),
                (float)((latitude + 90 - degreesHigh / 2) / 180),
                (float)(degreesWide / 360),
                (float)(degreesHigh / 180));
            ChartDrawing.DrawTextureWithTexCoords(view, overview, uv, false);
        }

        private Vector2 Pointer(out bool held, out bool pressed, out bool rightPressed, out float scroll)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                held = mouse.leftButton.isPressed;
                pressed = mouse.leftButton.wasPressedThisFrame;
                rightPressed = mouse.rightButton.wasPressedThisFrame;
                scroll = mouse.scroll.ReadValue().y;
                Vector2 position = mouse.position.ReadValue();
                return MapPointer(position);
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            held = Input.GetMouseButton(0);
            pressed = Input.GetMouseButtonDown(0);
            rightPressed = Input.GetMouseButtonDown(1);
            scroll = Input.mouseScrollDelta.y;
            return MapPointer(Input.mousePosition);
#endif
            held = pressed = rightPressed = false;
            scroll = 0;
            return new Vector2(-1, -1);
        }

        private Vector2 MapPointer(Vector2 screenPosition)
        {
            Camera eventCamera = mapCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : mapCanvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapViewport, screenPosition,
                eventCamera, out Vector2 local))
                return new Vector2(-1, -1);
            Rect rect = mapViewport.rect;
            return new Vector2(local.x - rect.xMin, rect.yMax - local.y);
        }

        private static Vector2 PanKeys()
        {
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            if (keys == null) return Vector2.zero;
            bool left = keys.aKey.isPressed || keys.leftArrowKey.isPressed;
            bool right = keys.dKey.isPressed || keys.rightArrowKey.isPressed;
            bool up = keys.wKey.isPressed || keys.upArrowKey.isPressed;
            bool down = keys.sKey.isPressed || keys.downArrowKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            bool left = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool right = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
            bool up = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
            bool down = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
#else
            bool left = false, right = false, up = false, down = false;
#endif
            return new Vector2((right ? 1 : 0) - (left ? 1 : 0), (up ? 1 : 0) - (down ? 1 : 0)).normalized;
        }

        private static bool ZoomKey(out int direction)
        {
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            bool plus = keys != null && (keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame);
            bool minus = keys != null && (keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
            bool plus = Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus);
            bool minus = Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus);
#else
            bool plus = false, minus = false;
#endif
            direction = (plus ? 1 : 0) - (minus ? 1 : 0);
            return direction != 0;
        }
    }
}
