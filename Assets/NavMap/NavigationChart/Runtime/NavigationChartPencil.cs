using System;
using System.Collections.Generic;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartPencil
    {
        private const string ResourcePath = "NavigationChartTools/";
        private static readonly Color BorderColor = new Color32(49, 43, 35, 255);

        private readonly List<MapMarker> markers = new List<MapMarker>();
        private int nextMarkerNumber = 1;
        private Texture2D pencilAtlas;
        private Texture2D pencilCursor;
        private ChartLabelStyle fallbackStyle;
        private ChartLabelStyle markerStyle;
        private ChartLabelStyle newMarkerStyle;
        private bool active;
        private bool cursorHidden;
        private bool previousCursorVisible;

        public bool IsActive => active;

        public bool ContainsButton(Rect view, Vector2 pointer) => ButtonRect(view).Contains(pointer);

        public bool FindEraseCandidate(Rect view, Vector2 pointer, double longitude,
            double latitude, double pixelsPerDegree, float maxDistanceSquared,
            out int index, out float distanceSquared)
        {
            index = -1;
            distanceSquared = maxDistanceSquared;
            for (int candidate = markers.Count - 1; candidate >= 0; candidate--)
            {
                MapMarker marker = markers[candidate];
                Vector2 position = new Vector2(
                    view.center.x + (float)(Wrap(marker.Longitude - longitude) * pixelsPerDegree),
                    view.center.y - (float)((marker.Latitude - latitude) * pixelsPerDegree));
                float candidateDistance = (pointer - position).sqrMagnitude;
                if (candidateDistance > distanceSquared)
                    continue;
                index = candidate;
                distanceSquared = candidateDistance;
            }
            return index >= 0;
        }

        public void EraseAt(int index) => markers.RemoveAt(index);

        public void Deactivate()
        {
            active = false;
            ReleaseCursor();
        }

        public void Load()
        {
            active = false;
            pencilAtlas = Resources.Load<Texture2D>(ResourcePath + "NavigationTools");
            pencilCursor = Resources.Load<Texture2D>(ResourcePath + "Pencil");
        }

        public bool HandlePointer(Rect view, Vector2 pointer, bool pressed, bool rightPressed,
            double longitude, double latitude, double pixelsPerDegree)
        {
            if (rightPressed && active)
            {
                Deactivate();
                return true;
            }

            if (!pressed || !view.Contains(pointer))
                return false;

            if (ButtonRect(view).Contains(pointer))
            {
                active = !active;
                if (!active)
                    ReleaseCursor();
                return true;
            }

            if (!active)
                return false;

            double markLatitude = latitude - (pointer.y - view.center.y) / pixelsPerDegree;
            if (markLatitude >= -90 && markLatitude <= 90)
            {
                double markLongitude = Wrap(longitude + (pointer.x - view.center.x) / pixelsPerDegree);
                markers.Add(new MapMarker(markLongitude, markLatitude, nextMarkerNumber++));
            }
            return true;
        }

        public void UpdateCursor(Rect view, Vector2 pointer, bool focused, bool overOtherTool)
        {
            bool showPencil = active && focused && pencilCursor != null && view.Contains(pointer)
                && !ButtonRect(view).Contains(pointer) && !overOtherTool;
            if (showPencil == cursorHidden)
                return;

            if (showPencil)
            {
                previousCursorVisible = Cursor.visible;
                Cursor.visible = false;
                cursorHidden = true;
            }
            else
                ReleaseCursor();
        }

        public void ReleaseCursor()
        {
            if (!cursorHidden)
                return;
            Cursor.visible = previousCursorVisible;
            cursorHidden = false;
        }

        public void Draw(Rect view, Vector2 pointer, double longitude, double latitude,
            double pixelsPerDegree, float lineThickness, Color savedLineColor, Color activeLineColor)
        {
            DrawMarkers(view, longitude, latitude, pixelsPerDegree,
                lineThickness, savedLineColor, activeLineColor);
            DrawButton(view);
            if (cursorHidden)
            {
                float unit = ToolUnit(view);
                ChartDrawing.DrawTexture(new Rect(pointer.x - unit, pointer.y - unit, 32 * unit, 32 * unit),
                    pencilCursor, ScaleMode.StretchToFill, true);
            }
        }

        private void DrawMarkers(Rect view, double longitude, double latitude, double pixelsPerDegree,
            float lineThickness, Color savedLineColor, Color activeLineColor)
        {
            float unit = Unit(view);
            float size = 16 * unit;
            float stroke = Mathf.Max(1, lineThickness * unit);
            if (markerStyle == null)
            {
                markerStyle = new ChartLabelStyle() { Alignment = TextAnchor.UpperCenter };
                newMarkerStyle = new ChartLabelStyle(markerStyle);
            }
            markerStyle.TextColor = savedLineColor;
            newMarkerStyle.TextColor = activeLineColor;
            markerStyle.FontSize = Mathf.RoundToInt(11 * unit);
            newMarkerStyle.FontSize = markerStyle.FontSize;

            for (int index = 0; index < markers.Count; index++)
            {
                MapMarker marker = markers[index];
                float x = view.center.x + (float)(Wrap(marker.Longitude - longitude) * pixelsPerDegree);
                float y = view.center.y - (float)((marker.Latitude - latitude) * pixelsPerDegree);
                Rect area = new Rect(x - 40 * unit, y - size / 2, 80 * unit, size + 18 * unit);
                if (!view.Overlaps(area))
                    continue;

                bool newest = index == markers.Count - 1;
                DrawCross(new Vector2(x, y), size, stroke, newest ? activeLineColor : savedLineColor);
                ChartDrawing.Label(new Rect(x - 40 * unit, y + 8 * unit, 80 * unit, 16 * unit),
                    $"Метка: {marker.Number}", newest ? newMarkerStyle : markerStyle);
            }
        }

        private static void DrawCross(Vector2 center, float size, float stroke, Color ink)
        {
            Matrix4x4 previousMatrix = ChartDrawing.Matrix;
            Color previousColor = ChartDrawing.Color;
            ChartDrawing.Color = ink;
            Rect line = new Rect(center.x - size / 2, center.y - stroke / 2, size, stroke);
            ChartDrawing.RotateAroundPivot(45, center);
            ChartDrawing.DrawTexture(line, Texture2D.whiteTexture);
            ChartDrawing.Matrix = previousMatrix;
            ChartDrawing.RotateAroundPivot(-45, center);
            ChartDrawing.DrawTexture(line, Texture2D.whiteTexture);
            ChartDrawing.Matrix = previousMatrix;
            ChartDrawing.Color = previousColor;
        }

        private void DrawButton(Rect view)
        {
            float unit = ToolUnit(view);
            Rect button = ButtonRect(view);
            if (pencilAtlas != null)
            {
                float top = active ? 443 : 0;
                Rect source = new Rect(840f / 1024f, 1 - (top + 240) / 1024f,
                    110f / 1024f, 240f / 1024f);
                ChartDrawing.DrawTextureWithTexCoords(button, pencilAtlas, source, true);
                return;
            }

            if (fallbackStyle == null)
            {
                fallbackStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                fallbackStyle.TextColor = BorderColor;
            }
            fallbackStyle.FontSize = Mathf.RoundToInt(22 * unit);
            ChartDrawing.Label(button, "К", fallbackStyle);
        }

        private static Rect ButtonRect(Rect view)
        {
            float unit = ToolUnit(view);
            return new Rect(view.xMin + 190 * unit, view.yMax - 156.5f * unit, 63 * unit, 136.5f * unit);
        }

        private static float Unit(Rect view) => Mathf.Clamp(view.width / 1100f, 0.75f, 3f);

        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);

        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;

        private readonly struct MapMarker
        {
            public readonly double Longitude;
            public readonly double Latitude;
            public readonly int Number;

            public MapMarker(double longitude, double latitude, int number)
            {
                Longitude = longitude;
                Latitude = latitude;
                Number = number;
            }
        }
    }
}
