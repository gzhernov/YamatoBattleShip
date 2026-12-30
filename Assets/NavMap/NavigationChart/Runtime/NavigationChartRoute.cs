using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartRoute
    {
        private const string ResourcePath = "NavigationChartTools/";
        private static readonly Color FallbackInk = new Color32(45, 48, 45, 255);

        private readonly List<RoutePoint> points = new List<RoutePoint>();
        private Texture2D atlas;
        private Texture2D waypointAtlas;
        private Texture2D cursorTexture;
        private ChartLabelStyle fallbackStyle;
        private ChartLabelStyle labelStyle;
        private ChartLabelStyle activeLabelStyle;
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
            for (int candidate = points.Count - 1; candidate >= 0; candidate--)
            {
                Vector2 position = Project(view, longitude, latitude,
                    pixelsPerDegree, points[candidate]);
                float candidateDistance = (pointer - position).sqrMagnitude;
                if (candidateDistance > distanceSquared)
                    continue;
                index = candidate;
                distanceSquared = candidateDistance;
            }
            return index >= 0;
        }

        public void EraseAt(int index) => points.RemoveAt(index);

        public void Load()
        {
            active = false;
            atlas = Resources.Load<Texture2D>(ResourcePath + "NavigationTools");
            waypointAtlas = Resources.Load<Texture2D>(ResourcePath + "Course");
            cursorTexture = Resources.Load<Texture2D>(ResourcePath + "Square");
        }

        public void Deactivate()
        {
            active = false;
            ReleaseCursor();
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

            if (ContainsButton(view, pointer))
            {
                active = !active;
                if (!active)
                    ReleaseCursor();
                return true;
            }

            if (!active)
                return false;

            double pointLatitude = latitude - (pointer.y - view.center.y) / pixelsPerDegree;
            if (pointLatitude < -90 || pointLatitude > 90)
                return true;

            double pointLongitude = Wrap(longitude + (pointer.x - view.center.x) / pixelsPerDegree);
            if (points.Count > 0)
            {
                RoutePoint last = points[points.Count - 1];
                double deltaLongitude = Wrap(pointLongitude - last.Longitude) * pixelsPerDegree;
                double deltaLatitude = (pointLatitude - last.Latitude) * pixelsPerDegree;
                if (deltaLongitude * deltaLongitude + deltaLatitude * deltaLatitude < 9)
                    return true;
            }
            points.Add(new RoutePoint(pointLongitude, pointLatitude));
            return true;
        }

        public void UpdateCursor(Rect view, Vector2 pointer, bool focused, bool overOtherTool)
        {
            bool showRoute = active && focused && cursorTexture != null && view.Contains(pointer)
                && !ContainsButton(view, pointer) && !overOtherTool;
            if (showRoute == cursorHidden)
                return;

            if (showRoute)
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
            float unit = Unit(view);
            PrepareLabels(unit, savedLineColor, activeLineColor);
            float stroke = Mathf.Max(1, lineThickness * unit);
            DrawSegments(view, longitude, latitude, pixelsPerDegree, stroke, savedLineColor);
            DrawPoints(view, longitude, latitude, pixelsPerDegree, unit, stroke,
                savedLineColor, activeLineColor);

            if (active && points.Count > 0 && view.Contains(pointer) && !ContainsButton(view, pointer))
            {
                RoutePoint last = points[points.Count - 1];
                Vector2 from = Project(view, longitude, latitude, pixelsPerDegree, last);
                Color previous = ChartDrawing.Color;
                ChartDrawing.Color = activeLineColor;
                DrawLine(view, from, pointer, stroke);
                ChartDrawing.Color = previous;
            }

            DrawButton(view, ToolUnit(view));
            if (cursorHidden)
            {
                float toolUnit = ToolUnit(view);
                ChartDrawing.DrawTexture(new Rect(pointer.x - toolUnit, pointer.y - toolUnit,
                    32 * toolUnit, 32 * toolUnit),
                    cursorTexture, ScaleMode.StretchToFill, true);
            }
        }

        private void PrepareLabels(float unit, Color savedLineColor, Color activeLineColor)
        {
            if (labelStyle == null)
            {
                labelStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                activeLabelStyle = new ChartLabelStyle(labelStyle);
            }
            labelStyle.TextColor = savedLineColor;
            activeLabelStyle.TextColor = activeLineColor;
            labelStyle.FontSize = Mathf.RoundToInt(11 * unit);
            activeLabelStyle.FontSize = labelStyle.FontSize;
        }

        private void DrawSegments(Rect view, double longitude, double latitude,
            double pixelsPerDegree, float stroke, Color color)
        {
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = color;
            float worldWidth = (float)(360 * pixelsPerDegree);
            for (int index = 1; index < points.Count; index++)
            {
                RoutePoint fromPoint = points[index - 1];
                RoutePoint toPoint = points[index];
                Vector2 from = Project(view, longitude, latitude, pixelsPerDegree, fromPoint);
                Vector2 to = from + new Vector2(
                    (float)(Wrap(toPoint.Longitude - fromPoint.Longitude) * pixelsPerDegree),
                    (float)((fromPoint.Latitude - toPoint.Latitude) * pixelsPerDegree));
                DrawLine(view, from, to, stroke);
                if (worldWidth < view.width * 2)
                {
                    Vector2 shift = new Vector2(worldWidth, 0);
                    DrawLine(view, from - shift, to - shift, stroke);
                    DrawLine(view, from + shift, to + shift, stroke);
                }
            }
            ChartDrawing.Color = previous;
        }

        private void DrawPoints(Rect view, double longitude, double latitude, double pixelsPerDegree,
            float unit, float stroke, Color savedLineColor, Color activeLineColor)
        {
            for (int index = 0; index < points.Count; index++)
            {
                RoutePoint point = points[index];
                Vector2 position = Project(view, longitude, latitude, pixelsPerDegree, point);
                if (!view.Overlaps(new Rect(position.x - 48 * unit, position.y - 30 * unit,
                    96 * unit, 62 * unit)))
                    continue;

                bool highlighted = active && index == points.Count - 1;
                Color ink = highlighted ? activeLineColor : savedLineColor;
                DrawFlag(view, position, 6 * unit, stroke, ink, highlighted);

                string label = (index + 1).ToString(CultureInfo.InvariantCulture);
                if (index > 0)
                {
                    RoutePoint previous = points[index - 1];
                    double distanceKm = DistanceKm(previous, point);
                    label += "\n" + distanceKm.ToString("0.0", CultureInfo.InvariantCulture) + " км";
                }
                ChartDrawing.Label(new Rect(position.x - 48 * unit, position.y - 36 * unit,
                    96 * unit, 28 * unit), label, highlighted ? activeLabelStyle : labelStyle);
            }
        }

        private void DrawFlag(Rect view, Vector2 position, float size, float stroke,
            Color color, bool highlighted)
        {
            if (waypointAtlas == null)
            {
                DrawTriangle(view, position, Vector2.up, size, stroke, color);
                return;
            }

            float flagSize = 16 * ToolUnit(view);
            Rect source = highlighted ? new Rect(0, 0.5f, 0.5f, 0.5f)
                : new Rect(0.5f, 0, 0.5f, 0.5f);
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = color;
            ChartDrawing.DrawTextureWithTexCoords(new Rect(position.x, position.y, flagSize, flagSize),
                waypointAtlas, source, true);
            ChartDrawing.Color = previous;
        }

        private static void DrawTriangle(Rect view, Vector2 position, Vector2 direction,
            float size, float stroke, Color color)
        {
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            Vector2 tip = position + direction * size;
            Vector2 baseCenter = position - direction * size;
            Vector2 left = baseCenter + perpendicular * (size * 0.65f);
            Vector2 right = baseCenter - perpendicular * (size * 0.65f);
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = color;
            DrawLine(view, tip, left, stroke);
            DrawLine(view, left, right, stroke);
            DrawLine(view, right, tip, stroke);
            ChartDrawing.Color = previous;
        }

        private static void DrawLine(Rect view, Vector2 from, Vector2 to, float stroke)
        {
            Rect bounds = Rect.MinMaxRect(Mathf.Min(from.x, to.x) - stroke,
                Mathf.Min(from.y, to.y) - stroke, Mathf.Max(from.x, to.x) + stroke,
                Mathf.Max(from.y, to.y) + stroke);
            if (!view.Overlaps(bounds))
                return;

            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f)
                return;
            Vector2 midpoint = (from + to) * 0.5f;
            Matrix4x4 previous = ChartDrawing.Matrix;
            ChartDrawing.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, midpoint);
            ChartDrawing.DrawTexture(new Rect(midpoint.x - length / 2, midpoint.y - stroke / 2,
                length, stroke), Texture2D.whiteTexture);
            ChartDrawing.Matrix = previous;
        }

        private void DrawButton(Rect view, float unit)
        {
            Rect button = ButtonRect(view);
            if (atlas != null)
            {
                float top = active ? 485 : 42;
                Rect source = new Rect(240f / 1024f, 1 - (top + 216) / 1024f,
                    224f / 1024f, 216f / 1024f);
                ChartDrawing.DrawTextureWithTexCoords(button, atlas, source, true);
                return;
            }

            if (fallbackStyle == null)
            {
                fallbackStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                fallbackStyle.TextColor = FallbackInk;
            }
            fallbackStyle.FontSize = Mathf.RoundToInt(22 * unit);
            ChartDrawing.Label(button, "М", fallbackStyle);
        }

        private static Rect ButtonRect(Rect view)
        {
            float unit = ToolUnit(view);
            return new Rect(view.xMin - 12 * unit, view.yMax - 155 * unit,
                145 * unit, 140 * unit);
        }

        private static Vector2 Project(Rect view, double longitude, double latitude,
            double pixelsPerDegree, RoutePoint point) =>
            new Vector2(view.center.x + (float)(Wrap(point.Longitude - longitude) * pixelsPerDegree),
                view.center.y - (float)((point.Latitude - latitude) * pixelsPerDegree));

        private static float Unit(Rect view) => Mathf.Clamp(view.width / 1100f, 0.75f, 3f);

        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);

        private static double DistanceKm(RoutePoint from, RoutePoint to)
        {
            const double radians = Math.PI / 180;
            double fromLatitude = from.Latitude * radians;
            double toLatitude = to.Latitude * radians;
            double halfLatitude = (toLatitude - fromLatitude) / 2;
            double halfLongitude = Wrap(to.Longitude - from.Longitude) * radians / 2;
            double a = Math.Pow(Math.Sin(halfLatitude), 2)
                + Math.Cos(fromLatitude) * Math.Cos(toLatitude)
                * Math.Pow(Math.Sin(halfLongitude), 2);
            a = Math.Max(0, Math.Min(1, a));
            return 2 * ChartData.MetresPerDegree * 180 / Math.PI
                * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a)) / 1000;
        }

        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;

        private readonly struct RoutePoint
        {
            public readonly double Longitude;
            public readonly double Latitude;

            public RoutePoint(double longitude, double latitude)
            {
                Longitude = longitude;
                Latitude = latitude;
            }
        }
    }
}
